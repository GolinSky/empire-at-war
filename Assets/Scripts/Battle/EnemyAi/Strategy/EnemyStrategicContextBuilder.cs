using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Core;
using static EmpireAtWar.Battle.Navigation.FormationConversion;
using System;
using System.Collections.Generic;
using UnityEngine;
using GameEntity = EmpireAtWar.Battle.Entities.IEntity;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Unity.Profiling;
#endif

namespace EmpireAtWar.Battle.EnemyAi
{
    public sealed class EnemyStrategicContextBuilder : IEnemyStrikeSituation
    {
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly EnemyRecoveryAnchor _recovery;

        public Vector3? CenterPosition => EnemyZoneGeometry.GetCenter(_zones.Zones)?.Center;
        /// <summary>Zone the allocator sent this group to; null for the reserve and for a group that picks freely.</summary>
        public string AssignedZoneId { get => _group.AssignedZoneId; set => _group.AssignedZoneId = value; }
        /// <summary>The reserve takes no zone itself: the allocator sends forces from it.</summary>
        public bool IsReserve { get => _group.IsReserve; set => _group.IsReserve = value; }
        /// <summary>Where the reserve gathers for the next zone; null when every zone is served.</summary>
        public Vector3? ReserveStagingPoint { get; set; }
        /// <summary>W48: under a last stand the reserve gathers and guards here, before any other gather point.</summary>
        public Vector3? LastStandPoint { get; set; }
        /// <summary>
        /// W47: where the planner keeps this zone force once its zone has no site left to take (garrison, dwell, whole
        /// force while hostiles approach): the zone center, or the hold-back point while <see cref="ZoneHoldsBack"/>.
        /// An own satellite in the zone is guarded first unless the force holds back.
        /// </summary>
        public Vector3? ZoneGuardPoint { get; set; }
        /// <summary>W47 HoldBackAndCounter: the zone is owned and quiet; its force waits at <see cref="ZoneGuardPoint"/>.</summary>
        public bool ZoneHoldsBack { get; set; }
        /// <summary>
        /// Ships the group's executor committed with its body on the last order. The local fight is rated around
        /// them, so idle or straggling group ships do not pull the rating away from the fight (W32).
        /// </summary>
        public IReadOnlyList<IShipEntity> CommittedBody
        {
            get => _group.CommittedBody;
            set => _group.CommittedBody = value;
        }
        /// <summary>
        /// Ships the hit-and-run cycle of the group orders. Their retreat order is a pull-back of the strike group,
        /// not a retreat of the group: it keeps no retreat point (W49).
        /// </summary>
        public IReadOnlyList<IShipEntity> StrikeCycleShips { get; set; }
        /// <summary>Center of the main fleet body, set for zone forces: a strike group may pull back to it.</summary>
        public Vector3? MainBodyPoint { get => _group.MainBodyPoint; set => _group.MainBodyPoint = value; }
        /// <summary>
        /// Seconds the known hostiles in the local fight of the group need to destroy the own units there, from the
        /// last build; infinite with no hostile near.
        /// </summary>
        public float LocalTimeToLossSeconds => _group.LocalThreatForce.IsEmpty
            ? float.PositiveInfinity : CombatMatchup.TimeToDestroy(_group.LocalThreatForce, _group.LocalOwnForce);
        /// <summary>The group's last decision was <see cref="EnemyStrategicState.AssaultBase"/>.</summary>
        public bool AssaultUnderWay { get; set; }
        /// <summary><c>canAssault</c> parts of the last build, for the decision row (W43).</summary>
        public string AssaultGate { get; private set; } = "";
        /// <summary>Fleet advantage that keeps an assault under way when its opening conditions lapse (W33).</summary>
        public const float ASSAULT_KEEP_ADVANTAGE = 2f;
        /// <summary>
        /// Assault rating at the hostile base (its station, platforms and repairers counted) from which the fleet pushes
        /// without the center and without assault capitals.
        /// </summary>
        public const float PUSH_ADVANTAGE = 2.5f;
        /// <summary>Where the last local rating was centered: <c>body</c>, <c>all</c> or <c>death</c> (telemetry).</summary>
        public string LocalOriginSource => _localFight.LocalOriginSource;

        /// <summary>Hostiles this close to the fleet center can engage it soon: twice the common ship weapon range (500).</summary>
        internal const float LOCAL_ENGAGEMENT_RADIUS = 1000f;
        /// <summary>Reach around a zone force's capture objective in which its anti-strikecraft escorts hunt squadrons.</summary>
        internal const float ZONE_STRIKECRAFT_RADIUS = 1200f;
        /// <summary>
        /// P1c F-a (user 2026-12-05): a running local fight counts every known hostile within this radius, and a group
        /// death this close re-rates it (F-b); the local target stays while inside it.
        /// </summary>
        internal const float FIGHT_RATING_RADIUS = 2f * LOCAL_ENGAGEMENT_RADIUS;
        /// <summary>Seconds after station damage during which its attackers are revealed to the team.</summary>
        private const float DAMAGE_REVEAL_SECONDS = 5f;

        private readonly IShipService _shipService;
        private const float HOSTILE_INCOME_TO_FLEET_SHARE = 0.5f;
        private const float UNSEEN_FLEET_WINDOW = 90f;
        private const float OPENING_UNSEEN_GRACE_SECONDS = 180f;
        private const float MAX_UNSEEN_INVESTMENT_SHARE = 0.5f;
        private const float UNSCOUTED_FLEET_INVESTMENT = 1200f;
        /// <summary>Known hostile ships this close to the line from the pool to a zone count as its defenders.</summary>
        public const float ROUTE_DEFENDER_REACH = 800f;
        private float _hostileEconomyPressure = 1f;
        private readonly Dictionary<TeamId, int> _enemyTeamZones = new Dictionary<TeamId, int>();
        private readonly HashSet<TeamId> _rosterTeams = new HashSet<TeamId>();
        private readonly IReinforcementZonesSystem _reinforcementZonesSystem;
        private readonly IReadOnlyList<IEnemyCaptureObjectiveSource> _captureSources;
        private readonly IEntityLocator _entityLocator;
        private readonly IGameModelObserver _gameModel;
        private readonly IPlayerRoster _playerRoster;
        private readonly ForceCompositionBuilder _forceBuilder;
        private readonly HostileIntelModel _intel;
        private readonly IVisionService _vision;
        private readonly IHazardService _hazards;
        private readonly IReinforcementZoneSource _zones;
        private readonly IShipNavigationService _navigation;
        private readonly EnemyZoneObjectiveCollector _zoneObjectives;
        // W47: per-player zone memory and the hold/plan inputs of the pool zones; shared by every group builder.
        private readonly EnemyZoneCaution _zoneCaution;
        private readonly EnemyZoneHoldAssessor _zoneHold;
        private readonly EnemyNearbyForces _nearby;
        private readonly EnemyPoolZoneBuilder _poolZones;
        private readonly EnemyTeamRequestPlanner _teamRequests;
        private readonly EnemyGroupForces _group;
        private readonly EnemyRouteSafety _routeSafety;
        private readonly EnemyTargetFinder _targets;
        private readonly EnemyCapturePlanner _capture;
        private readonly HashSet<long> _stationThreats = new HashSet<long>();
        private GameEntity _defendedAsset;
        private readonly List<AiWorldSnapshot.Entry> _teamAssets = new List<AiWorldSnapshot.Entry>();
        private readonly EnemyAdvantageSmoother _advantageSmoother = new EnemyAdvantageSmoother();
        public bool CaptureReservedByOtherGroup => _capture.CaptureReservedByOtherGroup;
        public bool RecoveryActive => _recovery.IsActive;
        public bool StationCritical => _stationPressure.IsStationCritical;

        /// <summary>A known hostile ship this close to a relay makes it no landing point for a capital (W38).</summary>
        public const float CAPITAL_LANDING_SAFE_RADIUS = 1000f;

        /// <summary>
        /// The allied relay nearest <paramref name="rally"/> (the one a rally landing picks unless a station is nearer)
        /// takes a capital only when it is held by the team, uncontested and no known hostile ship stands within
        /// <see cref="CAPITAL_LANDING_SAFE_RADIUS"/> of it. Executor 1 landed alone at a relay being lost (W38).
        /// </summary>
        public bool IsCapitalRallySafe(Vector3 rally)
        {
            float nearest = float.MaxValue;
            ReinforcementZone relay = null;
            foreach (ReinforcementZone zone in _zones.Zones)
            {
                if (zone.Owner.IsNone || !_playerRoster.IsAllied(_owner.Id, zone.Owner))
                {
                    continue;
                }

                float distance = EnemyZoneGeometry.PlanarDistance(zone.Center, rally);
                if (distance >= nearest)
                {
                    continue;
                }

                nearest = distance;
                relay = zone;
            }
            if (relay == null)
            {
                return true;
            }

            foreach (AiWorldSnapshot.Entry station in _worldSnapshot.Bases)
            {
                if (_playerRoster.IsAllied(_owner.Id, station.Owner) && EnemyZoneGeometry.PlanarDistance(station.Position, rally) <= nearest)
                {
                    return true;
                }
            }

            if (relay.IsContested)
            {
                return false;
            }

            _teamPicture.EnsureRefreshed(BattleClock.CurrentElapsed);
            foreach (HostileSighting sighting in _teamPicture.ConfidentSightings)
            {
                if (sighting.UnitTypeId.IsShip &&
                    EnemyZoneGeometry.PlanarDistance(ToVector(sighting.Position), relay.Center) <= CAPITAL_LANDING_SAFE_RADIUS)
                {
                    return false;
                }
            }

            return true;
        }

        public bool TryGetDefendedStation(out Vector3 position)
        {
            position = default;
            if (!_stationPressure.HasPressure ||
                !_entityLocator.TryGetEntity(_stationPressure.StationId, out GameEntity station) ||
                station.Status.IsDestroyed)
            {
                return false;
            }

            position = station.GetFacade<IEntityTransformFacade>().Transform.position;
            return true;
        }

        /// <summary>Remembered threats around the defended station; the station attacker sets the rear direction
        /// when no threat is near the station itself.</summary>
        public void FillDefenseDeploymentThreats(PlacementThreatSnapshot threats)
        {
            _recovery.FillPlacementThreats(threats);
            if (_stationPressure.HasThreatPosition)
            {
                threats.SetApproach(_stationPressure.ThreatX, _stationPressure.ThreatZ);
            }
        }

        public AllyAiMarkerSource AlliedMarkers { get; }
        public TeamAiCooperation TeamCooperation => _teamPicture.Cooperation;
        private readonly List<FormationPoint> _formationPositions = new List<FormationPoint>();
        private readonly List<float> _formationRadii = new List<float>();

        private readonly PlayerSlot _owner;
        private readonly EnemyFactionModel _faction;
        private readonly List<IShipEntity> _assaultCapitals = new List<IShipEntity>();
        private readonly IProductionAccess _productionAccess;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly TeamAiPicture _teamPicture;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private static readonly ProfilerMarker FIND_RAID_TARGET_MARKER = new ProfilerMarker("EnemyAI.Context.FindRaidTarget");
        private static readonly ProfilerMarker SELECT_CAPTURE_OBJECTIVE_MARKER = new ProfilerMarker("EnemyAI.Context.SelectCaptureObjective");
        private static readonly ProfilerMarker BUILD_BASE_THREAT_MARKER = new ProfilerMarker("EnemyAI.Context.BuildBaseThreat");
        private static readonly ProfilerMarker FORCE_BUILDS_MARKER = new ProfilerMarker("EnemyAI.Context.ForceBuilds");
        private static readonly ProfilerMarker ADD_TARGET_FORCE_MARKER = new ProfilerMarker("EnemyAI.Context.AddTargetForce");
#endif
        private readonly ForceComposition _combinedStrikeForce = new ForceComposition();
        private readonly ForceComposition _rememberedFleetForce = new ForceComposition();
        private readonly ForceComposition _baseThreatForce = new ForceComposition();
        private readonly ForceComposition _stationDefenders = new ForceComposition();
        private readonly ForceComposition _flankHostiles = new ForceComposition();
        private readonly ForceComposition _defenseWithWave = new ForceComposition();
        private readonly ForceComposition _fleetForce = new ForceComposition();
        private readonly ForceComposition _outmatchingArmada = new ForceComposition();
        private Predicate<HostileSighting> _includeStationThreat;

        // Created by the player's main builder; group builders share its late-game flags, trade ledgers and
        // reinforcement budget.
        private readonly EnemyFleetSituation _fleet;
        private readonly EnemyLocalFightBuilder _localFight;
        // W49: the gathering point a retreating group is heading for, kept until it is reached.
        private Vector3? _retreatPoint;
        private readonly IPlayerRegistry _playerRegistry;
        private readonly EnemyStrikeSituation _strike;

