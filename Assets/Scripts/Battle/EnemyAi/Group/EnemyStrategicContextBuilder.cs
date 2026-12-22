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
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Unity.Profiling;
#endif

namespace EmpireAtWar.Battle.EnemyAi
{
    public sealed class EnemyStrategicContextBuilder
    {
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly EnemyRecoveryAnchor _recovery;

        public Vector3? CenterPosition => EnemyZoneGeometry.GetCenterPosition(_zones.Zones);
        /// <summary>Zone the allocator sent this group to; null for the reserve and for a group that picks freely.</summary>
        public string AssignedZoneId { get => _group.AssignedZoneId; set => _group.AssignedZoneId = value; }
        /// <summary>The reserve takes no zone itself: the allocator sends forces from it.</summary>
        public bool IsReserve { get => _group.IsReserve; set => _group.IsReserve = value; }
        /// <summary>J1: this builder's group is the planner's home guard (the station's detachment while the defense holds).</summary>
        public bool IsHomeGuard { get; set; }
        /// <summary>Own-station pressure shared by every group of this player.</summary>
        internal EnemyStationPressureTracker StationPressure => _stationPressure;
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
        /// <summary>Center of the main fleet body, set for zone forces: a strike group may pull back to it.</summary>
        public Vector3? MainBodyPoint { get => _group.MainBodyPoint; set => _group.MainBodyPoint = value; }
        /// <summary>
        /// Seconds the known hostiles in the local fight of the group need to destroy the own units there, from the
        /// last build; infinite with no hostile near.
        /// </summary>
        public float LocalTimeToLossSeconds => _group.LocalThreatForce.IsEmpty
            ? float.PositiveInfinity : CombatMatchup.TimeToDestroy(_group.LocalThreatForce, _group.LocalOwnForce);
        /// <summary><c>canAssault</c> parts of the last build, for the decision row (W43).</summary>
        public string AssaultGate { get; private set; } = "";
        /// <summary>The player this builder decides for; its group builders share it.</summary>
        internal PlayerSlot Owner => _owner;
        /// <summary>The economy's read-only side, for rows that report it (fleet job labels of the group roster).</summary>
        internal IEnemyEconomyObserver Economy => _faction;
        /// <summary>
        /// Assault rating that keeps an assault under way when its opening conditions lapse (W33). Below the entry line
        /// (1.0): battle 20261214_190313's only real assault entered at 1.05 and left at 1.00 nine seconds later.
        /// </summary>
        public const float ASSAULT_KEEP_ADVANTAGE = 0.75f;
        /// <summary>An assault under way stays at least this long; a losing-fight retreat still ends it sooner.</summary>
        public const float MIN_ASSAULT_SECONDS = 45f;
        /// <summary>At the unit cap a fleet this many times the base's defense assaults in the end game without capitals.</summary>
        public const float CAPPED_END_GAME_ADVANTAGE = 2f;
        /// <summary>
        /// Assault rating from which a fleet holding the center and most zones pushes the station without capitals or a
        /// reinforcement plan (D1 proposal). Battle 20261214_190313: assaultRaw 1.0–1.3 for 15 min with center and zone
        /// majority, gate shut by 0 capitals.
        /// </summary>
        public const float CENTER_PUSH_ADVANTAGE = 1.5f;
        /// <summary>
        /// Share of the finished ships waiting off-map that counts in the assault rating: they land as the assault's
        /// losses free field slots (battle 20261214_190313: 38 waited, 118 bought units never landed).
        /// </summary>
        public const float HELD_SHIP_ASSAULT_SHARE = 0.5f;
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

        private readonly IShipService _shipService;
        /// <summary>Known hostile ships this close to the line from the pool to a zone count as its defenders.</summary>
        public const float ROUTE_DEFENDER_REACH = 800f;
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
        private readonly IMapModelObserver _map;
        // W47: per-player zone memory and the hold/plan inputs of the pool zones; shared by every group builder.
        private readonly EnemyZoneCaution _zoneCaution;
        private readonly EnemyZoneHoldAssessor _zoneHold;
        // Player-wide, no per-group state: created by the main builder, shared by its group builders.
        private readonly EnemyDeploymentSafety _deploymentSafety;
        private readonly EnemyScuttlePicker _scuttle;
        // Per-builder collaborators: set once by WireCollaborators, called from each constructor.
        private EnemyZoneObjectiveCollector _zoneObjectives;
        private EnemyNearbyForces _nearby;
        private EnemyPoolZoneBuilder _poolZones;
        // Team answers of the main force (asked in this order by EnemyShipTaskGroup), the human-ally watch and the
        // team assault staging.
        private EnemyAllyDefenseAnswer _allyDefense;
        private EnemyArmadaAnswer _armadaAnswer;
        private EnemyZoneStrikeAnswer _zoneStrike;
        private EnemyHumanPushAnswer _humanPush;
        // Answers per group kind: every group takes an accepted allied marker; the main force also answers the team.
        private EnemyTeamAnswer[] _groupAnswers;
        private EnemyTeamAnswer[] _mainForceAnswers;
        private EnemyHumanAllyWatch _humanAllyWatch;
        private EnemyTeamAssaultStaging _teamAssault;
        private EnemyGroupForces _group;
        private EnemyRouteSafety _routeSafety;
        private EnemyTargetFinder _targets;
        private EnemyCapturePlanner _capture;
        private EnemyBaseThreatBuilder _baseThreat;
        private EnemyHomeFinder _homeFinder;
        private EnemyTeamZones _teamZones;
        private EnemyUnseenFleetEstimator _unseenFleet;
        private EnemyRecoveryAssessor _recoveryAssessor;
        private EnemyFleetSituationAssessor _situation;
        private EnemyGroupCycleInput _cycle;
        private readonly EnemyAdvantageSmoother _advantageSmoother = new EnemyAdvantageSmoother();
        public bool CaptureReservedByOtherGroup => _capture.CaptureReservedByOtherGroup;
        public bool RecoveryActive => _recovery.IsActive;
        public bool StationCritical => _stationPressure.IsStationCritical;
        public string StationCriticalFields => FormattableString.Invariant(
            $"timeToLoss={_stationPressure.EstimatedTimeToLossSeconds:F1};{_stationPressure.CriticalFields}");

        public AllyAiMarkerSource AlliedMarkers { get; }
        public TeamAiCooperation TeamCooperation => _teamPicture.Cooperation;
        private readonly List<FormationPoint> _formationPositions = new List<FormationPoint>();
        private readonly List<float> _formationRadii = new List<float>();

        private readonly PlayerSlot _owner;
        private readonly IEnemyEconomyObserver _faction;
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

        // Created by the player's main builder; group builders share its late-game flags, trade ledgers and
        // reinforcement budget.
        private readonly EnemyFleetSituation _fleet;
        private EnemyLocalFightBuilder _localFight;
        // W49: the gathering point a retreating group is heading for, kept until it is reached.
        private Vector3? _retreatPoint;
        private readonly IPlayerRegistry _playerRegistry;
        private EnemyStrikeSituation _strike;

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
            TeamAiPictureRegistry teamPictures, IEnemyEconomyObserver faction, IPlayerRegistry playerRegistry,
            IMapModelObserver map)
        {
            _playerRegistry = playerRegistry;
            _map = map;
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
            // Player-wide: the group builders of this player share these three.
            _zoneCaution = new EnemyZoneCaution();
            _zoneHold = new EnemyZoneHoldAssessor(zones, playerRoster, worldSnapshot, _teamPicture, forceBuilder, owner.Id,
                _zoneCaution);
            _fleet = new EnemyFleetSituation();
            _deploymentSafety = new EnemyDeploymentSafety(owner, playerRoster, entityLocator, worldSnapshot, zones,
                _teamPicture, stationPressure, recovery);
            _scuttle = new EnemyScuttlePicker(owner, playerRoster, entityLocator, worldSnapshot, _intel, faction,
                stationPressure);
            WireCollaborators();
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
            _map = source._map;
            _owner = source._owner;
            _faction = source._faction;
            _productionAccess = source._productionAccess;
            _stationPressure = source._stationPressure;
            _recovery = source._recovery;
            _worldSnapshot = source._worldSnapshot;
            _teamPicture = source._teamPicture;
            _zoneCaution = source._zoneCaution;
            _zoneHold = source._zoneHold;
            _fleet = source._fleet;
            _deploymentSafety = source._deploymentSafety;
            _scuttle = source._scuttle;
            WireCollaborators();
        }

        /// <summary>
        /// Creates this builder's own collaborators from the shared dependencies; both constructors call it once, after
        /// those are set.
        /// </summary>
        private void WireCollaborators()
        {
            _nearby = new EnemyNearbyForces(_owner, _playerRoster, _forceBuilder, _worldSnapshot, _teamPicture, _vision,
                _intel);
            _zoneObjectives = new EnemyZoneObjectiveCollector(_zones, _playerRoster, _worldSnapshot, _vision, _teamPicture,
                _forceBuilder, _intel, _owner.Id);
            _group = new EnemyGroupForces(_owner, _playerRoster, _forceBuilder, _worldSnapshot, _teamPicture, _intel,
                _nearby, _captureSources, _vision);
            _routeSafety = new EnemyRouteSafety(_owner, _playerRoster, _worldSnapshot, _zones, _teamPicture, _vision,
                _navigation, _hazards, _zoneObjectives, _stationPressure, _recovery, _intel, _entityLocator, _group);
            _targets = new EnemyTargetFinder(_owner, _playerRoster, _worldSnapshot, _teamPicture, _intel, _vision,
                _entityLocator, _group, _routeSafety, _forceBuilder);
            _capture = new EnemyCapturePlanner(_owner, _playerRoster, _worldSnapshot, _zones, _teamPicture, _captureSources,
                AlliedMarkers, _intel, _vision, _entityLocator, _zoneObjectives, _group, _routeSafety, _targets);
            _localFight = new EnemyLocalFightBuilder(_owner, _playerRoster, _forceBuilder, _teamPicture, _entityLocator,
                _group, _nearby, _targets, _fleet.GetTradeLedger);
            _strike = new EnemyStrikeSituation(_owner, _playerRoster, _worldSnapshot, _teamPicture, _intel, _vision,
                _entityLocator, _forceBuilder, _navigation, _stationPressure, _zoneObjectives, _playerRegistry, _group,
                _nearby, _routeSafety);
            _poolZones = new EnemyPoolZoneBuilder(_owner, _playerRoster, _worldSnapshot, _zones, _teamPicture, _forceBuilder,
                _vision, _zoneObjectives, _zoneHold, _group, _targets, _capture, _fleet);
            _allyDefense = new EnemyAllyDefenseAnswer(_owner, _teamPicture, _stationPressure, _group, _targets);
            _armadaAnswer = new EnemyArmadaAnswer(_owner, _teamPicture, _stationPressure, _group);
            _zoneStrike = new EnemyZoneStrikeAnswer(_owner, _playerRoster, _teamPicture, _forceBuilder, _stationPressure,
                _capture, _fleet);
            _humanPush = new EnemyHumanPushAnswer(_owner, _playerRoster, _worldSnapshot, _stationPressure, _group, _nearby);
            _groupAnswers = CreateGroupAnswers();
            _mainForceAnswers = CreateMainForceAnswers(_groupAnswers);
            var humanAllies = new TeamHumanAllies();
            _humanAllyWatch = new EnemyHumanAllyWatch(_owner, _playerRoster, _worldSnapshot, _teamPicture, _forceBuilder,
                _intel, _nearby, _targets, humanAllies);
            _teamAssault = new EnemyTeamAssaultStaging(_owner, _teamPicture, _zones, humanAllies, _map);
            _baseThreat = new EnemyBaseThreatBuilder(_owner, _playerRoster, _intel, _entityLocator, _vision,
                _worldSnapshot, _stationPressure, _forceBuilder);
            _homeFinder = new EnemyHomeFinder(_owner, _productionAccess, _worldSnapshot, _stationPressure,
                _reinforcementZonesSystem, _targets);
            _teamZones = new EnemyTeamZones(_owner, _playerRoster, _zones);
            _unseenFleet = new EnemyUnseenFleetEstimator(_intel, _playerRoster, _group);
            _recoveryAssessor = new EnemyRecoveryAssessor(_owner, _group, _targets, _routeSafety, _recovery);
            _situation = new EnemyFleetSituationAssessor(_owner, _playerRoster, _entityLocator, _forceBuilder, _intel,
                _faction, _teamPicture, _stationPressure, _fleet, _group, _nearby, _targets, _baseThreat, _humanAllyWatch,
                _homeFinder, _recoveryAssessor);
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
            _fleet.GetTradeCorrection(hostile, _playerRoster, now);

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

        internal EnemyPoolZoneBuilder PoolZones => _poolZones;

        internal EnemyBaseThreatBuilder BaseThreat => _baseThreat;

        /// <summary>
        /// The answers of a group kind in the order <see cref="EnemyShipTaskGroup"/> asks them: every group takes an
        /// accepted allied marker; the main force then answers ally defense, armada, allied zone strike, human push.
        /// </summary>
        internal IReadOnlyList<EnemyTeamAnswer> TeamAnswersFor(bool isMainForce) =>
            isMainForce ? _mainForceAnswers : _groupAnswers;

        // No allied marker source (no allied AI in the battle): no marker answer.
        private EnemyTeamAnswer[] CreateGroupAnswers() => AlliedMarkers == null
            ? Array.Empty<EnemyTeamAnswer>()
            : new EnemyTeamAnswer[] { new EnemyAlliedMarkerAnswer(AlliedMarkers, _teamPicture, _routeSafety, _group) };

        private EnemyTeamAnswer[] CreateMainForceAnswers(EnemyTeamAnswer[] groupAnswers)
        {
            var answers = new List<EnemyTeamAnswer>(groupAnswers);
            answers.Add(_allyDefense);
            answers.Add(_armadaAnswer);
            answers.Add(_zoneStrike);
            answers.Add(_humanPush);
            return answers.ToArray();
        }

        internal EnemyAllyDefenseAnswer AllyDefense => _allyDefense;

        internal EnemyArmadaAnswer ArmadaAnswer => _armadaAnswer;

        internal EnemyZoneStrikeAnswer ZoneStrike => _zoneStrike;

        internal EnemyHumanPushAnswer HumanPush => _humanPush;

        internal EnemyTeamAssaultStaging TeamAssault => _teamAssault;

        /// <summary>Gather point and last-stand point picks of the fleet planner that owns this builder.</summary>
        internal EnemyGatherPointPicker CreateGatherPointPicker() =>
            new EnemyGatherPointPicker(this, _owner.Id, _playerRoster, _worldSnapshot, _zones);

        /// <summary>The flagship fact of the fleet planner that owns this builder (P4).</summary>
        internal EnemyFlagship CreateFlagship(IEnemyHeroShips heroShips) => new EnemyFlagship(_entityLocator, heroShips);

        public IEnemyStrikeSituation StrikeSituation => _strike;

        /// <summary>Where the reserve waits when no zone needs a force: ahead of home, toward the map center.</summary>
        public Vector3 GetIdleGatherPoint(Vector3 home) => _capture.GetHomeGatherPoint(home, CenterPosition ?? home);

        /// <summary>This builder's own base and home lookup (the fleet planner reads home and station count).</summary>
        internal EnemyHomeFinder HomeFinder => _homeFinder;

        /// <summary>This builder's team zone count (the fleet planner reads whether the team is behind).</summary>
        internal EnemyTeamZones TeamZones => _teamZones;

        /// <summary>Fills <paramref name="force"/> with the ship at its current strength; false when it is gone.</summary>
        public bool TryBuildShipForce(IShipEntity ship, ForceComposition force)
        {
            force.Clear();
            if (!_entityLocator.TryGetEntity(ship.EntityId, out IEntity entity) ||
                entity.Status.IsDestroyed || !entity.Status.HasUnits)
            {
                return false;
            }

            _forceBuilder.AddUnit(force, entity);
            return true;
        }

        public void RecordZoneAllocation(string details) =>
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "zoneAlloc", details);