        public EnemyStrategicContextBuilder(
            IShipService shipService,
            IReinforcementZonesSystem reinforcementZonesSystem,
            IReadOnlyList<IEnemyCaptureObjectiveSource> captureSources,
            IEntityLocator entityLocator,
            IGameModelObserver gameModel,
            IPlayerRoster playerRoster,
            ForceCompositionBuilder forceBuilder,
            TeamIntelRegistry intelRegistry,
            IVisionService vision,
            PlayerSlot owner,
            IProductionAccess productionAccess,
            IHazardService hazards,
            IReinforcementZoneSource zones,
            IShipNavigationService navigation,
            EnemyStationPressureTracker stationPressure,
            EnemyRecoveryAnchor recovery,
            AiWorldSnapshot worldSnapshot,
            TeamAiPictureRegistry teamPictures, EnemyFactionModel faction, IPlayerRegistry playerRegistry)
        {
            _playerRegistry = playerRegistry;
            _vision = vision;
            _hazards = hazards;
            _intel = intelRegistry.Get(owner.Team);
            _forceBuilder = forceBuilder;
            _shipService = shipService;
            _reinforcementZonesSystem = reinforcementZonesSystem;
            _captureSources = captureSources;
            foreach (IEnemyCaptureObjectiveSource source in captureSources)
            {
                if (source is AllyAiMarkerSource markers)
                {
                    AlliedMarkers = markers;
                }
            }

            _entityLocator = entityLocator;
            _gameModel = gameModel;
            _owner = owner;
            _faction = faction;
            _productionAccess = productionAccess;
            _playerRoster = playerRoster;
            _zones = zones;
            _navigation = navigation;
            _stationPressure = stationPressure;
            _recovery = recovery;
            _worldSnapshot = worldSnapshot;
            _teamPicture = teamPictures.GetOrCreate(owner);
            _nearby = new EnemyNearbyForces(owner, playerRoster, forceBuilder, worldSnapshot, _teamPicture, vision, _intel);
            _zoneObjectives = new EnemyZoneObjectiveCollector(zones, playerRoster, worldSnapshot, vision, _teamPicture,
                forceBuilder, _intel, owner.Id);
            _zoneCaution = new EnemyZoneCaution();
            _zoneHold = new EnemyZoneHoldAssessor(zones, playerRoster, worldSnapshot, _teamPicture, forceBuilder, owner.Id,
                _zoneCaution);
            _group = new EnemyGroupForces(owner, playerRoster, forceBuilder, worldSnapshot, _teamPicture, _intel, _nearby,
                captureSources, vision);
            _routeSafety = new EnemyRouteSafety(owner, playerRoster, worldSnapshot, zones, _teamPicture, vision, navigation,
                hazards, _zoneObjectives, stationPressure, recovery, _intel, entityLocator, _group);
            _targets = new EnemyTargetFinder(owner, playerRoster, worldSnapshot, _teamPicture, _intel, vision, entityLocator,
                _group, _routeSafety, forceBuilder);
            _capture = new EnemyCapturePlanner(owner, playerRoster, worldSnapshot, zones, _teamPicture, captureSources,
                AlliedMarkers, _intel, vision, entityLocator, _zoneObjectives, _group, _routeSafety, _targets);
            _fleet = new EnemyFleetSituation();
            _localFight = new EnemyLocalFightBuilder(owner, playerRoster, forceBuilder, _teamPicture, entityLocator, _group,
                _nearby, _targets, _fleet.GetTradeLedger);
            _strike = new EnemyStrikeSituation(owner, playerRoster, worldSnapshot, _teamPicture, _intel, vision,
                entityLocator, forceBuilder, navigation, stationPressure, _zoneObjectives, playerRegistry, _group, _nearby,
                _routeSafety);
            _poolZones = new EnemyPoolZoneBuilder(owner, playerRoster, worldSnapshot, zones, _teamPicture, forceBuilder,
                vision, _zoneObjectives, _zoneHold, _group, _targets, _capture, _fleet);
            _teamRequests = new EnemyTeamRequestPlanner(owner, playerRoster, worldSnapshot, zones, _teamPicture,
                forceBuilder, _intel, stationPressure, _group, _nearby, _targets, _capture, _fleet);
        }

        private EnemyStrategicContextBuilder(EnemyStrategicContextBuilder source)
        {
            _playerRegistry = source._playerRegistry;
            _shipService = source._shipService;
            _reinforcementZonesSystem = source._reinforcementZonesSystem;
            _captureSources = source._captureSources;
            AlliedMarkers = source.AlliedMarkers;
            _entityLocator = source._entityLocator;
            _gameModel = source._gameModel;
            _playerRoster = source._playerRoster;
            _forceBuilder = source._forceBuilder;
            _intel = source._intel;
            _vision = source._vision;
            _hazards = source._hazards;
            _zones = source._zones;
            _navigation = source._navigation;
            _owner = source._owner;
            _faction = source._faction;
            _productionAccess = source._productionAccess;
            _stationPressure = source._stationPressure;
            _recovery = source._recovery;
            _worldSnapshot = source._worldSnapshot;
            _teamPicture = source._teamPicture;
            _nearby = new EnemyNearbyForces(_owner, _playerRoster, _forceBuilder, _worldSnapshot, _teamPicture, _vision,
                _intel);
            _zoneObjectives = new EnemyZoneObjectiveCollector(_zones, _playerRoster, _worldSnapshot, _vision, _teamPicture,
                _forceBuilder, _intel, _owner.Id);
            _zoneCaution = source._zoneCaution;
            _zoneHold = source._zoneHold;
            _group = new EnemyGroupForces(_owner, _playerRoster, _forceBuilder, _worldSnapshot, _teamPicture, _intel,
                _nearby, _captureSources, _vision);
            _routeSafety = new EnemyRouteSafety(_owner, _playerRoster, _worldSnapshot, _zones, _teamPicture, _vision,
                _navigation, _hazards, _zoneObjectives, _stationPressure, _recovery, _intel, _entityLocator, _group);
            _targets = new EnemyTargetFinder(_owner, _playerRoster, _worldSnapshot, _teamPicture, _intel, _vision,
                _entityLocator, _group, _routeSafety, _forceBuilder);
            _capture = new EnemyCapturePlanner(_owner, _playerRoster, _worldSnapshot, _zones, _teamPicture, _captureSources,
                AlliedMarkers, _intel, _vision, _entityLocator, _zoneObjectives, _group, _routeSafety, _targets);
            _fleet = source._fleet;
            _localFight = new EnemyLocalFightBuilder(_owner, _playerRoster, _forceBuilder, _teamPicture, _entityLocator,
                _group, _nearby, _targets, _fleet.GetTradeLedger);
            _strike = new EnemyStrikeSituation(_owner, _playerRoster, _worldSnapshot, _teamPicture, _intel, _vision,
                _entityLocator, _forceBuilder, _navigation, _stationPressure, _zoneObjectives, _playerRegistry, _group,
                _nearby, _routeSafety);
            _poolZones = new EnemyPoolZoneBuilder(_owner, _playerRoster, _worldSnapshot, _zones, _teamPicture, _forceBuilder,
                _vision, _zoneObjectives, _zoneHold, _group, _targets, _capture, _fleet);
            _teamRequests = new EnemyTeamRequestPlanner(_owner, _playerRoster, _worldSnapshot, _zones, _teamPicture,
                _forceBuilder, _intel, _stationPressure, _group, _nearby, _targets, _capture, _fleet);
        }

        /// <summary>
        /// Bank, free-capacity credits and build delay of this AI (W63 addendum), set by its controller every cycle.
        /// Until set, only income counts as own reinforcement. Shared by every group builder of the player.
        /// </summary>
        public EnemyReinforcementBudget OwnReinforcement
        {
            get => _fleet.OwnReinforcement;
            set => _fleet.OwnReinforcement = value;
        }

        /// <summary>
        /// This player's loss-exchange ledger against <paramref name="hostileTeam"/> (W67), shared by its groups.
        /// <see cref="EnemyTradeLedger.ExpectedGain"/> rates an attack; <see cref="EnemyTradeLedger.GetCorrection"/> the trades.
        /// </summary>
        public EnemyTradeLedger GetTradeLedger(TeamId hostileTeam) => _fleet.GetTradeLedger(hostileTeam);

        private float GetTradeCorrection(PlayerId hostile, float now) =>
            hostile.IsNone ? 1f : GetTradeLedger(_playerRoster.Get(hostile).Team).GetCorrection(now);

        public EnemyStrategicContextBuilder CreateGroupBuilder() => new EnemyStrategicContextBuilder(this);

        /// <summary>Per-builder state the context pieces read (tests).</summary>
        internal EnemyGroupForces Group => _group;

        /// <summary>Route and objective safety of this builder (tests).</summary>
        internal EnemyRouteSafety RouteSafety => _routeSafety;

        /// <summary>Target picks and sticky targets of this builder (tests).</summary>
        internal EnemyTargetFinder Targets => _targets;

        /// <summary>Capture objective selection of this builder (tests).</summary>
        internal EnemyCapturePlanner Capture => _capture;

        /// <summary>Local fight rating and group deaths of this builder (tests).</summary>
        internal EnemyLocalFightBuilder LocalFight => _localFight;

        /// <summary>
        /// Rates every zone for the whole ship pool as seen from <paramref name="home"/>: the allocator's input.
        /// Zones an allied AI reserved are left out. Borrowed until the next call on this builder. Priorities carry no
        /// travel from home: the allocator charges the travel of its nearest free ship (W49). Each zone gets its hold
        /// inputs and plan (W47, <see cref="EnemyZoneHoldAssessor"/>).
        /// </summary>
        /// <param name="origin">Where the pool stands; ships on the way from it to a zone defend that zone.</param>
        public IReadOnlyList<EnemyZoneObjective> CollectPoolZones(Vector3 home, float speed, Vector3? origin = null) =>
            _poolZones.CollectPoolZones(home, speed, origin);

        /// <summary>The reinforcement zone of a pool zone; null for a lone site.</summary>
        public ReinforcementZone GetPoolZone(int area) => _poolZones.GetPoolZone(area);

        public Vector3 GetPoolZoneCenter(int area) => _poolZones.GetPoolZoneCenter(area);

        public Vector3 GetPoolStagingPoint(int area, Vector3 home) => _capture.GetStagingPoint(area, home);

        /// <summary>
        /// Where the ships of a pool zone with <see cref="EnemyZonePlan.HoldBackAndCounter"/> wait: just outside the zone
        /// edge toward its staging point, ready to hit the retake.
        /// </summary>
        public Vector3 GetPoolHoldBackPoint(int area, Vector3 home) => _poolZones.GetPoolHoldBackPoint(area, home);

        /// <summary>Where the reserve waits when no zone needs a force: ahead of home, toward the map center.</summary>
        public Vector3 GetIdleGatherPoint(Vector3 home) => _capture.GetHomeGatherPoint(home, CenterPosition ?? home);

        /// <summary>Some enemy team holds more uncontested zones than this AI's team.</summary>
        public bool IsBehindOnZones() => IsBehindOnZones(CountTeamHeldZones(_owner.Id, out _));

        /// <summary>The team holds an uncontested outer (non-center) zone.</summary>
        /// <summary>Living stations this AI owns.</summary>
        public int CountOwnStations()
        {
            int count = 0;
            foreach (AiWorldSnapshot.Entry station in _worldSnapshot.Bases)
            {
                if (station.Owner == _owner.Id)
                {
                    count++;
                }
            }

            return count;
        }

        public bool HoldsOuterZone() => _capture.HoldsOuterZone();

        /// <summary>Economy stands: an outer zone held and at least one own mine running.</summary>
        public bool HasStrongEconomy() => _capture.HasStrongEconomy();

        /// <summary>Where this AI gathers: its primary station, else a station it still owns, else its home zone.</summary>
        public Vector3 GetHome(Vector3 fallback)
        {
            GameEntity ownBase = FindOwnBase(fallback);
            return ownBase != null ? ownBase.GetFacade<IEntityTransformFacade>().Transform.position :
                GetHomeWithoutStation(fallback);
        }

        private Vector3 GetHomeWithoutStation(Vector3 fallback)
        {
            foreach (AiWorldSnapshot.Entry station in _worldSnapshot.Bases)
            {
                if (station.Owner == _owner.Id)
                {
                    return station.Position;
                }
            }

            return _reinforcementZonesSystem.TryGetDefaultZoneCenter(_owner.Id, out Vector3 zone) ? zone : fallback;
        }