        /// <summary>S5: an ally-defence answer with nothing to fight this long is released.</summary>
        public const float ALLY_DEFENSE_IDLE_SECONDS = 30f;
        /// <summary>S5: a released ally-defence answer is not taken again for this long.</summary>
        public const float ALLY_DEFENSE_RELEASE_SECONDS = TeamAiCooperation.ZONE_STRIKE_SECONDS;

        /// <summary>
        /// A team station is under pressure, or a hostile armada threatens a team station or held zone. Zone forces then
        /// keep only what they need and the rest stays with the main force. Set by
        /// <see cref="EnemyFleetSituationAssessor.AssessStation"/>.
        /// </summary>
        public bool LateGameSituation => _fleet.LateGameSituation;

        /// <summary>
        /// A station of this AI or of an allied AI is under pressure. Set by
        /// <see cref="EnemyFleetSituationAssessor.AssessStation"/>.
        /// </summary>
        public bool TeamStationPressure => _fleet.TeamStationPressure;

        /// <summary>
        /// S4 end game, by situation: the station is at its top level and the unit cap is full or an assault surplus is
        /// banked. The center no longer holds the fleet; zone forces return to the main force. Set by
        /// <see cref="EnemyFleetSituationAssessor.AssessStation"/>.
        /// </summary>
        public bool EndGameSituation => _fleet.EndGameSituation;

        /// <summary>This AI's money at the last reinforcement report.</summary>
        public float OwnBank => OwnReinforcement.Bank;

        /// <summary>
        /// S3: the whole fleet rates at least the attack ratio at the focused hostile station and the unit cap is full
        /// or an assault surplus is banked: zone forces keep only what their zone needs, the rest gathers to strike.
        /// Set by <see cref="EnemyFleetSituationAssessor.AssessStation"/>.
        /// </summary>
        public bool PressSituation => _fleet.PressSituation;

        /// <summary>
        /// S3: assault capitals over the whole fleet (every group). Set by
        /// <see cref="EnemyFleetSituationAssessor.AssessStation"/>.
        /// </summary>
        public int FleetAssaultCapitals => _fleet.FleetAssaultCapitals;

        /// <summary>
        /// The player-wide station and fleet situation of the cycle start, and the deployment questions that read it
        /// (main builder; the unit commander calls it).
        /// </summary>
        internal EnemyFleetSituationAssessor FleetSituation => _situation;

        /// <summary>Landing safety questions of production (the unit commander answers them).</summary>
        internal EnemyDeploymentSafety DeploymentSafety => _deploymentSafety;

        /// <summary>G3 scuttle pick of the unit commander.</summary>
        internal EnemyScuttlePicker Scuttle => _scuttle;

        /// <summary>
        /// W63 rating at <paramref name="area"/> on the fleet-advantage scale: <paramref name="own"/> (worth
        /// <paramref name="ownValue"/> credits) plus the team's other units that can be within
        /// <see cref="LOCAL_ENGAGEMENT_RADIUS"/> of the area in <see cref="EnemyFleetRating.REACH_WINDOW_SECONDS"/>, against
        /// the known hostile units that can, both sides with the reinforcement credits of the last
        /// <see cref="Build"/>. With <paramref name="withStructures"/> the team's armed platforms and stations at the area
        /// fight too (a fight held there). Call it on a group builder after its Build: the group's own ships are the ones
        /// left out of the team's units.
        /// </summary>
        private float RateReachAt(ForceComposition own, float ownValue, Vector3 area, bool withStructures) =>
            _group.RateReachAt(own, ownValue, area, withStructures);

        /// <summary>W63 reach rating of this group at a hostile target, with the loss-exchange correction (W67).</summary>
        private float RateAtTarget(IEntity target, float tradeCorrection) => ClampAdvantage(tradeCorrection *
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
            capitalCapped && (decisiveSurplus || endGame && assaultRaw >= CAPPED_END_GAME_ADVANTAGE);

        /// <summary>
        /// F2: an assault under way goes on while it rates at least <see cref="ASSAULT_KEEP_ADVANTAGE"/>, and for
        /// <see cref="MIN_ASSAULT_SECONDS"/> regardless; its opening terms (capitals, center, plan) no longer apply.
        /// </summary>
        internal static bool KeepsAssault(bool assaultUnderWay, float assaultRaw, float assaultHeldSeconds) =>
            assaultUnderWay && (assaultRaw >= ASSAULT_KEEP_ADVANTAGE || assaultHeldSeconds < MIN_ASSAULT_SECONDS);

        /// <summary>
        /// F5: a fleet holding the center and most zones pushes the station at <see cref="CENTER_PUSH_ADVANTAGE"/>
        /// without assault capitals and without a reinforcement plan.
        /// </summary>
        internal static bool IsCenterPush(float assaultRaw, bool securedCenter, bool zoneMajority) =>
            securedCenter && zoneMajority && assaultRaw >= CENTER_PUSH_ADVANTAGE;


        /// <summary>
        /// The assault's plan term: an allied assault (the allied ships are the strike), a push (rated
        /// <see cref="PUSH_ADVANTAGE"/> at the base, its guns, platforms and repairers included), or a reinforcement plan
        /// with zone majority, a decisive surplus or the end game. Battle 20261210_134157: two fleets rated the human
        /// base at <c>assaultRaw</c> ≥ 3 idled 6.5 min with <c>reinforcementPlan=False</c> while it had no fleet left.
        /// </summary>
        internal static bool IsAssaultPlanned(float assaultRaw, bool allyAssault, bool reinforcementPlan,
            bool zoneMajority, bool decisiveSurplus, bool endGame) =>
            assaultRaw >= 1f && (allyAssault || assaultRaw >= PUSH_ADVANTAGE ||
                reinforcementPlan && (zoneMajority || decisiveSurplus || endGame));

        /// <summary>The returned collections and their force compositions are borrowed until the next Build on this builder.</summary>
        public EnemyStrategicContext Build(IReadOnlyList<IShipEntity> ships = null,
            ISet<string> reservedCaptureObjectives = null, bool preferStrategicObjectives = false,
            bool unbuiltMinesOnly = false, EnemyGroupCycleInput cycle = default)
        {
            _cycle = cycle;
            _group.GroupId = cycle.GroupId;
            _group.CommittedBody = cycle.CommittedBody;
            _group.PreferStrategicObjectives = preferStrategicObjectives;
            List<IShipEntity> ownShips = CollectOwnShips(ships);
            _capture.ReservedCaptureObjectives = reservedCaptureObjectives;
            MeasureOwnFleet(ownShips, out float fleetInvestment, out float assaultInvestment);
            EnemyContextFocus focus = FindHomeAndFocus(ownShips, preferStrategicObjectives);
            float now = BattleClock.CurrentElapsed;
            _teamPicture.EnsureRefreshed(now);
            _targets.FleetTarget = _targets.FindClosestKnownShip(focus.Origin, now);
            IEntity enemyFleetTarget = _targets.FleetTarget;
            int focusTeamShipCount = _targets.CountKnownShips(focus.FocusEnemy, now);
            float hostileEconomyPressure = _group.GetHostileEconomyPressure(focus.FocusEnemy);
            int ownedCapturableZoneCount = _reinforcementZonesSystem.GetOwnedCapturableZoneCount(_owner.Id);
            BuildFleetForces(ships == null, focus.FocusEnemy, now);
            IEntity defenseTarget = BuildBaseThreat(focus.OwnBase, now);
            Vector3 localOrigin = FindLocalFightAndTargets(ownShips, focus.Origin, focus.OwnBase, now);
            // Zones are rated for the force that would go: the main force counts allied strike strength.
            _group.AssessedForce = ShareStrikeStrength(ownShips, focus, ships != null && preferStrategicObjectives, now);
            _group.Home = focus.Home;
            int teamHeldZones = _teamZones.CountTeamHeldZones(out bool hasZoneMajority);
            _capture.BehindOnZones = _teamZones.IsBehindOnZones(teamHeldZones);
            EnemyCaptureObjective captureObjective = SelectCaptureObjective(focus.Origin, now, unbuiltMinesOnly);
            EnemyRetreatPlan retreat = PlanRetreat(ownShips, focus, now);
            ReinforcementZone center = EnemyZoneGeometry.GetCenter(_zones.Zones);
            bool securedCenter = center != null && !center.IsContested && _playerRoster.IsAllied(_owner.Id, center.Owner);
            Vector3? guardPosition = FindGuardPosition(focus, captureObjective, center, securedCenter,
                preferStrategicObjectives);
            float baseThreatRatio = _baseThreat.ThreatForce.IsEmpty
                ? 0f
                : 1f / CombatMatchup.Advantage(_group.OwnForce, _baseThreat.ThreatForce);
            EnemyContextRatings ratings = RateFleet(ownShips, focus, localOrigin, ships == null, fleetInvestment, now);
            EnemyAssaultGateResult assault = RateAssaultGate(ownShips.Count, focus, ratings, assaultInvestment,
                hasZoneMajority, center, securedCenter, preferStrategicObjectives);
            bool canHunt = SampleAdvantageAndDecideHunt(ratings, enemyFleetTarget, focus.EnemyBaseTarget, securedCenter,
                assault.CanAssault, focus.Origin, now, out Vector3? huntPoint, out bool fleetAtBase);
            IEntity assaultTarget = focus.EnemyBaseTarget == null
                ? null : _targets.FindAssaultTarget(focus.EnemyBaseTarget, focus.Origin, now);
            float strengthRatio = RateStrengthMark(ownShips, focus.FocusEnemy, now);
            // G3: only the main force is sent; an own station under pressure keeps the normal defense rules.
            bool mustSpend = preferStrategicObjectives && _faction.MustSpend && !_stationPressure.HasPressure;
            AssaultGate += EnemyAssaultGateText.Mark(strengthRatio, mustSpend, fleetAtBase);
            EnemyStrategicSnapshot snapshot = CreateSnapshot(ownShips, focus, focusTeamShipCount, ownedCapturableZoneCount,
                ratings, baseThreatRatio, captureObjective, retreat, guardPosition, center, securedCenter, assault, canHunt,
                strengthRatio, mustSpend, preferStrategicObjectives, fleetAtBase);
            CollectShipAndTargetForces(ownShips, enemyFleetTarget, focus.EnemyBaseTarget, assaultTarget, defenseTarget, now);
            return AssembleContext(snapshot, ownShips, focus, captureObjective, guardPosition, enemyFleetTarget,
                defenseTarget, retreat, ratings, hostileEconomyPressure, teamHeldZones, assaultTarget, huntPoint);
        }

        /// <summary>The group's living ships into <see cref="EnemyGroupForces.OwnShips"/>; every own ship without a group.</summary>
        private List<IShipEntity> CollectOwnShips(IReadOnlyList<IShipEntity> ships)
        {
            _group.GroupScoped = ships != null;
            if (ships == null)
            {
                return GetShips(_owner.Id);
            }

            _group.OwnShips.Clear();
            for (int i = 0; i < ships.Count; i++)
            {
                IShipEntity ship = ships[i];
                if (_entityLocator.TryGetEntity(ship.EntityId, out IEntity entity) &&
                    !entity.Status.IsDestroyed)
                {
                    _group.OwnShips.Add(ship);
                }
            }
            return _group.OwnShips;
        }

        /// <summary>
        /// Ion risk, shield share, own ship ids and assault capitals of the group; what its fleet and its assault
        /// capitals cost (from level 4; before that a flat sum per ship).
        /// </summary>
        private void MeasureOwnFleet(List<IShipEntity> ownShips, out float fleetInvestment, out float assaultInvestment)
        {
            _group.IonRiskWeight = 1f;
            float groupShields = 0f;
            float groupDurability = 0f;
            _group.OwnShipIds.Clear();
            _assaultCapitals.Clear();
            assaultInvestment = 0f;
            const float EARLY_FLEET_CREDITS_PER_SHIP = 1000f;
            fleetInvestment = _faction.CurrentLevel >= 4 ? 0f :
                ownShips.Count * EARLY_FLEET_CREDITS_PER_SHIP;
            foreach (IShipEntity ship in ownShips)
            {
                if (_group.GroupScoped)
                {
                    _group.OwnShipIds.Add(ship.EntityId);
                }

                if (!_entityLocator.TryGetEntity(ship.EntityId, out IEntity shipEntity))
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
        }

        /// <summary>
        /// The group's center, own base and home, the focus enemy (S6: the allied assault's station owner, written to
        /// the team cooperation) and its base target; sets <see cref="EnemyGroupForces.StrategicCenter"/>.
        /// </summary>
        private EnemyContextFocus FindHomeAndFocus(List<IShipEntity> ownShips, bool preferStrategicObjectives)
        {
            Vector3 origin = ToVector(CalculateFleetCenter(ownShips));
            IEntity ownBase = _homeFinder.FindOwnBase(origin);
            Vector3 home = ownBase != null ? ownBase.GetFacade<IEntityTransformFacade>().Transform.position :
                _homeFinder.GetHomeWithoutStation(origin);
            // S6: a main force joins allied human ships fighting at a hostile station; own station pressure wins.
            IEntity allyAssaultStation = preferStrategicObjectives && !_stationPressure.HasPressure
                ? _humanAllyWatch.FindAllyAssaultStation(origin, BattleClock.CurrentElapsed) : null;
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
            IEntity enemyBaseTarget = allyAssaultStation ??
                _targets.FindClosestEntity(SpaceStationRoles.IsPlayerBase, owner => owner == focusEnemy, origin);
            _group.StrategicCenter = enemyBaseTarget == null ? home :
                (home + enemyBaseTarget.GetFacade<IEntityTransformFacade>().Transform.position) * 0.5f;
            return new EnemyContextFocus(origin, ownBase, home, allyAssaultStation, focusEnemy, enemyBaseTarget);
        }

        /// <summary>
        /// The group's own force, the team force (no group: the whole fleet) and the known force of the focus enemy's
        /// team.
        /// </summary>
        private void BuildFleetForces(bool wholeFleet, PlayerId focusEnemy, float now)
        {
            PlayerId self = _owner.Id;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (FORCE_BUILDS_MARKER.Auto())
            {
#endif
            _group.OwnForceValue = _forceBuilder.Build(_group.OwnForce, entity => entity.Owner == self &&
                (!_group.GroupScoped || _group.OwnShipIds.Contains(entity.Id)));
            if (wholeFleet)
            {
                _forceBuilder.Build(_group.OwnTeamForce, entity => _playerRoster.IsAllied(self, entity.Owner));
            }

            _forceBuilder.BuildKnown(_group.FocusTeamForce, _intel, now,
                sighting => focusEnemy != PlayerId.None && _playerRoster.IsAllied(focusEnemy, sighting.Owner));
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            }
#endif
        }

        /// <summary>Threats to the own base and team assets and their known force; the defense target, null when none.</summary>
        private IEntity BuildBaseThreat(IEntity ownBase, float now)
        {
            IEntity defenseTarget;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (BUILD_BASE_THREAT_MARKER.Auto())
            {
#endif
            defenseTarget = _baseThreat.Build(ownBase);
            _baseThreat.BuildThreatForce(now);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            }
#endif
            return defenseTarget;
        }

        /// <summary>
        /// The local fight's forces and center (shields off in an ion storm), then the siege flag, local threat and
        /// raid target; the whole fleet also updates recovery. Returns the local fight's center.
        /// </summary>
        private Vector3 FindLocalFightAndTargets(List<IShipEntity> ownShips, Vector3 origin, IEntity ownBase, float now)
        {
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
                _recoveryAssessor.Update(origin, ownBase, now);
            }

            return localOrigin;
        }

        /// <summary>
        /// The force a zone is rated for: a main force publishes its strike to allies and counts their strike strength;
        /// every other group its own force.
        /// </summary>
        private ForceComposition ShareStrikeStrength(List<IShipEntity> ownShips, in EnemyContextFocus focus,
            bool sharesStrike, float now)
        {
            if (!sharesStrike)
            {
                return _group.OwnForce;
            }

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

            _teamPicture.Cooperation.PublishStrike(_owner.Id, _group.OwnForce, focus.FocusEnemy, focus.Origin,
                !_stationPressure.HasPressure && !_recovery.IsActive && !IsRetreating(ownShips), now, slowest);
            _combinedStrikeForce.CopyFrom(_group.OwnForce);
            _teamPicture.Cooperation.AddAlliedStrikeStrength(_combinedStrikeForce, _owner.Id, focus.FocusEnemy,
                focus.Origin, now);
            return _combinedStrikeForce;
        }

        private EnemyCaptureObjective SelectCaptureObjective(Vector3 origin, float now, bool unbuiltMinesOnly)
        {
            EnemyCaptureObjective captureObjective;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (SELECT_CAPTURE_OBJECTIVE_MARKER.Auto())
            {
#endif
            captureObjective = _capture.SelectCaptureObjective(origin, now, unbuiltMinesOnly);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            }
#endif
            return captureObjective;
        }

        /// <summary>
        /// An outmatched group away from held ground pulls back to its gathering point instead of dying in place; a
        /// group already retreating keeps its point (W49). Updates the kept retreat point.
        /// </summary>
        private EnemyRetreatPlan PlanRetreat(List<IShipEntity> ownShips, in EnemyContextFocus focus, float now)
        {
            Vector3 origin = focus.Origin;
            // The live local rating with this tick's loss exchange, as the decision rates it below.
            float liveLocal = ClampAdvantage(CombatMatchup.Advantage(_group.LocalOwnForce, _group.LocalThreatForce) *
                GetTradeCorrection(focus.FocusEnemy, now));
            Vector3? withdrawPoint = _routeSafety.FindWithdrawPoint(origin, focus.Home,
                EnemyStrategicDecisionModel.IsLosingFight(liveLocal, _localFight.FightStartRaw) ||
                AssignedZoneId != null && !_group.LocalThreatForce.IsEmpty &&
                EnemyStrategicDecisionModel.IsCaptureFightLost(liveLocal));
            // This call's reason, before the strike situation searches again.
            EnemyWithdrawBlock withdrawBlock = _routeSafety.LastWithdrawBlock;
            // W49: a group already retreating keeps the point it retreats to until it gets there.
            bool retreating = _group.GroupScoped && !_stationPressure.HasPressure && IsRetreating(ownShips);
            // A kept point whose route now crosses hostile ground is dropped for a new one (2026-11-28: retreats kept
            // heading through the center the enemy had taken), and so is one a hostile fleet now cuts off (battle
            // 20261222_182615: a retreat ran 4,200 past the hostile body).
            if (retreating && _retreatPoint.HasValue &&
                _routeSafety.KeepsRetreatPoint(origin, _retreatPoint.Value, now))
            {
                withdrawPoint = _retreatPoint;
            }
            else
            {
                _retreatPoint = withdrawPoint;
            }

            // The kept point's route when it was checked, else the search's last one.
            EnemyRouteCheck routeCheck = _routeSafety.LastRouteCheck;
            bool reachedRetreatPoint = !retreating || !_retreatPoint.HasValue ||
                EnemyZoneGeometry.PlanarDistance(origin, _retreatPoint.Value) <= FleetCohesion.RADIUS;
            Vector3? retreatAnchor = withdrawPoint ?? _routeSafety.FindRetreatAnchor(origin, focus.OwnBase);
            return new EnemyRetreatPlan(withdrawPoint, retreatAnchor, reachedRetreatPoint, withdrawBlock, routeCheck);
        }

        /// <summary>
        /// Where the group waits, gathers or guards, moved out of ion storms; null when it has no guard site (a zone force
        /// with something to capture).
        /// </summary>
        private Vector3? FindGuardPosition(in EnemyContextFocus focus, EnemyCaptureObjective captureObjective,
            ReinforcementZone center, bool securedCenter, bool preferStrategicObjectives)
        {
            Vector3 origin = focus.Origin;
            Vector3 home = focus.Home;
            // Never guard a zone the team does not hold; a group too weak for every zone gathers at its staging point.
            Vector3? stagingPoint = _capture.AssembleArea >= 0 ? _capture.GetStagingPoint(_capture.AssembleArea, home) : (Vector3?)null;
            // A zone force whose zone has nothing left to take guards the zone's nearest own satellite.
            Vector3? guardPosition = stagingPoint ?? (AssignedZoneId != null
                ? captureObjective == null
                    ? ZoneHoldsBack ? ZoneGuardPoint : FindOwnSatelliteInAssignedZone(origin) ?? ZoneGuardPoint
                    : null
                : (preferStrategicObjectives && securedCenter ? center.Center : (Vector3?)null) ?? _teamZones.FindNearbyHeldZone(origin));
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

            return guardPosition;
        }

        /// <summary>
        /// The local and fleet ratings: the local fight, then what can reach the group's area (W63) with the unseen
        /// fleet estimate, both corrected by the loss exchange (W67). Records the fight and notes the local rating.
        /// </summary>
        private EnemyContextRatings RateFleet(List<IShipEntity> ownShips, in EnemyContextFocus focus, Vector3 localOrigin,
            bool wholeFleet, float fleetInvestment, float now)
        {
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
                foreach (AiWorldSnapshot.Entry entry in _worldSnapshot.GetOwnedUnits(_owner.Id))
                {
                    _group.ReachExcluded.Add(entry.Id);
                }
            }

            _group.CollectReach(_group.OwnForce, focus.Origin, wholeFleet);
            float visibleAdvantage = EnemyFleetRating.Rate(_group.ReachOwnForce, _group.ReachHostileForce, _group.OwnForce, _group.OwnForceValue,
                _group.OwnCredits, _group.HostileIncomeCredits, _group.RatedOwnForce, _group.RatedHostileForce);
            float unseenInvestment = _unseenFleet.Estimate(focus.FocusEnemy, now, fleetInvestment);
            float fleetRaw = visibleAdvantage;
            // An unseen hostile fleet only ever lowers the rating (battle 20261207_152659: it raised 1.05 to 2.10).
            if (unseenInvestment > 0f)
            {
                fleetRaw = Mathf.Min(visibleAdvantage, Mathf.Max(EnemyFleetRating.Rate(_group.ReachOwnForce,
                        _group.ReachHostileForce, _group.OwnForce, _group.OwnForceValue, _group.OwnCredits,
                        _group.HostileIncomeCredits + unseenInvestment, _group.RatedOwnForce, _group.RatedHostileForce),
                    visibleAdvantage * EnemyUnseenFleetEstimator.MAX_UNSEEN_INVESTMENT_SHARE));
            }

            bool hasFleetThreat = !_group.ReachHostileForce.IsEmpty || unseenInvestment > 0f;
            // W67: both ratings carry the loss exchange seen against this enemy so far.
            float tradeCorrection = GetTradeCorrection(focus.FocusEnemy, now);
            localRaw = ClampAdvantage(localRaw * tradeCorrection);
            fleetRaw = ClampAdvantage(fleetRaw * tradeCorrection);
            _localFight.NoteRating(localRaw, localOrigin, now);
            return new EnemyContextRatings(localRaw, fleetRaw, visibleAdvantage, unseenInvestment, hasFleetThreat,
                tradeCorrection);
        }