        /// <summary>Fills <paramref name="force"/> with the ship at its current strength; false when it is gone.</summary>
        public bool TryBuildShipForce(IShipEntity ship, ForceComposition force)
        {
            force.Clear();
            if (!_entityLocator.TryGetEntity(ship.EntityId, out GameEntity entity) ||
                entity.Status.IsDestroyed || !entity.Status.HasUnits)
            {
                return false;
            }

            _forceBuilder.AddUnit(force, entity);
            return true;
        }

        public void RecordZoneAllocation(string details) =>
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "zoneAlloc", details);

        public string GetExpansionReservationId(ReinforcementZone zone) => _poolZones.GetExpansionReservationId(zone);

        public bool IsExpansionZoneReservedByAlly(ReinforcementZone zone) => _poolZones.IsExpansionZoneReservedByAlly(zone);

        /// <summary>
        /// A Defend request for an allied AI station under pressure when this player's main force is free (no station
        /// pressure of its own) and every answering allied main force together with the station's defenders beats the
        /// attackers (<see cref="TeamAiCooperation.TryGetDefenseAssignment"/>); recovery does not block it. Null otherwise.
        /// User 2026-12-04: a lost fight, or a fleet pressed at home while the allied station faces the larger threat,
        /// still answers as a last resort (<see cref="TeamAiCooperation.TryGetLastResortDefense"/>) and holds at the
        /// station; only an own station about to fall keeps the fleet.
        /// </summary>
        /// <remarks>
        /// S5: <paramref name="attacker"/> is the known hostile ship nearest the station (the answer attacks it); null
        /// attack-moves to the station. An answer with no known attacker and no hostile near the group for
        /// <see cref="ALLY_DEFENSE_IDLE_SECONDS"/> is released for <see cref="ALLY_DEFENSE_RELEASE_SECONDS"/>, so the
        /// normal decision (an assault as relief) runs.
        /// </remarks>
        public TacticalMarker SelectAllyDefenseRequest(out GameEntity attacker) =>
            _teamRequests.SelectAllyDefenseRequest(out attacker);

        /// <summary>See <see cref="EnemyTeamRequestPlanner.IsAllyDefenseThreatLarger"/>.</summary>
        public bool IsAllyDefenseThreatLarger(PlayerId requester) => _teamRequests.IsAllyDefenseThreatLarger(requester);

        /// <summary>S5: an ally-defence answer with nothing to fight this long is released.</summary>
        public const float ALLY_DEFENSE_IDLE_SECONDS = 30f;
        /// <summary>S5: a released ally-defence answer is not taken again for this long.</summary>
        public const float ALLY_DEFENSE_RELEASE_SECONDS = TeamAiCooperation.ZONE_STRIKE_SECONDS;

        /// <summary>
        /// A team station is under pressure, or a hostile armada threatens a team station or held zone. Zone forces then
        /// keep only what they need and the rest stays with the main force. Set by <see cref="AssessStation"/>.
        /// </summary>
        public bool LateGameSituation
        {
            get => _fleet.LateGameSituation;
            private set => _fleet.LateGameSituation = value;
        }

        /// <summary>A station of this AI or of an allied AI is under pressure. Set by <see cref="AssessStation"/>.</summary>
        public bool TeamStationPressure
        {
            get => _fleet.TeamStationPressure;
            private set => _fleet.TeamStationPressure = value;
        }

        /// <summary>
        /// S4 end game, by situation: the station is at its top level and the unit cap is full or an assault surplus is
        /// banked. The center no longer holds the fleet; zone forces return to the main force. Set by <see cref="AssessStation"/>.
        /// </summary>
        public bool EndGameSituation
        {
            get => _fleet.EndGameSituation;
            private set => _fleet.EndGameSituation = value;
        }

        /// <summary>
        /// S3: the whole fleet rates at least the attack ratio at the focused hostile station and the unit cap is full
        /// or an assault surplus is banked: zone forces keep only what their zone needs, the rest gathers to strike.
        /// Set by <see cref="AssessStation"/>.
        /// </summary>
        /// <summary>This AI's money at the last reinforcement report.</summary>
        public float OwnBank => OwnReinforcement.Bank;

        public bool PressSituation
        {
            get => _fleet.PressSituation;
            private set => _fleet.PressSituation = value;
        }

        /// <summary>S3: assault capitals over the whole fleet (every group). Set by <see cref="AssessStation"/>.</summary>
        public int FleetAssaultCapitals
        {
            get => _fleet.FleetAssaultCapitals;
            private set => _fleet.FleetAssaultCapitals = value;
        }

        /// <summary>
        /// Copies the armada that threatens a team asset and outmatches the whole own fleet with the available allied
        /// main forces, while no team station is under pressure; false when there is none. Production answers it.
        /// </summary>
        /// <summary>
        /// Seconds the known hostiles within <see cref="EnemyForwardSpawnAnchors.FLANK_FIGHT_RADIUS"/> of
        /// <paramref name="enemyCenter"/> (ships, structures, stations) need to destroy <paramref name="wave"/>.
        /// </summary>
        public float GetFlankWaveHoldSeconds(ForceComposition wave, Vector3 enemyCenter)
        {
            _teamPicture.EnsureRefreshed(BattleClock.CurrentElapsed);
            _nearby.BuildHostilesNear(_flankHostiles, enemyCenter, EnemyForwardSpawnAnchors.FLANK_FIGHT_RADIUS);
            return _flankHostiles.IsEmpty ? float.PositiveInfinity : CombatMatchup.TimeToDestroy(_flankHostiles, wave);
        }

        /// <summary>
        /// The pressured station's defense with <paramref name="wave"/> added, against its known attackers (last
        /// <see cref="AssessStation"/>); infinity without pressure or a known attacker.
        /// </summary>
        public float RateStationDefenseWith(ForceComposition wave)
        {
            if (!_stationPressure.HasPressure || _baseThreatForce.IsEmpty)
            {
                return float.PositiveInfinity;
            }

            _defenseWithWave.CopyFrom(_stationDefenders);
            _defenseWithWave.Add(wave);
            return CombatMatchup.Advantage(_defenseWithWave, _baseThreatForce);
        }

        public bool TryCopyOutmatchingArmada(ForceComposition armada)
        {
            if (_outmatchingArmada.IsEmpty)
            {
                return false;
            }

            armada.CopyFrom(_outmatchingArmada);
            return true;
        }

        /// <summary>
        /// The main force's answer to the most dangerous armada that threatens a team station or held zone (W53), rated
        /// like the fleet (W63): what each side can bring to the asset within the reach window, plus reinforcements.
        /// An Attack toward the armada only when the team's ships alone beat it by the attack ratio; else a Defend at
        /// the asset, where its platforms and stations fight too. Null under own station pressure, while hunting,
        /// assaulting, defending or retreating, or with no such armada; a null answer resets the response hold (W49).
        /// </summary>
        public TacticalMarker SelectArmadaResponse(EnemyStrategicState planned, out string reason) =>
            _teamRequests.SelectArmadaResponse(planned, out reason);

        private float RateAgainstArmada(ForceComposition own, float ownValue, HostileArmada armada, bool atAsset) =>
            RateReachAt(own, ownValue, armada.AssetPosition, atAsset);

        /// <summary>
        /// W63 rating at <paramref name="area"/> on the fleet-advantage scale: <paramref name="own"/> (worth
        /// <paramref name="ownValue"/> credits) plus the team's other units that can be within
        /// <see cref="LOCAL_ENGAGEMENT_RADIUS"/> of the area in <see cref="EnemyFleetRating.REACH_WINDOW_SECONDS"/>, against
        /// the known hostile units that can, both sides with the reinforcement credits of the last
        /// <see cref="Build"/>. With <paramref name="withStructures"/> the team's armed platforms and stations at the area
        /// fight too (a fight held there). Call it on a group builder after its Build: the group's own ships are the ones
        /// left out of the team's units.
        /// </summary>
        public float RateReachAt(ForceComposition own, float ownValue, Vector3 area, bool withStructures) =>
            _group.RateReachAt(own, ownValue, area, withStructures);

        /// <summary>W63 reach rating of this group at a hostile target, with the loss-exchange correction (W67).</summary>
        private float RateAtTarget(GameEntity target, float tradeCorrection) => ClampAdvantage(tradeCorrection *
            RateReachAt(_group.OwnForce, _group.OwnForceValue, target.GetFacade<IEntityTransformFacade>().Transform.position, false));

        /// <summary>
        /// The assault's capital requirement: an allied assault needs none; otherwise
        /// <see cref="EnemyFactionModel.MINIMUM_ASSAULT_CAPITALS"/>. At the unit cap no capital can join, so a fleet that
        /// clearly outmatches the target (decisive surplus, or the end game at 2 : 1) goes without them
        /// (faction sweep 2026-12-05: leaders with 0–1 capitals banked 100k+ and never assaulted).
        /// </summary>
        internal static bool HasAssaultCapitals(int capitals, bool allyAssault, bool capitalCapped,
            bool decisiveSurplus, bool endGame, float assaultRaw) =>
            allyAssault || capitals >= EnemyFactionModel.MINIMUM_ASSAULT_CAPITALS || assaultRaw >= PUSH_ADVANTAGE ||
            capitalCapped && (decisiveSurplus || endGame && assaultRaw >= ASSAULT_KEEP_ADVANTAGE);