        /// <summary>Whether a main force may assault the focus enemy's base; writes <see cref="AssaultGate"/> (W43).</summary>
        private EnemyAssaultGateResult RateAssaultGate(int ownShipCount, in EnemyContextFocus focus,
            in EnemyContextRatings ratings, float assaultInvestment, bool hasZoneMajority, ReinforcementZone center,
            bool securedCenter, bool preferStrategicObjectives)
        {
            // W63: an assault or a hunt is rated where it fights: what each side can bring to the target in the reach
            // window, not what stands around the group now.
            // The base's own guns, platforms and repairers count: the assault is rated against what defends it.
            // F1 / F4 (battle 20261214_190313): a main force rates the force the assault recalls (its zone and capture
            // forces, wherever they are) and a share of the finished ships waiting to land; the 3–9 ship main group
            // alone rated 0.1–0.6 while the fleet rated 2.5–4.
            float heldShipCredits = preferStrategicObjectives ? HELD_SHIP_ASSAULT_SHARE * _faction.HeldShipValue : 0f;
            float assaultRaw = focus.EnemyBaseTarget == null ? ratings.FleetRaw : ClampAdvantage(ratings.TradeCorrection *
                _group.RateAssaultAt(_group.OwnForce, _group.OwnForceValue,
                    focus.EnemyBaseTarget.GetFacade<IEntityTransformFacade>().Transform.position,
                    preferStrategicObjectives, heldShipCredits));
            int joinShips = focus.EnemyBaseTarget == null ? 0 : _group.AssaultJoinShips;
            bool hasDecisiveSurplus = _faction.HasAssaultSurplus && assaultRaw >= 2f &&
                assaultInvestment >= 2f * ratings.UnseenInvestment;
            // F2: an assault under way goes on above the keep line (below the entry line) and for its minimum time;
            // its opening terms no longer apply. Station pressure still calls it home; a losing fight still retreats.
            bool keepsAssault = KeepsAssault(_cycle.AssaultUnderWay, assaultRaw, _cycle.AssaultHeldSeconds);
            // S4: the end game skips the center and zone-majority terms; S6: so does joining an allied assault, which
            // also needs no capital strike group and no reinforcement wave (the allied ships are the strike).
            bool endGame = preferStrategicObjectives && EndGameSituation;
            bool allyAssault = focus.AllyAssaultStation != null;
            bool skipsCenter = endGame || allyAssault;
            // S3: the gate counts capitals over the whole fleet; the strike itself still needs them in this group.
            // End game: finished capitals held in the queue count too. That assault sends the whole fleet, and at the
            // field cap the capitals land only as ships die (2026-11-27 online match: 10 minutes at the center with
            // 10+ waiting, capitals=0). A capital strike outside the end game needs them landed, so it does not count them.
            int gateCapitals = preferStrategicObjectives
                ? Math.Max(_assaultCapitals.Count, FleetAssaultCapitals) + (endGame ? _faction.HeldAssaultCapitals : 0)
                : _assaultCapitals.Count;
            // User battle 2026-12-06 16:14: Rebels with zone majority and assaultRaw 2–3 never pushed (center held by the
            // enemy, 0 capitals). A fleet rated PUSH_ADVANTAGE at the base, its defenses included, pushes regardless:
            // it waives the center term and (battle 20261210_134157: 6.5 min idle at assaultRaw >= 3 with
            // reinforcementPlan=False) the reinforcement plan term.
            bool pushes = assaultRaw >= PUSH_ADVANTAGE;
            // F5: holding the center and most zones, a lower line waives the capital and plan terms.
            bool centerPush = IsCenterPush(assaultRaw, securedCenter, hasZoneMajority);
            bool assaultPlanned = IsAssaultPlanned(assaultRaw, allyAssault, _faction.HasAssaultReinforcementPlan,
                hasZoneMajority, hasDecisiveSurplus, endGame);
            bool opens = (center == null || securedCenter || skipsCenter || pushes) &&
                (centerPush || HasAssaultCapitals(gateCapitals, allyAssault, _faction.IsAssaultCapitalCapped,
                    hasDecisiveSurplus, endGame, assaultRaw) && assaultPlanned);
            bool canAssault = preferStrategicObjectives &&
                !_stationPressure.HasPressure && focus.OwnBase != null && _productionAccess.HasHostBase &&
                (opens || keepsAssault);
            AssaultGate = FormattableString.Invariant(
                $"capitals={_assaultCapitals.Count};fleetCapitals={FleetAssaultCapitals};heldCapitals={_faction.HeldAssaultCapitals};capitalCapped={_faction.IsAssaultCapitalCapped};reinforcementPlan={_faction.HasAssaultReinforcementPlan};zoneMajority={hasZoneMajority};decisiveSurplus={hasDecisiveSurplus};keep={keepsAssault};assaultRaw={assaultRaw:F2};objective={_gameModel.VictoryCondition};securedCenter={securedCenter};stationPressure={_stationPressure.HasPressure};hostBase={_productionAccess.HasHostBase};reserveShips={ownShipCount};press={PressSituation};endGame={endGame};allyAssault={allyAssault};canAssault={canAssault};reserveReady={_faction.ReserveReadyCapacity};push={pushes};{_humanAllyWatch.SiegeTelemetry};defenseHolds={_stationPressure.DefenseHolds};homeGuard={_stationPressure.HomeGuardShips};released={_stationPressure.ReleasedShips};centerPush={centerPush};assaultJoinShips={joinShips};heldShipCredits={heldShipCredits:F0};assaultHeld={_cycle.AssaultHeldSeconds:F1}");
            return new EnemyAssaultGateResult(endGame, allyAssault, skipsCenter, canAssault);
        }

        /// <summary>
        /// Samples the advantage smoother, then decides the hunt: a visible enemy fleet ship, else (P3) the remembered
        /// fleet; a lost local fight turns the local threat into the last-stand target. Returns whether the group may hunt.
        /// </summary>
        private bool SampleAdvantageAndDecideHunt(in EnemyContextRatings ratings, IEntity enemyFleetTarget,
            IEntity enemyBaseTarget, bool securedCenter, bool canAssault, Vector3 origin, float now,
            out Vector3? huntPoint, out bool fleetAtBase)
        {
            EnemyAiDifficultyProfile profile = EnemyAiDifficultyProfile.Get(_owner.Difficulty);
            float retreatLine = profile.RetreatAdvantage;
            _advantageSmoother.Sample(ratings.LocalRaw, ratings.FleetRaw, now, !_group.LocalThreatForce.IsEmpty,
                ratings.HasFleetThreat, retreatLine);
            // A held center keeps the fleet home unless it may assault, or it clearly outmatches the enemy (the decision
            // model's press rule): 2026-11-27, 28 ships at 5-85x sat at the center for 10 minutes with no capitals.
            bool pressesAdvantage = _advantageSmoother.Fleet >=
                profile.RequiredAttackRatio * EnemyStrategicDecisionModel.PRESS_ADVANTAGE_SCALE;
            bool canHunt = enemyFleetTarget != null && (!securedCenter || canAssault || pressesAdvantage) &&
                !_targets.IsNearHostileBase(enemyFleetTarget.GetFacade<IEntityTransformFacade>().Transform.position) &&
                RateAtTarget(enemyFleetTarget, ratings.TradeCorrection) >= profile.HuntAdvantage;
            // H1: the hunt would be fought inside the gun reach of the base the assault targets.
            fleetAtBase = enemyFleetTarget != null && _targets.IsNearBase(
                enemyFleetTarget.GetFacade<IEntityTransformFacade>().Transform.position, enemyBaseTarget);
            // P3: no visible fleet ship → hunt the remembered fleet at its last known center, rated by its strength
            // times the intel confidence there (an old sighting weighs less).
            huntPoint = null;
            if (enemyFleetTarget == null && _group.GroupScoped &&
                _targets.TryGetRememberedFleet(now, out HostileArmada rememberedFleet, out float fleetConfidence))
            {
                fleetAtBase = _targets.IsNearBase(rememberedFleet.Center, enemyBaseTarget);
                _rememberedFleetForce.Clear();
                _rememberedFleetForce.AddShare(rememberedFleet.Strength, fleetConfidence);
                EnemyHuntMemoryOutcome outcome = !(!securedCenter || canAssault || pressesAdvantage)
                    ? EnemyHuntMemoryOutcome.HoldsCenter
                    : _targets.IsNearHostileBase(rememberedFleet.Center) ? EnemyHuntMemoryOutcome.NearHostileBase
                    : ClampAdvantage(ratings.TradeCorrection * CombatMatchup.Advantage(_group.OwnForce, _rememberedFleetForce)) <
                      profile.HuntAdvantage ? EnemyHuntMemoryOutcome.Outmatched : EnemyHuntMemoryOutcome.Go;
                _targets.RecordHuntMemory(outcome, now);
                if (outcome == EnemyHuntMemoryOutcome.Go)
                {
                    canHunt = true;
                    huntPoint = rememberedFleet.Center;
                }
            }
            if (_targets.LocalThreat != null && _advantageSmoother.Local <= retreatLine)
            {
                _targets.LocalThreat = _targets.FindLastStandTarget(origin, now) ?? _targets.LocalThreat;
            }

            return canHunt;
        }