        /// <summary>The point lies in a zone (outer or center) a hostile team owns.</summary>
        private bool IsInHostileZone(Vector3 position)
        {
            foreach (ReinforcementZone zone in _zones.Zones)
            {
                if (!zone.Owner.IsNone && _playerRoster.IsHostile(_owner.Id, zone.Owner) &&
                    EnemyZoneGeometry.IsInZone(zone, position))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>W47 AllyCombined: asks the team for a combined strike on a pool zone (see <see cref="TeamAiCooperation.RequestZoneStrike"/>).</summary>
        public void RequestAllyZoneStrike(string zoneId, Vector3 center, Vector3 staging, ForceComposition needed,
            bool committed) =>
            _teamRequests.RequestAllyZoneStrike(zoneId, center, staging, needed, committed);

        /// <summary>W47 AllyCombined: no zone of this player waits for an ally any more.</summary>
        public void ClearAllyZoneStrike() => _teamRequests.ClearAllyZoneStrike();

        /// <summary>
        /// W47 AllyCombined, answering side: a Defend marker for the main force at an allied player's combined zone
        /// strike (its staging point, then the zone once the ally attacks). Null in the opening, under own or team
        /// station pressure (the answer is released), while the main force defends or retreats, or with no request.
        /// </summary>
        public TacticalMarker SelectAllyZoneStrike(EnemyStrategicState planned, out string reason) =>
            _teamRequests.SelectAllyZoneStrike(planned, out reason);

        /// <summary>The main force joins a fight its human ally fights and the team wins (see the planner).</summary>
        public TacticalMarker SelectHumanAllyPush(EnemyStrategicState planned, out string reason, out GameEntity target) =>
            _teamRequests.SelectHumanAllyPush(planned, out reason, out target);

        /// <summary>W47 AllyCombined: ships of an allied player (not this one) can reach the area in the reach window.</summary>
        public bool CanAlliesReach(Vector3 area) => _teamRequests.CanAlliesReach(area);

        /// <summary>W48: a known hostile armada threatens a team station.</summary>
        public bool IsArmadaThreateningTeamStation() => _teamRequests.IsArmadaThreateningTeamStation();

        /// <summary>
        /// W48: where a last stand gathers: beside the living team station with the most team platforms within
        /// 2000 units (ties: the nearest to <paramref name="origin"/>), on its side toward the map center and clear of its
        /// hull. False when the team has no living station.
        /// </summary>
        public bool TryGetLastStandPoint(Vector3 origin, out Vector3 point) =>
            _teamRequests.TryGetLastStandPoint(origin, out point);

        /// <summary>W68: the team sees some part of the pool zone now, so its defenders are fresh.</summary>
        public bool IsPoolZoneVisible(int area) => _poolZones.IsPoolZoneVisible(area);

        /// <summary>
        /// Late-game situation for this cycle: team station pressure, or an armada threatening a team asset. The
        /// armada the whole own fleet and the team cannot hold at the asset is kept for production.
        /// </summary>
        private void UpdateArmadaSituation(IReadOnlyList<IShipEntity> ships, Vector3 origin, float now)
        {
            bool teamPressure = _stationPressure.HasPressure || _teamPicture.Cooperation.HasDefenseRequest(now);
            TeamStationPressure = teamPressure;
            _fleetForce.Clear();
            float fleetValue = 0f;
            int fleetCapitals = 0;
            _group.ReachExcluded.Clear();
            foreach (IShipEntity ship in ships)
            {
                if (!_entityLocator.TryGetEntity(ship.EntityId, out GameEntity entity) || entity.Status.IsDestroyed ||
                    !entity.Status.HasUnits)
                {
                    continue;
                }

                _forceBuilder.AddUnit(_fleetForce, entity);
                UnitTypeId unitType = entity.GetFacade<IUnitTypeFacade>().UnitTypeId;
                fleetValue += _forceBuilder.GetProfile(unitType).Price;
                _group.ReachExcluded.Add(entity.Id);
                if (_faction.CurrentLevel >= 4 && unitType.IsShip &&
                    _faction.IsAssaultCapital(unitType.ShipType, entity.Status.ShipClass))
                {
                    fleetCapitals++;
                }
            }
            FleetAssaultCapitals = fleetCapitals;
            PlayerId focusEnemy = _targets.FindFocusEnemy(origin);
            _hostileEconomyPressure = _group.GetHostileEconomyPressure(focusEnemy);
            _group.UpdateReinforcementCredits(OwnReinforcement);
            // S3 / S4: production has nothing left to spend on but the fleet; whether the fleet goes is its strength.
            bool spendsOnFleet = _faction.IsAtUnitCap || _faction.HasAssaultSurplus;
            EndGameSituation = spendsOnFleet && _faction.IsAtTopLevel;
            GameEntity hostileBase = spendsOnFleet
                ? _targets.FindClosestEntity(SpaceStationRoles.IsPlayerBase, owner => owner == focusEnemy, origin) : null;
            PressSituation = hostileBase != null && !_fleetForce.IsEmpty &&
                ClampAdvantage(GetTradeCorrection(focusEnemy, now) * RateReachAt(_fleetForce, fleetValue,
                    hostileBase.GetFacade<IEntityTransformFacade>().Transform.position, false)) >=
                EnemyAiDifficultyProfile.Get(_owner.Difficulty).RequiredAttackRatio;
            HostileArmada worst = null;
            float advantage = float.PositiveInfinity;
            foreach (HostileArmada armada in _teamPicture.Armadas)
            {
                if (!armada.ThreatensHeldAsset ||
                    !EnemyStrikeRules.IsArmada(armada, CombatMatchup.Advantage(_fleetForce, armada.Strength)))
                {
                    continue;
                }

                float value = RateAgainstArmada(_fleetForce, fleetValue, armada, true);
                if (value >= advantage)
                {
                    continue;
                }

                worst = armada;
                advantage = value;
            }
            LateGameSituation = teamPressure || worst != null;
            _outmatchingArmada.Clear();
            if (!teamPressure && worst != null &&
                advantage < EnemyAiDifficultyProfile.Get(_owner.Difficulty).RetreatAdvantage)
            {
                _outmatchingArmada.CopyFrom(worst.Strength);
            }
        }

        public bool IsMarkerApproachSafe(Vector3 point)
        {
            _teamPicture.EnsureRefreshed(BattleClock.CurrentElapsed);
            return _routeSafety.IsObjectiveSafe(ToVector(CalculateFleetCenter(_group.OwnShips)), point, AllyAiMarkerRange.REQUEST_RADIUS, false);
        }

        public bool AssessStation(IReadOnlyList<IShipEntity> ships)
        {
            float now = BattleClock.CurrentElapsed;
            _teamPicture.EnsureRefreshed(now);
            Vector3 origin = ToVector(CalculateFleetCenter(ships));
            GameEntity ownBase = FindOwnBase(origin);
            BuildBaseThreat(ownBase);
            // Allies are asked from the first station pressure on: stations fall too fast to wait until critical.
            if (ownBase != null && _stationPressure.HasPressure)
            {
                Vector3 station = ownBase.GetFacade<IEntityTransformFacade>().Transform.position;
                _includeStationThreat ??= sighting => _stationThreats.Contains(sighting.EntityId);
                _forceBuilder.BuildKnown(_baseThreatForce, _intel, now, _includeStationThreat);
                _nearby.BuildOwnNear(_stationDefenders, station, LOCAL_ENGAGEMENT_RADIUS);
                _stationPressure.DefenseAdvantage = CombatMatchup.Advantage(_stationDefenders, _baseThreatForce);
                _teamPicture.Cooperation.RequestDefense(_owner.Id, station, now, _baseThreatForce, _stationDefenders);
            }
            else
            {
                _stationPressure.DefenseAdvantage = float.PositiveInfinity;
                _teamPicture.Cooperation.ClearDefense(_owner.Id);
            }
            _teamRequests.AssessHumanAllyStations(now);
            UpdateArmadaSituation(ships, origin, now);
            _group.GroupScoped = false;
            _group.OwnShips.Clear();
            _group.OwnShips.AddRange(ships);
            _forceBuilder.Build(_group.OwnTeamForce, entity => _playerRoster.IsAllied(_owner.Id, entity.Owner));
            _forceBuilder.BuildKnown(_group.FocusTeamForce, _intel, BattleClock.CurrentElapsed,
                sighting => _playerRoster.IsHostile(_owner.Id, sighting.Owner));
            _nearby.BuildOwnNear(_group.LocalOwnForce, origin, LOCAL_ENGAGEMENT_RADIUS);
            _nearby.BuildHostilesNear(_group.LocalThreatForce, origin, LOCAL_ENGAGEMENT_RADIUS);
            UpdateRecovery(origin, ownBase, now);
            return _stationPressure.HasPressure;
        }

        /// <summary>The returned collections and their force compositions are borrowed until the next Build on this builder.</summary>
        public EnemyStrategicContext Build(IReadOnlyList<IShipEntity> ships = null,
            ISet<string> reservedCaptureObjectives = null, bool preferStrategicObjectives = false,
            bool unbuiltMinesOnly = false)
        {
            _group.PreferStrategicObjectives = preferStrategicObjectives;
            PlayerId self = _owner.Id;
            _group.GroupScoped = ships != null;
            List<IShipEntity> ownShips;
            if (ships == null)
            {
                ownShips = GetShips(self);
            }
            else
            {
                _group.OwnShips.Clear();
                for (int i = 0; i < ships.Count; i++)
                {
                    IShipEntity ship = ships[i];
                    if (_entityLocator.TryGetEntity(ship.EntityId, out GameEntity entity) &&
                        !entity.Status.IsDestroyed)
                    {
                        _group.OwnShips.Add(ship);
                    }
                }
                ownShips = _group.OwnShips;
            }
            _capture.ReservedCaptureObjectives = reservedCaptureObjectives;
            _group.IonRiskWeight = 1f;
            float groupShields = 0f;
            float groupDurability = 0f;
            _group.OwnShipIds.Clear();
            _assaultCapitals.Clear();
            float assaultInvestment = 0f;
            const float EARLY_FLEET_CREDITS_PER_SHIP = 1000f;
            float fleetInvestment = _faction.CurrentLevel >= 4 ? 0f :
                ownShips.Count * EARLY_FLEET_CREDITS_PER_SHIP;
            foreach (IShipEntity ship in ownShips)
            {
                if (_group.GroupScoped)
                {
                    _group.OwnShipIds.Add(ship.EntityId);
                }

                if (!_entityLocator.TryGetEntity(ship.EntityId, out GameEntity shipEntity))
                {
                    continue;
                }

                IHealthModelObserver health = shipEntity.Health();
                if (_faction.CurrentLevel >= 4 && shipEntity.TryGetFacade(out IUnitTypeFacade unit) && unit.UnitTypeId.IsShip &&
                    _faction.ShipFactionData.TryGetValue(unit.UnitTypeId.ShipType, out FactionData data))
                {
                    fleetInvestment += data.Price;
                    if (_faction.IsAssaultCapital(unit.UnitTypeId.ShipType, health.ShipClass))
                    {
                        _assaultCapitals.Add(ship);
                        assaultInvestment += data.Price;
                    }
                }
                float durability = health.Hull + health.Shields;
                if (durability <= 0f)
                {
                    continue;
                }

                groupShields += health.Shields;
                groupDurability += durability;
                float capitalWeight = health.ShipClass is ShipClass.Capital or ShipClass.BattleCruiser or ShipClass.Dreadnought ? 2f : 1f;
                _group.IonRiskWeight = Mathf.Max(_group.IonRiskWeight, 1f + capitalWeight * health.Shields / durability);
            }
            _group.ShieldShare = groupDurability > 0f ? groupShields / groupDurability : 0f;
            Vector3 origin = ToVector(CalculateFleetCenter(ownShips));
            GameEntity ownBase = FindOwnBase(origin);
            Vector3 home = ownBase != null ? ownBase.GetFacade<IEntityTransformFacade>().Transform.position :
                GetHomeWithoutStation(origin);
            // S6: a main force joins allied human ships fighting at a hostile station; own station pressure wins.
            GameEntity allyAssaultStation = preferStrategicObjectives && !_stationPressure.HasPressure
                ? _teamRequests.FindAllyAssaultStation(origin, BattleClock.CurrentElapsed) : null;
            PlayerId focusEnemy;
            if (allyAssaultStation == null)
            {
                focusEnemy = _targets.FindFocusEnemy(home);
            }
            else
            {
                focusEnemy = allyAssaultStation.Owner;
                _teamPicture.Cooperation.FocusEnemy = focusEnemy;
            }
            GameEntity enemyBaseTarget = allyAssaultStation ??
                _targets.FindClosestEntity(SpaceStationRoles.IsPlayerBase, owner => owner == focusEnemy, origin);
            _group.StrategicCenter = enemyBaseTarget == null ? home :
                (home + enemyBaseTarget.GetFacade<IEntityTransformFacade>().Transform.position) * 0.5f;
            float now = BattleClock.CurrentElapsed;
            _teamPicture.EnsureRefreshed(now);
            _targets.FleetTarget = _targets.FindClosestKnownShip(origin, now);
            GameEntity enemyFleetTarget = _targets.FleetTarget;
            int focusTeamShipCount = _targets.CountKnownShips(focusEnemy, now);
            _hostileEconomyPressure = _group.GetHostileEconomyPressure(focusEnemy);
            int ownedCapturableZoneCount = _reinforcementZonesSystem.GetOwnedCapturableZoneCount(self);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (FORCE_BUILDS_MARKER.Auto())
            {
#endif
            _group.OwnForceValue = _forceBuilder.Build(_group.OwnForce, entity => entity.Owner == self &&
                (!_group.GroupScoped || _group.OwnShipIds.Contains(entity.Id)));
            if (ships == null)
                {
                    _forceBuilder.Build(_group.OwnTeamForce, entity => _playerRoster.IsAllied(self, entity.Owner));
                }

                _forceBuilder.BuildKnown(_group.FocusTeamForce, _intel, now,
                sighting => focusEnemy != PlayerId.None && _playerRoster.IsAllied(focusEnemy, sighting.Owner));
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            }
#endif
            GameEntity defenseTarget;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (BUILD_BASE_THREAT_MARKER.Auto())
            {
#endif
            defenseTarget = BuildBaseThreat(ownBase);
            _forceBuilder.BuildKnown(_baseThreatForce, _intel, now, sighting => _stationThreats.Contains(sighting.EntityId));
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            }
#endif
            Vector3 localOrigin;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (FORCE_BUILDS_MARKER.Auto())
            {
#endif
            localOrigin = _localFight.BuildLocalForces(ownShips, origin, now);
            // User 2026-12-07: a fight in an ion storm is rated as it will be fought, without shields on either side
            // (ships still flying in keep theirs until they enter).
            if (_routeSafety.IsInIonStorm(localOrigin))
            {
                _group.LocalOwnForce.RemoveShields();
                _group.LocalThreatForce.RemoveShields();
            }
            _group.LocalOrigin = localOrigin;
            _group.BuiltOwnBase = ownBase;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            }
#endif
            _targets.SiegeFight = _stationPressure.HasPressure || TeamStationPressure ||
                                  _targets.IsNearHostileBase(localOrigin);
            _targets.LocalThreat = _targets.FindLocalThreat(localOrigin, now);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (FIND_RAID_TARGET_MARKER.Auto())
            {
#endif
            _targets.RaidTarget = _targets.FindRaidTarget(origin, now);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            }
#endif
            if (!_group.GroupScoped)
            {
                UpdateRecovery(origin, ownBase, now);
            }

            ForceComposition strikeForce = _group.OwnForce;
            if (ships != null && preferStrategicObjectives)
            {
                // Allied main forces aimed at the same enemy attack together once their summed strength passes.
                // P2: a force that pulls back or recovers is no help to allies; allies count it only where its
                // slowest ship arrives within the reach window.
                float slowest = float.PositiveInfinity;
                for (int i = 0; i < ownShips.Count; i++)
                {
                    if (ownShips[i].NavigationSpeed > 0f)
                    {
                        slowest = Mathf.Min(slowest, ownShips[i].NavigationSpeed);
                    }
                }

                _teamPicture.Cooperation.PublishStrike(self, _group.OwnForce, focusEnemy, origin,
                    !_stationPressure.HasPressure && !_recovery.IsActive && !IsRetreating(ownShips), now, slowest);
                _combinedStrikeForce.CopyFrom(_group.OwnForce);
                _teamPicture.Cooperation.AddAlliedStrikeStrength(_combinedStrikeForce, self, focusEnemy, origin, now);
                strikeForce = _combinedStrikeForce;
            }
            // Zones are rated for the force that would go: the main force counts allied strike strength.
            _group.AssessedForce = strikeForce;
            _group.Home = home;
            int teamHeldZones = CountTeamHeldZones(self, out bool hasZoneMajority);
            _capture.BehindOnZones = IsBehindOnZones(teamHeldZones);
            EnemyCaptureObjective captureObjective;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (SELECT_CAPTURE_OBJECTIVE_MARKER.Auto())
            {
#endif
            captureObjective = _capture.SelectCaptureObjective(origin, now, unbuiltMinesOnly);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            }
#endif
            // An outmatched group away from held ground pulls back to its gathering point instead of dying in place.
            // The live local rating with this tick's loss exchange, as the decision rates it below.
            float liveLocal = ClampAdvantage(CombatMatchup.Advantage(_group.LocalOwnForce, _group.LocalThreatForce) *
                GetTradeCorrection(focusEnemy, now));
            Vector3? withdrawPoint = _routeSafety.FindWithdrawPoint(origin, home,
                EnemyStrategicDecisionModel.IsLosingFight(liveLocal, _localFight.FightStartRaw) ||
                AssignedZoneId != null && !_group.LocalThreatForce.IsEmpty &&
                EnemyStrategicDecisionModel.IsCaptureFightLost(liveLocal));
            // W49: a group already retreating keeps the point it retreats to until it gets there.
            bool retreating = _group.GroupScoped && !_stationPressure.HasPressure && IsRetreating(ownShips);
            // A kept point whose route now crosses hostile ground is dropped for a new one (2026-11-28: retreats kept
            // heading through the center the enemy had taken).
            if (retreating && _retreatPoint.HasValue && !_routeSafety.CrossesHostileGround(origin, _retreatPoint.Value))
            {
                withdrawPoint = _retreatPoint;
            }
            else
            {
                _retreatPoint = withdrawPoint;
            }

            bool reachedRetreatPoint = !retreating || !_retreatPoint.HasValue ||
                EnemyZoneGeometry.PlanarDistance(origin, _retreatPoint.Value) <= FleetCohesion.RADIUS;
            Vector3? retreatAnchor = withdrawPoint ?? _routeSafety.FindRetreatAnchor(origin, ownBase);
            ReinforcementZone center = EnemyZoneGeometry.GetCenter(_zones.Zones);
            bool securedCenter = center != null && !center.IsContested && _playerRoster.IsAllied(self, center.Owner);
            // Never guard a zone the team does not hold; a group too weak for every zone gathers at its staging point.
            Vector3? stagingPoint = _capture.AssembleArea >= 0 ? _capture.GetStagingPoint(_capture.AssembleArea, home) : (Vector3?)null;
            // A zone force whose zone has nothing left to take guards the zone's nearest own satellite.
            Vector3? guardPosition = stagingPoint ?? (AssignedZoneId != null
                ? captureObjective == null
                    ? ZoneHoldsBack ? ZoneGuardPoint : FindOwnSatelliteInAssignedZone(origin) ?? ZoneGuardPoint
                    : null
                : (preferStrategicObjectives && securedCenter ? center.Center : (Vector3?)null) ?? FindNearbyHeldZone(origin));
            // The reserve always gathers at one point: the held center, else the staging point of the next zone, else home.
            if (IsReserve)
            {
                guardPosition = LastStandPoint ??
                (securedCenter ? center.Center : ReserveStagingPoint ?? GetIdleGatherPoint(home));
            }
            // User 2026-12-07: a fleet waits, gathers and guards where its shields recover: a rest point inside an ion
            // storm moves out toward home. Captures themselves are unchanged.
            if (guardPosition.HasValue)
            {
                guardPosition = _routeSafety.MoveOutOfIonStorm(guardPosition.Value, home);
            }

            string recoveryReason = withdrawPoint.HasValue ? "Outmatched away from held ground; pull back to the gathering point." :
                retreatAnchor.HasValue
                ? "Validated a nearby allied retreat anchor."
                : "No safe local retreat anchor.";
            float baseThreatRatio = _baseThreatForce.IsEmpty
                ? 0f
                : 1f / CombatMatchup.Advantage(_group.OwnForce, _baseThreatForce);

            float localRaw = CombatMatchup.Advantage(_group.LocalOwnForce, _group.LocalThreatForce);
            if (_group.GroupScoped)
            {
                _localFight.RecordFight(ownShips, localOrigin, localRaw, now);
            }
            // W63: the group against what can reach its area in the reach window, both sides with the credits they turn
            // into ships in that time (hostile: estimated income; the unseen estimate below is its unseen fleet). Income
            // now counts on both sides, so the old one-way economy-pressure divisor is gone.
            _group.UpdateReinforcementCredits(OwnReinforcement);
            _group.ReachExcluded.Clear();
            if (_group.GroupScoped)
            {
                _group.ReachExcluded.UnionWith(_group.OwnShipIds);
            }
            else
            {
                foreach (AiWorldSnapshot.Entry entry in _worldSnapshot.GetOwnedUnits(self))
                {
                    _group.ReachExcluded.Add(entry.Id);
                }
            }

            _group.CollectReach(_group.OwnForce, origin, ships == null);
            float visibleAdvantage = EnemyFleetRating.Rate(_group.ReachOwnForce, _group.ReachHostileForce, _group.OwnForce, _group.OwnForceValue,
                _group.OwnCredits, _group.HostileIncomeCredits, _group.RatedOwnForce, _group.RatedHostileForce);
            float unseenInvestment = EstimateUnseenFleetInvestment(focusEnemy, now, fleetInvestment);
            float fleetRaw = visibleAdvantage;
            // An unseen hostile fleet only ever lowers the rating (battle 20261207_152659: it raised 1.05 to 2.10).
            if (unseenInvestment > 0f)
            {
                fleetRaw = Mathf.Min(visibleAdvantage, Mathf.Max(EnemyFleetRating.Rate(_group.ReachOwnForce,
                        _group.ReachHostileForce, _group.OwnForce, _group.OwnForceValue, _group.OwnCredits,
                        _group.HostileIncomeCredits + unseenInvestment, _group.RatedOwnForce, _group.RatedHostileForce),
                    visibleAdvantage * MAX_UNSEEN_INVESTMENT_SHARE));
            }

            bool hasFleetThreat = !_group.ReachHostileForce.IsEmpty || unseenInvestment > 0f;
            // W67: both ratings carry the loss exchange seen against this enemy so far.
            float tradeCorrection = GetTradeCorrection(focusEnemy, now);
            localRaw = ClampAdvantage(localRaw * tradeCorrection);
            fleetRaw = ClampAdvantage(fleetRaw * tradeCorrection);
            _localFight.NoteRating(localRaw, localOrigin, now);

            // W63: an assault or a hunt is rated where it fights: what each side can bring to the target in the reach
            // window, not what stands around the group now.
            // The base's own guns, platforms and repairers count: the assault is rated against what defends it.
            float assaultRaw = enemyBaseTarget == null ? fleetRaw : ClampAdvantage(tradeCorrection *
                _group.RateAssaultAt(_group.OwnForce, _group.OwnForceValue,
                    enemyBaseTarget.GetFacade<IEntityTransformFacade>().Transform.position));
            bool hasDecisiveSurplus = _faction.HasAssaultSurplus && assaultRaw >= 2f &&
                assaultInvestment >= 2f * unseenInvestment;
            // An assault under way is not dropped for a hostile force the fleet still outmatches 2 : 1 (W33).
            bool keepsAssault = AssaultUnderWay && assaultRaw >= ASSAULT_KEEP_ADVANTAGE;
            // S4: the end game skips the center and zone-majority terms; S6: so does joining an allied assault, which
            // also needs no capital strike group and no reinforcement wave (the allied ships are the strike).
            bool endGame = preferStrategicObjectives && EndGameSituation;
            bool allyAssault = allyAssaultStation != null;
            bool skipsCenter = endGame || allyAssault;
            // S3: the gate counts capitals over the whole fleet; the strike itself still needs them in this group.
            // End game: finished capitals held in the queue count too. That assault sends the whole fleet, and at the
            // field cap the capitals land only as ships die (2026-11-27 online match: 10 minutes at the center with
            // 10+ waiting, capitals=0). A capital strike outside the end game needs them landed, so it does not count them.
            int gateCapitals = preferStrategicObjectives
                ? Math.Max(_assaultCapitals.Count, FleetAssaultCapitals) + (endGame ? _faction.HeldAssaultCapitals : 0)
                : _assaultCapitals.Count;
            bool assaultPlanned = assaultRaw >= 1f && (allyAssault || _faction.HasAssaultReinforcementPlan &&
                (hasZoneMajority || hasDecisiveSurplus || endGame));
            // User battle 2026-12-06 16:14: Rebels with zone majority and assaultRaw 2–3 never pushed (center held by the
            // enemy, 0 capitals). A fleet rated PUSH_ADVANTAGE at the base, its defenses included, pushes regardless.
            bool pushes = assaultRaw >= PUSH_ADVANTAGE;
            bool canAssault = preferStrategicObjectives &&
                (center == null || securedCenter || skipsCenter || pushes) &&
                !_stationPressure.HasPressure && ownBase != null && _productionAccess.HasHostBase &&
                HasAssaultCapitals(gateCapitals, allyAssault, _faction.IsAssaultCapitalCapped, hasDecisiveSurplus,
                    endGame, assaultRaw) &&
                (assaultPlanned || keepsAssault);
            AssaultGate = FormattableString.Invariant(
                $"capitals={_assaultCapitals.Count};fleetCapitals={FleetAssaultCapitals};heldCapitals={_faction.HeldAssaultCapitals};capitalCapped={_faction.IsAssaultCapitalCapped};reinforcementPlan={_faction.HasAssaultReinforcementPlan};zoneMajority={hasZoneMajority};decisiveSurplus={hasDecisiveSurplus};keep={keepsAssault};assaultRaw={assaultRaw:F2};objective={_gameModel.VictoryCondition};securedCenter={securedCenter};stationPressure={_stationPressure.HasPressure};hostBase={_productionAccess.HasHostBase};reserveShips={ownShips.Count};press={PressSituation};endGame={endGame};allyAssault={allyAssault};canAssault={canAssault};reserveReady={_faction.ReserveReadyCapacity};{_teamRequests.SiegeTelemetry}");
            EnemyAiDifficultyProfile profile = EnemyAiDifficultyProfile.Get(_owner.Difficulty);
            float retreatLine = profile.RetreatAdvantage;
            _advantageSmoother.Sample(localRaw, fleetRaw, now, !_group.LocalThreatForce.IsEmpty, hasFleetThreat, retreatLine);
            // A held center keeps the fleet home unless it may assault, or it clearly outmatches the enemy (the decision
            // model's press rule): 2026-11-27, 28 ships at 5-85x sat at the center for 10 minutes with no capitals.
            bool pressesAdvantage = _advantageSmoother.Fleet >=
                profile.RequiredAttackRatio * EnemyStrategicDecisionModel.PRESS_ADVANTAGE_SCALE;
            bool canHunt = enemyFleetTarget != null && (!securedCenter || canAssault || pressesAdvantage) &&
                !_targets.IsNearHostileBase(enemyFleetTarget.GetFacade<IEntityTransformFacade>().Transform.position) &&
                RateAtTarget(enemyFleetTarget, tradeCorrection) >= profile.HuntAdvantage;
            // P3: no visible fleet ship → hunt the remembered fleet at its last known center, rated by its strength
            // times the intel confidence there (an old sighting weighs less).
            Vector3? huntPoint = null;
            if (enemyFleetTarget == null && _group.GroupScoped &&
                _targets.TryGetRememberedFleet(now, out HostileArmada rememberedFleet, out float fleetConfidence))
            {
                _rememberedFleetForce.Clear();
                _rememberedFleetForce.AddShare(rememberedFleet.Strength, fleetConfidence);
                string outcome = !(!securedCenter || canAssault || pressesAdvantage) ? "rejected:holdsCenter"
                    : _targets.IsNearHostileBase(rememberedFleet.Center) ? "rejected:nearHostileBase"
                    : ClampAdvantage(tradeCorrection * CombatMatchup.Advantage(_group.OwnForce, _rememberedFleetForce)) <
                      profile.HuntAdvantage ? "rejected:outmatched" : "go";
                _targets.RecordHuntMemory(outcome, now);
                if (outcome == "go")
                {
                    canHunt = true;
                    huntPoint = rememberedFleet.Center;
                }
            }
            if (_targets.LocalThreat != null && _advantageSmoother.Local <= retreatLine)
            {
                _targets.LocalThreat = _targets.FindLastStandTarget(origin, now) ?? _targets.LocalThreat;
            }

            GameEntity assaultTarget = enemyBaseTarget == null ? null : _targets.FindAssaultTarget(enemyBaseTarget, origin, now);
            float strengthRatio = RateStrengthMark(ownShips, focusEnemy, now);
            // G3: only the main force is sent; an own station under pressure keeps the normal defense rules.
            bool mustSpend = preferStrategicObjectives && _faction.MustSpend && !_stationPressure.HasPressure;
            AssaultGate += FormattableString.Invariant($";mark={strengthRatio:F2};mustSpend={mustSpend}");
            EnemyStrategicSnapshot snapshot = new EnemyStrategicSnapshot(
                victoryCondition: _gameModel.VictoryCondition,
                difficulty: _owner.Difficulty,
                ownShipCount: ownShips.Count,
                enemyShipCount: focusTeamShipCount,
                hasCaptureTarget: captureObjective != null,
                hasEnemyBaseTarget: enemyBaseTarget != null,
                hasOwnBase: ownBase != null,
                ownedCapturableZoneCount: ownedCapturableZoneCount,
                fleetAdvantage: _advantageSmoother.Fleet,
                localRaw: localRaw, fleetRaw: fleetRaw,
                baseThreatRatio: baseThreatRatio,
                hasThreatenedSite: captureObjective != null && captureObjective.IsThreatened,
                localAdvantage: _advantageSmoother.Local,
                hasLocalThreat: _targets.LocalThreat != null,
                hasRaidTarget: _targets.RaidTarget != null,
                isRegrouped: IsRegrouped(ownShips),
                hasStationPressure: _stationPressure.HasPressure,
                hasSafeRetreat: retreatAnchor.HasValue,
                hasEconomyRaidTarget: _targets.RaidTarget != null && _targets.RaidTarget.TryGetFacade(out IMiningFacilityFacade _),
                recoveryMode: _recovery.IsActive,
                isStationCritical: _stationPressure.IsStationCritical,
                hasGuardSite: guardPosition.HasValue,
                isCenterGuardGoal: preferStrategicObjectives && center != null && !canAssault && !skipsCenter,
                canAssaultBase: canAssault,
                // P3 step 3: a capturable zone no longer shuts the hunt off; the rule scores decide (CaptureZone 0.6
                // beats the plain hunt 0.5, a clearly outmatched enemy fleet is pressed at 0.75).
                canHuntFleet: canHunt,
                hasSecuredCenter: preferStrategicObjectives && securedCenter,
                canDisengage: withdrawPoint.HasValue,
                raidWhenBehind: preferStrategicObjectives && _capture.BehindOnZones && captureObjective == null,
                // Sabotage (user 2026-12-06): nothing to capture, and the raid target stands in a hostile-held zone.
                hasSabotageTarget: captureObjective == null && _targets.RaidTarget != null &&
                    IsInHostileZone(_targets.RaidTarget.GetFacade<IEntityTransformFacade>().Transform.position),
                isLateGame: LateGameSituation,
                hasReachedRetreatPoint: reachedRetreatPoint,
                tradeCorrection: tradeCorrection,
                isEndGame: endGame,
                joinsAllyAssault: allyAssault,
                strengthRatio: strengthRatio,
                mustSpend: mustSpend,
                fightStartLocal: _localFight.FightStartRaw,
                isLatePhase: EnemyStrategicDecisionModel.IsLatePhase(_faction.CurrentLevel, BattleClock.CurrentElapsed));
            _group.ResetLent();
            foreach (IShipEntity ship in ownShips)
            {
                if (!_entityLocator.TryGetEntity(ship.EntityId, out GameEntity entity))
                {
                    continue;
                }

                _group.Receivers.Add(ship, entity);
                ForceComposition force = _group.NextForce();
                force.Clear();
                _forceBuilder.AddUnit(force, entity);
                AddEscortingAirWing(force, entity);
                _group.ShipForces.Add(ship, force);
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (ADD_TARGET_FORCE_MARKER.Auto())
            {
#endif
            _group.AddTargetForce(enemyFleetTarget, now);
            _group.AddTargetForce(enemyBaseTarget, now);
            _group.AddTargetForce(assaultTarget, now);
            _group.AddTargetForce(_targets.RaidTarget, now);
            _group.AddTargetForce(_targets.LocalThreat, now);
            _group.AddTargetForce(defenseTarget, now);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            }
#endif
            GameEntity blockingFacility = null;
            if (captureObjective?.BlockingFacilityId is long facilityId &&
                _entityLocator.TryGetEntity(facilityId, out GameEntity facility) && !facility.Status.IsDestroyed)
            {
                blockingFacility = facility;
            }
            // X2: a zone force with a capture objective has no guard site, but ships with no task still need a point to
            // hold: the zone's staging point, else home. The decision still sees no guard site.
            if (!guardPosition.HasValue && AssignedZoneId != null)
            {
                int assignedArea = _capture.FindZoneArea(AssignedZoneId);
                guardPosition = assignedArea >= 0 ? _capture.GetStagingPoint(assignedArea, home) : home;
            }
            return new EnemyStrategicContext(
                snapshot: snapshot,
                ships: ownShips,
                captureTarget: captureObjective != null ? _routeSafety.RouteAroundHostileCenter(origin, captureObjective.Position) : origin,
                guardPosition: guardPosition,
                assaultCapitals: _assaultCapitals,
                enemyFleetTarget: enemyFleetTarget,
                enemyBaseTarget: enemyBaseTarget,
                ownBase: ownBase,
                receivers: _group.Receivers,
                shipForces: _group.ShipForces,
                targetForces: _group.TargetForces,
                localThreatTarget: _targets.LocalThreat,
                raidTarget: _targets.RaidTarget,
                captureObjective: captureObjective,
                captureBlockingFacility: blockingFacility,
                defenseTarget: defenseTarget,
                stationPressureReason: !_stationPressure.HasPressure ? "No recent station pressure." :
                    defenseTarget == null ? "Station losing durability; attacker not visible" :
                    "Visible hostile can reach the station footprint.",
                retreatAnchor: retreatAnchor,
                recoveryReason: recoveryReason + " " + _group.CaptureReason,
                stationPressure: _stationPressure,
                // Defense points stay out of ion storms: shields do not recover there.
                isDefensePointClear: (point, radius) => _navigation.IsPositionClear(point, radius, includeReservations: false) &&
                    !_routeSafety.IsInIonStorm(point),
                visibleAdvantage: visibleAdvantage,
                unseenInvestment: unseenInvestment,
                economyPressure: _hostileEconomyPressure,
                heldShips: _faction.HeldShips,
                teamHeldZones: teamHeldZones)
            {
                RouteVia = _routeSafety.RouteVia,
                IsZoneForce = AssignedZoneId != null,
                LocalFocusQueue = _targets.LocalFocusQueue.Count == 0
                    ? Array.Empty<GameEntity>() : new List<GameEntity>(_targets.LocalFocusQueue),
                ZoneStrikecraftTarget = AssignedZoneId != null && captureObjective != null
                    ? FindZoneStrikecraft(captureObjective.Position) : null,
                AssaultTarget = assaultTarget,
                HuntPoint = huntPoint,
                AssaultGate = AssaultGate,
                LocalOrigin = LocalOriginSource,
                DefendedAsset = _defendedAsset
            };
        }

        /// <summary>
        /// Zone macro for ships: the confidently known hostile squadron within <see cref="ZONE_STRIKECRAFT_RADIUS"/> of
        /// <paramref name="objective"/>, one whose target is a living team strikecraft first, else the nearest.
        /// </summary>
        private GameEntity FindZoneStrikecraft(Vector3 objective)
        {
            GameEntity best = null;
            bool bestAttacksWings = false;
            float bestDistance = float.PositiveInfinity;
            foreach (HostileSighting sighting in _teamPicture.ConfidentSightings)
            {
                if (!sighting.UnitTypeId.IsSquadron || !_playerRoster.IsHostile(_owner.Id, sighting.Owner))
                {
                    continue;
                }

                float distance = EnemyZoneGeometry.PlanarDistance(ToVector(sighting.Position), objective);
                if (distance > ZONE_STRIKECRAFT_RADIUS ||
                    !_entityLocator.TryGetEntity(sighting.EntityId, out GameEntity squadron) ||
                    squadron.Status.IsDestroyed)
                {
                    continue;
                }

                bool attacksWings = squadron.TryGetFacade(out IUnitCombatObserverFacade combat) &&
                    combat.Target != null && !combat.Target.Status.IsDestroyed &&
                    combat.Target.Status.ShipClass.IsStrikecraft() && _playerRoster.IsAllied(_owner.Id, combat.Target.Owner);
                if (best != null && (bestAttacksWings && !attacksWings ||
                                     bestAttacksWings == attacksWings && distance >= bestDistance))
                {
                    continue;
                }

                best = squadron;
                bestAttacksWings = attacksWings;
                bestDistance = distance;
            }
            return best;
        }

        /// <summary>
        /// A carrier's strike value includes the launched squadrons still guarding it, at their current strength:
        /// guarding bombers attack whatever the carrier is ordered to attack.
        /// </summary>
        private void AddEscortingAirWing(ForceComposition force, GameEntity carrier)
        {
            if (!carrier.TryGetFacade(out IHangarAirWingFacade airWing))
            {
                return;
            }

            for (int i = 0; i < airWing.LaunchedCount; i++)
            {
                if (!_entityLocator.TryGetEntity(airWing.GetLaunched(i).EntityId, out GameEntity squadron) ||
                    squadron.Status.IsDestroyed || !squadron.Status.HasUnits ||
                    squadron.GetFacade<IUnitOrderObserverFacade>().CurrentOrder != UnitOrderType.Guard)
                {
                    continue;
                }

                _forceBuilder.AddUnit(force, squadron);
            }
        }

        /// <summary>The own satellite or platform in the assigned zone nearest the group; null when none stands.</summary>
        private Vector3? FindOwnSatelliteInAssignedZone(Vector3 origin)
        {
            int area = _capture.FindZoneArea(AssignedZoneId);
            ReinforcementZone zone = area >= 0 ? _zoneObjectives.GetZone(area) : null;
            if (zone == null)
            {
                return null;
            }

            Vector3? best = null;
            float bestDistance = float.PositiveInfinity;
            IReadOnlyList<AiWorldSnapshot.Entry> structures = _worldSnapshot.RaidStructures;
            for (int i = 0; i < structures.Count; i++)
            {
                AiWorldSnapshot.Entry entry = structures[i];
                if (entry.Owner != _owner.Id || entry.IsMiningFacility ||
                    !EnemyZoneGeometry.IsInZone(zone, entry.Position))
                {
                    continue;
                }

                float distance = EnemyZoneGeometry.PlanarDistance(entry.Position, origin);
                if (distance >= bestDistance)
                {
                    continue;
                }

                best = entry.Position;
                bestDistance = distance;
            }
            return best;
        }

        public void RecordStabilityEvent(string kind, string details) =>
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, kind, details);

        public void ReportCaptureExecution(EnemyCaptureObjective objective, float now) =>
            _capture.ReportCaptureExecution(objective, now);

        private float EstimateUnseenFleetInvestment(PlayerId enemy, float now, float ownFleetInvestment)
        {
            if (enemy.IsNone || BattleClock.CurrentElapsed <= 0f)
            {
                return 0f;
            }

            bool hasSeenHostileShip = false;
            float lastSeen = now - BattleClock.CurrentElapsed;
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (sighting.UnitTypeId.IsShip && _playerRoster.IsAllied(enemy, sighting.Owner))
                {
                    hasSeenHostileShip = true;
                    lastSeen = Mathf.Max(lastSeen, sighting.SeenAt);
                }
            }
            if (!hasSeenHostileShip && BattleClock.CurrentElapsed < OPENING_UNSEEN_GRACE_SECONDS)
            {
                return 0f;
            }
            // Mine sightings carry effective income, including the last observed production modifiers.
            float unseen = _group.HostileIncome * Mathf.Clamp(now - lastSeen, 0f, UNSEEN_FLEET_WINDOW) *
                           HOSTILE_INCOME_TO_FLEET_SHARE +
                           (_group.FocusTeamForce.IsEmpty ? UNSCOUTED_FLEET_INVESTMENT : 0f);
            if (ownFleetInvestment > 0f)
            {
                unseen = Mathf.Min(unseen, ownFleetInvestment * MAX_UNSEEN_INVESTMENT_SHARE);
            }

            return unseen;
        }

        /// <summary>
        /// Uncontested capturable zones held by this AI's team (allies included). Two teams: a majority means more
        /// than half. Three or more: more than every enemy team and at least an even share.
        /// </summary>
        private int CountTeamHeldZones(PlayerId self, out bool hasZoneMajority)
        {
            _enemyTeamZones.Clear();
            _rosterTeams.Clear();
            foreach (PlayerSlot player in _playerRoster.Players)
            {
                _rosterTeams.Add(player.Team);
            }

            int capturableZones = 0;
            int teamHeld = 0;
            foreach (ReinforcementZone zone in _zones.Zones)
            {
                if (!zone.IsCapturable)
                {
                    continue;
                }

                capturableZones++;
                if (zone.IsContested || zone.Owner.IsNone)
                {
                    continue;
                }

                if (_playerRoster.IsAllied(self, zone.Owner))
                {
                    teamHeld++;
                    continue;
                }
                TeamId team = _playerRoster.Get(zone.Owner).Team;
                _enemyTeamZones.TryGetValue(team, out int held);
                _enemyTeamZones[team] = held + 1;
            }
            if (_rosterTeams.Count <= 2)
            {
                hasZoneMajority = 2 * teamHeld > capturableZones;
                return teamHeld;
            }
            int strongestEnemy = 0;
            foreach (int held in _enemyTeamZones.Values)
            {
                strongestEnemy = Mathf.Max(strongestEnemy, held);
            }

            hasZoneMajority = teamHeld > strongestEnemy && teamHeld * _rosterTeams.Count >= capturableZones;
            return teamHeld;
        }

        /// <summary>Some enemy team holds more uncontested zones than this team; reads the last zone count.</summary>
        private bool IsBehindOnZones(int teamHeld)
        {
            foreach (int held in _enemyTeamZones.Values)
            {
                if (held > teamHeld)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// G9: summed live offense mark of <paramref name="ships"/> over the summed live defense mark of the known ships of
        /// <paramref name="focusEnemy"/>'s team; <see cref="CombatMatchup.MAX_ADVANTAGE"/> when none are known.
        /// </summary>
        private float RateStrengthMark(IReadOnlyList<IShipEntity> ships, PlayerId focusEnemy, float now)
        {
            float own = 0f;
            for (int i = 0; i < ships.Count; i++)
            {
                if (!_entityLocator.TryGetEntity(ships[i].EntityId, out GameEntity ship) ||
                    !ship.TryGetFacade(out IUnitTypeFacade type))
                {
                    continue;
                }

                IHealthModelObserver health = ship.Health();
                UnitStrengthMark mark = _forceBuilder.GetStrengthMark(type.UnitTypeId);
                own += mark.Offense * mark.LiveShare(health.Hull, health.Shields,
                    UnitCombatScaling.GetOffenseScale(health));
            }
            float hostile = 0f;
            if (focusEnemy != PlayerId.None)
            {
                foreach (HostileSighting sighting in _intel.Sightings)
                {
                    if (!sighting.UnitTypeId.IsShip || !_playerRoster.IsAllied(focusEnemy, sighting.Owner) ||
                        _intel.GetConfidence(sighting, now) <= 0f)
                    {
                        continue;
                    }

                    UnitStrengthMark mark = _forceBuilder.GetStrengthMark(sighting.UnitTypeId);
                    hostile += mark.Defense * mark.LiveShare(sighting.Hull, sighting.Shields, sighting.OffenseScale);
                }
            }

            return hostile <= 0f ? CombatMatchup.MAX_ADVANTAGE : Mathf.Min(CombatMatchup.MAX_ADVANTAGE, own / hostile);
        }

        /// <summary>
        /// G3 scuttle: the first of <paramref name="ships"/> that <see cref="EnemyScuttleRule"/> allows to destroy, so its
        /// population lands a working ship; false when none.
        /// </summary>
        public bool TryFindScuttleShip(IReadOnlyList<IShipEntity> ships, out GameEntity scuttled)
        {
            scuttled = null;
            bool populationNeeded = _stationPressure.HasPressure || _faction.ReserveReadyCapacity > 0;
            if (!populationNeeded)
            {
                return false;
            }

            float now = BattleClock.CurrentElapsed;
            for (int i = 0; i < ships.Count; i++)
            {
                if (!_entityLocator.TryGetEntity(ships[i].EntityId, out GameEntity ship) ||
                    ship.Status.IsDestroyed || !ship.TryGetFacade(out IUnitTypeFacade type) ||
                    !type.UnitTypeId.IsShip ||
                    !_faction.ShipFactionData.TryGetValue(type.UnitTypeId.ShipType, out FactionData data))
                {
                    continue;
                }

                IHardPointTarget[] engines = ship.Health().GetShipUnits(HardPointType.Engines);
                bool enginesDestroyed = engines.Length > 0;
                for (int e = 0; e < engines.Length && enginesDestroyed; e++)
                {
                    enginesDestroyed = engines[e].IsDestroyed;
                }

                if (!enginesDestroyed)
                {
                    continue;
                }

                Vector3 position = ship.GetFacade<IEntityTransformFacade>().Transform.position;
                if (!EnemyScuttleRule.ShouldScuttle(true, data.IsUnique, true, IsAloneAmongAllies(ship, position),
                        IsNearFightOrAsset(position, now)))
                {
                    continue;
                }

                scuttled = ship;
                return true;
            }
            return false;
        }

        private bool IsAloneAmongAllies(GameEntity ship, Vector3 position)
        {
            IReadOnlyList<AiWorldSnapshot.Entry> units = _worldSnapshot.LivingUnits;
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i].Id != ship.Id && units[i].UnitTypeId.IsShip &&
                    _playerRoster.IsAllied(_owner.Id, units[i].Owner) &&
                    EnemyZoneGeometry.PlanarDistance(units[i].Position, position) <= FleetCohesion.RADIUS)
                {
                    return false;
                }
            }

            return true;
        }