        private EnemyStrategicSnapshot CreateSnapshot(List<IShipEntity> ownShips, in EnemyContextFocus focus,
            int focusTeamShipCount, int ownedCapturableZoneCount, in EnemyContextRatings ratings, float baseThreatRatio,
            EnemyCaptureObjective captureObjective, in EnemyRetreatPlan retreat, Vector3? guardPosition,
            ReinforcementZone center, bool securedCenter, in EnemyAssaultGateResult assault, bool canHunt,
            float strengthRatio, bool mustSpend, bool preferStrategicObjectives, bool fleetAtBase) =>
            new EnemyStrategicSnapshot(
                victoryCondition: _gameModel.VictoryCondition,
                difficulty: _owner.Difficulty,
                ownShipCount: ownShips.Count,
                enemyShipCount: focusTeamShipCount,
                hasCaptureTarget: captureObjective != null,
                hasEnemyBaseTarget: focus.EnemyBaseTarget != null,
                hasOwnBase: focus.OwnBase != null,
                ownedCapturableZoneCount: ownedCapturableZoneCount,
                fleetAdvantage: _advantageSmoother.Fleet,
                localRaw: ratings.LocalRaw, fleetRaw: ratings.FleetRaw,
                baseThreatRatio: baseThreatRatio,
                hasThreatenedSite: captureObjective != null && captureObjective.IsThreatened,
                localAdvantage: _advantageSmoother.Local,
                hasLocalThreat: _targets.LocalThreat != null,
                hasRaidTarget: _targets.RaidTarget != null,
                isRegrouped: IsRegrouped(ownShips),
                hasStationPressure: _stationPressure.HasPressure,
                hasSafeRetreat: retreat.RetreatAnchor.HasValue,
                hasEconomyRaidTarget: _targets.RaidTarget != null && _targets.RaidTarget.TryGetFacade(out IMiningFacilityFacade _),
                recoveryMode: _recovery.IsActive,
                isStationCritical: _stationPressure.IsStationCritical,
                hasGuardSite: guardPosition.HasValue,
                isCenterGuardGoal: preferStrategicObjectives && center != null && !assault.CanAssault && !assault.SkipsCenter,
                canAssaultBase: assault.CanAssault,
                // P3 step 3: a capturable zone no longer shuts the hunt off; the rule scores decide (CaptureZone 0.6
                // beats the plain hunt 0.5, a clearly outmatched enemy fleet is pressed at 0.75).
                canHuntFleet: canHunt,
                hasSecuredCenter: preferStrategicObjectives && securedCenter,
                canDisengage: retreat.WithdrawPoint.HasValue,
                raidWhenBehind: preferStrategicObjectives && _capture.BehindOnZones && captureObjective == null,
                // Sabotage (user 2026-12-06): nothing to capture, and the raid target stands in a hostile-held zone.
                hasSabotageTarget: captureObjective == null && _targets.RaidTarget != null &&
                    _teamZones.IsInHostileZone(_targets.RaidTarget.GetFacade<IEntityTransformFacade>().Transform.position),
                isLateGame: LateGameSituation,
                hasReachedRetreatPoint: retreat.ReachedRetreatPoint,
                tradeCorrection: ratings.TradeCorrection,
                isEndGame: assault.EndGame,
                joinsAllyAssault: assault.AllyAssault,
                strengthRatio: strengthRatio,
                mustSpend: mustSpend,
                fightStartLocal: _localFight.FightStartRaw,
                isLatePhase: EnemyStrategicDecisionModel.IsLatePhase(_faction.CurrentLevel, BattleClock.CurrentElapsed),
                enemyFleetAtBase: fleetAtBase,
                // J1: the main force strikes back while the defense holds and the home guard keeps the detachment.
                strikesBack: IsReserve && _stationPressure.DefenseHolds && _stationPressure.HomeGuardShips > 0,
                isHomeGuard: IsHomeGuard);

        /// <summary>
        /// Each ship's force (carriers with their guarding wings) for the order receivers, and the forces of the targets
        /// the orders may pick.
        /// </summary>
        private void CollectShipAndTargetForces(List<IShipEntity> ownShips, IEntity enemyFleetTarget,
            IEntity enemyBaseTarget, IEntity assaultTarget, IEntity defenseTarget, float now)
        {
            _group.ResetLent();
            foreach (IShipEntity ship in ownShips)
            {
                if (!_entityLocator.TryGetEntity(ship.EntityId, out IEntity entity))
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
        }

        /// <summary>
        /// The context: the snapshot, the targets and forces, the capture site's blocking facility, and (X2) a hold point
        /// for a zone force's idle ships that the decision does not see.
        /// </summary>
        private EnemyStrategicContext AssembleContext(EnemyStrategicSnapshot snapshot, List<IShipEntity> ownShips,
            in EnemyContextFocus focus, EnemyCaptureObjective captureObjective, Vector3? guardPosition,
            IEntity enemyFleetTarget, IEntity defenseTarget, in EnemyRetreatPlan retreat, in EnemyContextRatings ratings,
            float hostileEconomyPressure, int teamHeldZones, IEntity assaultTarget, Vector3? huntPoint)
        {
            Vector3 origin = focus.Origin;
            string recoveryReason = retreat.WithdrawPoint.HasValue ? "Outmatched away from held ground; pull back to the gathering point." :
                retreat.RetreatAnchor.HasValue
                ? "Validated a nearby allied retreat anchor."
                : "No safe local retreat anchor.";
            IEntity blockingFacility = null;
            if (captureObjective?.BlockingFacilityId is long facilityId &&
                _entityLocator.TryGetEntity(facilityId, out IEntity facility) && !facility.Status.IsDestroyed)
            {
                blockingFacility = facility;
            }
            // X2: a zone force with a capture objective has no guard site, but ships with no task still need a point to
            // hold: the zone's staging point, else home. The decision still sees no guard site.
            if (!guardPosition.HasValue && AssignedZoneId != null)
            {
                int assignedArea = _capture.FindZoneArea(AssignedZoneId);
                guardPosition = assignedArea >= 0 ? _capture.GetStagingPoint(assignedArea, focus.Home) : focus.Home;
            }
            return new EnemyStrategicContext(
                snapshot: snapshot,
                ships: ownShips,
                captureTarget: captureObjective != null ? _routeSafety.RouteAroundHostileCenter(origin, captureObjective.Position) : origin,
                guardPosition: guardPosition,
                assaultCapitals: _assaultCapitals,
                enemyFleetTarget: enemyFleetTarget,
                enemyBaseTarget: focus.EnemyBaseTarget,
                ownBase: focus.OwnBase,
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
                retreatAnchor: retreat.RetreatAnchor,
                recoveryReason: recoveryReason + " " + _group.CaptureReason,
                stationPressure: _stationPressure,
                // Defense points stay out of ion storms: shields do not recover there.
                isDefensePointClear: (point, radius) => _navigation.IsPositionClear(point, radius, includeReservations: false) &&
                    !_routeSafety.IsInIonStorm(point),
                visibleAdvantage: ratings.VisibleAdvantage,
                unseenInvestment: ratings.UnseenInvestment,
                economyPressure: hostileEconomyPressure,
                heldShips: _faction.HeldShips,
                teamHeldZones: teamHeldZones)
            {
                RouteVia = _routeSafety.RouteVia,
                IsZoneForce = AssignedZoneId != null,
                WithdrawBlock = retreat.WithdrawBlock,
                RouteCheck = retreat.RouteCheck,
                LocalFocusQueue = _targets.LocalFocusQueue.Count == 0
                    ? Array.Empty<IEntity>() : new List<IEntity>(_targets.LocalFocusQueue),
                ZoneStrikecraftTarget = AssignedZoneId != null && captureObjective != null
                    ? FindZoneStrikecraft(captureObjective.Position) : null,
                AssaultTarget = assaultTarget,
                HuntPoint = huntPoint,
                AssaultGate = AssaultGate,
                LocalOrigin = LocalOriginSource,
                DefendedAsset = _baseThreat.DefendedAsset
            };
        }

        /// <summary>
        /// Zone macro for ships: the confidently known hostile squadron within <see cref="ZONE_STRIKECRAFT_RADIUS"/> of
        /// <paramref name="objective"/>, one whose target is a living team strikecraft first, else the nearest.
        /// </summary>
        private IEntity FindZoneStrikecraft(Vector3 objective)
        {
            IEntity best = null;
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
                    !_entityLocator.TryGetEntity(sighting.EntityId, out IEntity squadron) ||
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
        private void AddEscortingAirWing(ForceComposition force, IEntity carrier)
        {
            if (!carrier.TryGetFacade(out IHangarAirWingFacade airWing))
            {
                return;
            }

            for (int i = 0; i < airWing.LaunchedCount; i++)
            {
                if (!_entityLocator.TryGetEntity(airWing.GetLaunched(i).EntityId, out IEntity squadron) ||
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

        /// <summary>
        /// G9: summed live offense mark of <paramref name="ships"/> over the summed live defense mark of the known ships of
        /// <paramref name="focusEnemy"/>'s team; <see cref="CombatMatchup.MAX_ADVANTAGE"/> when none are known.
        /// </summary>
        private float RateStrengthMark(IReadOnlyList<IShipEntity> ships, PlayerId focusEnemy, float now)
        {
            float own = 0f;
            for (int i = 0; i < ships.Count; i++)
            {
                if (!_entityLocator.TryGetEntity(ships[i].EntityId, out IEntity ship) ||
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

        private List<IShipEntity> GetShips(PlayerId owner)
        {
            _group.OwnShips.Clear();
            foreach (IShipEntity ship in _shipService.Ships)
            {
                // Ships join the service before their entity is registered.
                if (ship.Owner == owner &&
                    _entityLocator.TryGetEntity(ship.EntityId, out IEntity entity) &&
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
            IReadOnlyList<IShipEntity> strikers = _cycle.StrikeCycleShips;
            if (strikers == null)
            {
                return false;
            }

            for (int i = 0; i < strikers.Count; i++)
            {
                if (strikers[i] == ship)
                {
                    return true;
                }
            }

            return false;
        }

        internal static float ClampAdvantage(float advantage) =>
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
    }
}