        private bool IsNearFightOrAsset(Vector3 position, float now)
        {
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (_intel.GetConfidence(sighting, now) > 0f &&
                    EnemyZoneGeometry.PlanarDistance(ToVector(sighting.Position), position) <= LOCAL_ENGAGEMENT_RADIUS)
                {
                    return true;
                }
            }

            IReadOnlyList<AiWorldSnapshot.Entry> structures = _worldSnapshot.Structures;
            for (int i = 0; i < structures.Count; i++)
            {
                if (_playerRoster.IsAllied(_owner.Id, structures[i].Owner) &&
                    EnemyZoneGeometry.PlanarDistance(structures[i].Position, position) <= LOCAL_ENGAGEMENT_RADIUS)
                {
                    return true;
                }
            }

            IReadOnlyList<AiWorldSnapshot.Entry> bases = _worldSnapshot.Bases;
            for (int i = 0; i < bases.Count; i++)
            {
                if (_playerRoster.IsAllied(_owner.Id, bases[i].Owner) &&
                    EnemyZoneGeometry.PlanarDistance(bases[i].Position, position) <= LOCAL_ENGAGEMENT_RADIUS)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// G5: joins the team assault on the context's hostile station. The lead stages on its own bearing, a flank on the
        /// opposite side (of the lead AI or of a sieging human); both hold there until the joint final leg starts.
        /// </summary>
        public void UpdateTeamAssault(EnemyStrategicContext context, float now) =>
            _teamRequests.UpdateTeamAssault(context, now);

        public void LeaveTeamAssault() => _teamRequests.LeaveTeamAssault();

        private void UpdateRecovery(Vector3 origin, GameEntity ownBase, float now)
        {
            bool hasOwnStation = ownBase != null && ownBase.Owner == _owner.Id;
            bool inLocalFight = !_group.LocalThreatForce.IsEmpty;
            float fleetAdvantage = CombatMatchup.Advantage(_group.OwnTeamForce, _group.FocusTeamForce) /
                _group.GetHostileEconomyPressure(_targets.FindFocusEnemy(origin));
            float localAdvantage = CombatMatchup.Advantage(_group.LocalOwnForce, _group.LocalThreatForce);
            if (_group.OwnShips.Count == 0 && ownBase != null)
            {
                origin = ownBase.GetFacade<IEntityTransformFacade>().Transform.position;
            }

            bool weakInLocalFight = inLocalFight &&
                localAdvantage < EnemyAiDifficultyProfile.Get(_owner.Difficulty).RetreatAdvantage;
            _recovery.Update(origin, fleetAdvantage, weakInLocalFight, hasOwnStation, now,
                (position, radius) => _group.OwnShips.Count == 0 || _routeSafety.IsObjectiveSafe(origin, position, radius, true),
                !_group.FocusTeamForce.IsEmpty);
        }

        private Vector3? FindNearbyHeldZone(Vector3 origin)
        {
            Vector3? closest = null;
            float distance = LOCAL_ENGAGEMENT_RADIUS;
            foreach (ReinforcementZone zone in _zones.Zones)
            {
                if (zone.IsContested || !_playerRoster.IsAllied(_owner.Id, zone.Owner))
                {
                    continue;
                }

                Vector3 position = ToVector(ToPoint(zone.Center));
                float candidate = EnemyZoneGeometry.PlanarDistance(origin, position);
                if (candidate > distance)
                {
                    continue;
                }

                closest = position;
                distance = candidate;
            }
            return closest;
        }


        private List<IShipEntity> GetShips(PlayerId owner)
        {
            _group.OwnShips.Clear();
            foreach (IShipEntity ship in _shipService.Ships)
            {
                // Ships join the service before their entity is registered.
                if (ship.Owner == owner &&
                    _entityLocator.TryGetEntity(ship.EntityId, out GameEntity entity) &&
                    !entity.Status.IsDestroyed)
                {
                    _group.OwnShips.Add(ship);
                }
            }
            return _group.OwnShips;
        }

        // W55: hull gaps, so a hull wider than the cohesion radius (Viscount) can count as regrouped.
        private bool IsRegrouped(IReadOnlyList<IShipEntity> ships)
        {
            _formationPositions.Clear();
            _formationRadii.Clear();
            for (int i = 0; i < ships.Count; i++)
            {
                _formationPositions.Add(ToPoint(ships[i].WorldPosition));
                _formationRadii.Add(ships[i].NavigationRadius);
            }
            return FleetCohesion.IsTogether(_formationPositions, _formationRadii, FleetCohesion.RADIUS);
        }

        // A strike ship pulling back in a hit-and-run cycle is not a retreat of the group.
        private bool IsRetreating(IReadOnlyList<IShipEntity> ships)
        {
            for (int i = 0; i < ships.Count; i++)
            {
                if (ships[i].CurrentOrder == UnitOrderType.Retreat && !IsStrikeCycleShip(ships[i]))
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsStrikeCycleShip(IShipEntity ship)
        {
            if (StrikeCycleShips == null)
            {
                return false;
            }

            for (int i = 0; i < StrikeCycleShips.Count; i++)
            {
                if (StrikeCycleShips[i] == ship)
                {
                    return true;
                }
            }

            return false;
        }

        public GameEntity FindStrikeTarget(GameEntity previous) => _strike.FindStrikeTarget(previous);

        public UnitCombatProfile GetProfile(GameEntity unit) => _strike.GetProfile(unit);

        public bool TryFindStrikeFallbackPoint(Vector3 origin, GameEntity target, float shipRadius, out Vector3 point,
            out EnemyStrikeFallbackKind kind) =>
            _strike.TryFindStrikeFallbackPoint(origin, target, shipRadius, out point, out kind);

        public bool CanTargetReach(GameEntity target, Vector3 point) => _strike.CanTargetReach(target, point);

        public float GetHostileRepairPerSecond(GameEntity target) => _strike.GetHostileRepairPerSecond(target);

        public bool IsUnderUnbeatableDefenses(GameEntity target, ForceComposition group) =>
            _strike.IsUnderUnbeatableDefenses(target, group);

        public bool IsRepairCovered(Vector3 point) => _strike.IsRepairCovered(point);

        public bool HasFieldRepairs(PlayerId player) => _strike.HasFieldRepairs(player);

        private static float ClampAdvantage(float advantage) =>
            Mathf.Clamp(advantage, CombatMatchup.MIN_ADVANTAGE, CombatMatchup.MAX_ADVANTAGE);

        internal static FormationPoint CalculateFleetCenter(IReadOnlyList<IShipEntity> ships)
        {
            if (ships.Count == 0)
            {
                return new FormationPoint(0f, 0f);
            }

            float x = 0f;
            float z = 0f;
            for (int i = 0; i < ships.Count; i++)
            {
                FormationPoint position = ToPoint(ships[i].WorldPosition);
                x += position.X;
                z += position.Z;
            }
            return new FormationPoint(x / ships.Count, z / ships.Count);
        }

        /// <summary>
        /// Visible or damage-revealed hostiles whose attack reach covers the station footprint. The defence target is
        /// a ship attacking the station, else the nearest threatening ship; a wing only while no ship threatens. The
        /// previous target is kept while it remains a threat of the same rank, so defenders do not switch every pass.
        /// Hostiles that threaten the team's other stations or the armed platforms around any team station count as
        /// well (W53); one of them is the defence target only while nothing threatens this station.
        /// </summary>
        private GameEntity BuildBaseThreat(GameEntity ownBase)
        {
            _stationThreats.Clear();
            GameEntity target = null;
            GameEntity kept = null;
            int targetRank = int.MaxValue;
            int keptRank = int.MaxValue;
            float closest = float.MaxValue;
            float now = BattleClock.CurrentElapsed;
            if (ownBase != null)
            {
                bool recentlyDamaged = _stationPressure.WasDamagedRecently(ownBase.Id, now, DAMAGE_REVEAL_SECONDS);
                if (recentlyDamaged)
                {
                    RevealStationAttackers(ownBase, now);
                }

                Vector3 center = ownBase.GetFacade<IEntityTransformFacade>().Transform.position;
                float footprint = ownBase.GetFacade<INavigationFootprintFacade>().NavigationRadius;
                foreach (HostileSighting sighting in _intel.Sightings)
                {
                    if (!_playerRoster.IsHostile(_owner.Id, sighting.Owner) ||
                        _intel.GetConfidence(sighting, now) <= 0f ||
                        !_entityLocator.TryGetEntity(sighting.EntityId, out GameEntity hostile) ||
                        hostile.Status.IsDestroyed || !hostile.Status.HasUnits || hostile.IsCloaked() ||
                        !hostile.TryGetFacade(out IUnitCombatObserverFacade combat))
                    {
                        continue;
                    }

                    bool attackingBase = combat.IsAttacking(ownBase);
                    if (!_vision.IsVisible(_owner.Id, hostile) && !(recentlyDamaged && attackingBase))
                    {
                        continue;
                    }

                    Vector3 position = hostile.GetFacade<IEntityTransformFacade>().Transform.position;
                    float hostileRadius = hostile.TryGetFacade(out INavigationFootprintFacade body) ? body.NavigationRadius : 0f;
                    float distance = EnemyZoneGeometry.PlanarDistance(position, center);
                    if (!CanThreatenStation(distance, footprint, hostileRadius, combat.WeaponRange))
                    {
                        continue;
                    }
                    // Hull-edge reach requires a commanded or weapon-tracked station attack. Other contacts must be
                    // close enough to engage from their center or at their navigation contact distance.
                    if (!attackingBase && distance > Mathf.Max(combat.WeaponRange, footprint + hostileRadius))
                    {
                        continue;
                    }

                    _stationThreats.Add(hostile.Id);
                    int rank = sighting.UnitTypeId.IsShip ? attackingBase ? 0 : 1 : 2;
                    if (hostile.Id == _defenseTargetId)
                    {
                        kept = hostile;
                        keptRank = rank;
                    }
                    if (rank < targetRank || rank == targetRank && distance < closest)
                    {
                        closest = distance;
                        target = hostile;
                        targetRank = rank;
                    }
                }
            }
            // Ships rank 0 and 1 count as one class for keeping: a defender stays on the ship it fights.
            if (kept != null && (keptRank < 2 || targetRank == 2))
            {
                target = kept;
            }

            GameEntity stationTarget = target;
            GameEntity assetTarget = AddTeamAssetThreats(ownBase, now, out GameEntity threatenedAsset);
            target ??= assetTarget;
            // Battle 20261206_193905: with only an ally's station under attack, the defense held four points around the
            // untouched own station 3,200 away and flipped with the ally answer. It now defends the threatened asset.
            _defendedAsset = stationTarget == null && assetTarget != null && !_stationPressure.HasPressure
                ? threatenedAsset : null;
            _defenseTargetId = target == null ? 0 : target.Id;
            if (ownBase == null)
            {
                _stationPressure.Reset();
            }
            else
            {
                IHealthModelObserver health = ownBase.Health();
                float maximum = ownBase.GetFacade<IStationDurabilityFacade>().MaximumDurability;
                _stationPressure.Update(ownBase.Id, health.Hull + health.Shields, maximum, now,
                    stationTarget == null ? 0 : stationTarget.Id);
                if (stationTarget != null)
                {
                    Vector3 knownPosition = stationTarget.GetFacade<IEntityTransformFacade>().Transform.position;
                    _stationPressure.ObserveThreatPosition(knownPosition.x, knownPosition.y, knownPosition.z);
                }
            }
            return target;
        }

        /// <summary>
        /// W53: adds to the base threat the visible hostiles that reach a team station other than
        /// <paramref name="ownBase"/> or an armed platform within <see cref="LOCAL_ENGAGEMENT_RADIUS"/> of any team
        /// station (same reach rule as the station). Returns the one to defend against: the previous pick while it still
        /// threatens with a ship, else a ship attacking an asset, then the nearest ship, then the nearest wing.
        /// </summary>
        /// <param name="threatenedAsset">The asset nearest the returned hostile; null with no target.</param>
        private GameEntity AddTeamAssetThreats(GameEntity ownBase, float now, out GameEntity threatenedAsset)
        {
            threatenedAsset = null;
            _teamAssets.Clear();
            IReadOnlyList<AiWorldSnapshot.Entry> bases = _worldSnapshot.Bases;
            for (int i = 0; i < bases.Count; i++)
            {
                AiWorldSnapshot.Entry station = bases[i];
                if (!_playerRoster.IsAllied(_owner.Id, station.Owner) || station.Entity.Status.IsDestroyed ||
                    ReferenceEquals(station.Entity, ownBase))
                {
                    continue;
                }

                _teamAssets.Add(station);
            }
            IReadOnlyList<AiWorldSnapshot.Entry> structures = _worldSnapshot.RaidStructures;
            for (int i = 0; i < structures.Count; i++)
            {
                AiWorldSnapshot.Entry platform = structures[i];
                if (_playerRoster.IsAllied(_owner.Id, platform.Owner) && !platform.Entity.Status.IsDestroyed &&
                    platform.Entity.TryGetFacade(out IStructureKindFacade structure) &&
                    structure.Kind == StructureKind.DefendPlatform && IsNearTeamStation(platform.Position))
                {
                    _teamAssets.Add(platform);
                }
            }
            if (_teamAssets.Count == 0)
            {
                return null;
            }

            GameEntity target = null;
            GameEntity kept = null;
            GameEntity targetAsset = null;
            GameEntity keptAsset = null;
            int targetRank = int.MaxValue;
            int keptRank = int.MaxValue;
            float closest = float.MaxValue;
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (!_playerRoster.IsHostile(_owner.Id, sighting.Owner) || _intel.GetConfidence(sighting, now) <= 0f ||
                    !_entityLocator.TryGetEntity(sighting.EntityId, out GameEntity hostile) ||
                    hostile.Status.IsDestroyed || !hostile.Status.HasUnits || hostile.IsCloaked() ||
                    !_vision.IsVisible(_owner.Id, hostile) ||
                    !hostile.TryGetFacade(out IUnitCombatObserverFacade combat))
                {
                    continue;
                }

                Vector3 position = hostile.GetFacade<IEntityTransformFacade>().Transform.position;
                float hostileRadius = hostile.TryGetFacade(out INavigationFootprintFacade body) ? body.NavigationRadius : 0f;
                bool threatens = false;
                bool attacking = false;
                float nearest = float.MaxValue;
                GameEntity nearestAsset = null;
                foreach (AiWorldSnapshot.Entry asset in _teamAssets)
                {
                    float assetRadius = asset.Entity.TryGetFacade(out INavigationFootprintFacade footprint)
                        ? footprint.NavigationRadius : 0f;
                    float distance = EnemyZoneGeometry.PlanarDistance(position, asset.Position);
                    bool attackingAsset = combat.IsAttacking(asset.Entity);
                    if (!CanThreatenStation(distance, assetRadius, hostileRadius, combat.WeaponRange) ||
                        !attackingAsset && distance > Mathf.Max(combat.WeaponRange, assetRadius + hostileRadius))
                    {
                        continue;
                    }

                    threatens = true;
                    attacking |= attackingAsset;
                    if (distance < nearest)
                    {
                        nearest = distance;
                        nearestAsset = asset.Entity;
                    }
                }
                if (!threatens)
                {
                    continue;
                }

                _stationThreats.Add(hostile.Id);
                int rank = sighting.UnitTypeId.IsShip ? attacking ? 0 : 1 : 2;
                if (hostile.Id == _defenseTargetId)
                {
                    kept = hostile;
                    keptRank = rank;
                    keptAsset = nearestAsset;
                }
                if (rank < targetRank || rank == targetRank && nearest < closest)
                {
                    closest = nearest;
                    target = hostile;
                    targetRank = rank;
                    targetAsset = nearestAsset;
                }
            }
            bool keep = kept != null && (keptRank < 2 || targetRank == 2);
            threatenedAsset = keep ? keptAsset : targetAsset;
            return keep ? kept : target;
        }

        private bool IsNearTeamStation(Vector3 position)
        {
            IReadOnlyList<AiWorldSnapshot.Entry> bases = _worldSnapshot.Bases;
            for (int i = 0; i < bases.Count; i++)
            {
                if (_playerRoster.IsAllied(_owner.Id, bases[i].Owner) &&
                    EnemyZoneGeometry.PlanarDistance(position, bases[i].Position) <= LOCAL_ENGAGEMENT_RADIUS)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Recent station damage proves its source exists: hostile units now attacking the station are reported to
        /// the team intel even when no scout or radar currently sees them.
        /// </summary>
        private void RevealStationAttackers(GameEntity ownBase, float now)
        {
            IReadOnlyList<AiWorldSnapshot.Entry> units = _worldSnapshot.LivingUnits;
            for (int i = 0; i < units.Count; i++)
            {
                AiWorldSnapshot.Entry entry = units[i];
                if (!entry.HasUnitType || !_playerRoster.IsHostile(_owner.Id, entry.Owner) ||
                    entry.Entity.Status.IsDestroyed || entry.Entity.IsCloaked() ||
                    !entry.Entity.TryGetFacade(out IUnitCombatObserverFacade combat) ||
                    !combat.IsAttacking(ownBase))
                {
                    continue;
                }

                _intel.Report(new HostileSighting(entry.Id, entry.UnitTypeId, entry.Owner, ToPoint(entry.Position),
                    entry.Hull, entry.Shields, entry.OffenseScale, now));
            }
        }

        private long _defenseTargetId;
        private const float STATION_DAMAGED_FRACTION = 0.98f;

        private GameEntity FindOwnBase(Vector3 origin)
        {
            PlayerId productionHost = _productionAccess.ProductionHost;
            // A station already under pressure stays tracked until it is quiet or lost; the tracker resets per station.
            GameEntity tracked = null;
            GameEntity mostDamaged = null;
            float lowestFraction = STATION_DAMAGED_FRACTION;
            IReadOnlyList<AiWorldSnapshot.Entry> all = _worldSnapshot.AllLiving;
            for (int i = 0; i < all.Count; i++)
            {
                AiWorldSnapshot.Entry entry = all[i];
                if (!entry.HasUnits || entry.Entity.Status.IsDestroyed || entry.Owner != productionHost ||
                    !IsPrimaryStation(entry.Entity))
                {
                    continue;
                }

                if (_stationPressure.HasPressure && entry.Id == _stationPressure.StationId)
                {
                    tracked = entry.Entity;
                }

                float maximum = entry.Entity.GetFacade<IStationDurabilityFacade>().MaximumDurability;
                float fraction = maximum > 0f
                    ? (entry.Entity.Health().Hull + entry.Entity.Health().Shields) / maximum : 1f;
                if (fraction >= lowestFraction)
                {
                    continue;
                }

                lowestFraction = fraction;
                mostDamaged = entry.Entity;
            }
            if (tracked != null)
            {
                return tracked;
            }

            return mostDamaged ?? _targets.FindClosestEntity(IsPrimaryStation, owner => owner == productionHost, origin);
        }

        private static bool IsPrimaryStation(GameEntity entity) =>
            entity.IsPlayerBase() && !entity.TryGetFacade(out ISecondStationFacade _);

        internal static bool CanThreatenStation(float distance, float stationRadius, float hostileRadius, float weaponRange)
        {
            return weaponRange > 0f && distance <= stationRadius + hostileRadius + weaponRange;
        }
    }
}
