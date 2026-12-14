using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using static EmpireAtWar.Battle.Navigation.FormationConversion;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Per-builder state the context pieces read: the group's ships and forces, the local fight forces, where the
    /// last build stood, the W63 reach scratch and the collections the context lends until the next build.
    /// </summary>
    internal sealed class EnemyGroupForces
    {
        private readonly PlayerSlot _owner;
        private readonly IPlayerRoster _playerRoster;
        private readonly ForceCompositionBuilder _forceBuilder;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly TeamAiPicture _teamPicture;
        private readonly HostileIntelModel _intel;
        private readonly EnemyNearbyForces _nearby;
        private readonly IReadOnlyList<IEnemyCaptureObjectiveSource> _captureSources;
        private readonly IVisionService _vision;
        private readonly HashSet<PlayerId> _livingAllies = new HashSet<PlayerId>();
        // ForceCompositionBuilder consumes these predicates synchronously.
        private readonly Predicate<IEntity> _includeReachableOwn;
        private readonly Predicate<HostileSighting> _includeReachableHostile;
        private readonly List<ForceComposition> _forcePool = new List<ForceComposition>();
        private int _usedForces;
        private Vector3 _reachArea;
        private bool _reachUnlimited;

        public EnemyGroupForces(PlayerSlot owner, IPlayerRoster playerRoster, ForceCompositionBuilder forceBuilder,
            AiWorldSnapshot worldSnapshot, TeamAiPicture teamPicture, HostileIntelModel intel, EnemyNearbyForces nearby,
            IReadOnlyList<IEnemyCaptureObjectiveSource> captureSources, IVisionService vision)
        {
            _captureSources = captureSources;
            _vision = vision;
            _owner = owner;
            _playerRoster = playerRoster;
            _forceBuilder = forceBuilder;
            _worldSnapshot = worldSnapshot;
            _teamPicture = teamPicture;
            _intel = intel;
            _nearby = nearby;
            AssessedForce = OwnForce;
            _includeReachableOwn = IncludeReachableOwn;
            _includeReachableHostile = IncludeReachableHostile;
        }

        internal List<IShipEntity> OwnShips { get; } = new List<IShipEntity>();
        internal HashSet<long> OwnShipIds { get; } = new HashSet<long>();
        /// <summary>The last build rated the given ships only, not every ship of the player.</summary>
        internal bool GroupScoped { get; set; }
        /// <summary><see cref="EnemyShipTaskGroup.Id"/> of the owning group, for telemetry rows (0 before one owns it).</summary>
        internal int GroupId { get; set; }
        internal ForceComposition OwnForce { get; } = new ForceComposition();
        /// <summary>Summed price of <see cref="OwnForce"/> at the last Build: the reference that turns credits into strength (W63).</summary>
        internal float OwnForceValue { get; set; }
        internal ForceComposition OwnTeamForce { get; } = new ForceComposition();
        internal ForceComposition FocusTeamForce { get; } = new ForceComposition();
        internal ForceComposition LocalThreatForce { get; } = new ForceComposition();
        internal ForceComposition LocalOwnForce { get; } = new ForceComposition();
        /// <summary>Zones are rated for the force that would go: the main force counts allied strike strength.</summary>
        internal ForceComposition AssessedForce { get; set; }
        internal float IonRiskWeight { get; set; } = 1f;
        /// <summary>Shields ÷ (hull + shields) of the group's ships now: how much it relies on shields.</summary>
        internal float ShieldShare { get; set; }
        internal Vector3 Home { get; set; }
        internal Vector3 StrategicCenter { get; set; }
        /// <summary>Task groups share the commander's fleet-wide decision to leave the forward station.</summary>
        internal bool PreferStrategicObjectives { get; set; }
        // Hit-and-run queries read the last build: where its local fight was rated and which station it defends.
        internal Vector3 LocalOrigin { get; set; }
        internal IEntity BuiltOwnBase { get; set; }

        // Set by the executor through the builder.
        internal string AssignedZoneId { get; set; }
        internal bool IsReserve { get; set; }
        internal IReadOnlyList<IShipEntity> CommittedBody { get; set; }
        internal Vector3? MainBodyPoint { get; set; }

        // W63 reach rating: what can be at the rated area within EnemyFleetRating.REACH_WINDOW_SECONDS.
        internal ForceComposition ReachOwnForce { get; } = new ForceComposition();
        internal ForceComposition ReachHostileForce { get; } = new ForceComposition();
        internal ForceComposition RatedOwnForce { get; } = new ForceComposition();
        internal ForceComposition RatedHostileForce { get; } = new ForceComposition();
        internal HashSet<long> ReachExcluded { get; } = new HashSet<long>();
        internal float OwnCredits { get; set; }
        internal float HostileIncomeCredits { get; set; }
        /// <summary>This player's share of the team income, from the last <see cref="GetHostileEconomyPressure"/>.</summary>
        internal float OwnIncome { get; private set; }
        /// <summary>This player's share of the focus enemy team's estimated income; 0 with no focus enemy.</summary>
        internal float HostileIncome { get; private set; }

        /// <summary>Why the capture objective was chosen or dropped; capture selection and route safety append to it.</summary>
        internal string CaptureReason { get; set; }

        // Lent by the context until the next Build.
        internal Dictionary<IShipEntity, IEntity> Receivers { get; } = new Dictionary<IShipEntity, IEntity>();
        internal Dictionary<IShipEntity, ForceComposition> ShipForces { get; } =
            new Dictionary<IShipEntity, ForceComposition>();
        internal Dictionary<IEntity, ForceComposition> TargetForces { get; } =
            new Dictionary<IEntity, ForceComposition>();

        internal void AppendCaptureReason(string reason)
        {
            if (CaptureReason.Length < 512)
            {
                CaptureReason += " " + reason;
            }
        }

        /// <summary>Clears the lent collections and returns every pooled force for reuse.</summary>
        internal void ResetLent()
        {
            Receivers.Clear();
            ShipForces.Clear();
            TargetForces.Clear();
            _usedForces = 0;
        }

        internal ForceComposition NextForce()
        {
            if (_usedForces == _forcePool.Count)
            {
                _forcePool.Add(new ForceComposition());
            }

            return _forcePool[_usedForces++];
        }

        internal void AddTargetForce(IEntity target, float now)
        {
            if (target == null || TargetForces.ContainsKey(target))
            {
                return;
            }

            Vector3 center = target.GetFacade<IEntityTransformFacade>().Transform.position;
            ForceComposition force = NextForce();
            _forceBuilder.BuildKnown(force, _intel, now, sighting =>
                sighting.EntityId != target.Id && _playerRoster.IsHostile(_owner.Id, sighting.Owner) &&
                EnemyZoneGeometry.PlanarDistance(center, ToVector(sighting.Position)) <= EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS);
            if (target.IsUnit())
            {
                _forceBuilder.AddUnit(force, target);
            }
            // W62: an assaulted station fights back with its own weapons; its hull is rated as the target itself.
            else if (target.IsPlayerBase())
            {
                _forceBuilder.AddStationWeapons(force, target);
            }

            TargetForces.Add(target, force);
        }

        /// <summary>
        /// W63 rating at <paramref name="area"/> on the fleet-advantage scale: see
        /// <see cref="EnemyStrategicContextBuilder.RateReachAt"/>.
        /// </summary>
        internal float RateReachAt(ForceComposition own, float ownValue, Vector3 area, bool withStructures)
        {
            CollectReach(own, area, false);
            if (withStructures)
            {
                EnemyStructureScan.AddAlliedArmedStructures(ReachOwnForce, _worldSnapshot, _playerRoster,
                    _forceBuilder, _owner.Id, area, EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS);
                _nearby.AddTeamStations(ReachOwnForce, area, EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS);
            }
            return EnemyFleetRating.Rate(ReachOwnForce, ReachHostileForce, own, ownValue, OwnCredits,
                HostileIncomeCredits, RatedOwnForce, RatedHostileForce);
        }

        /// <summary>
        /// Assault rating at a hostile base: <see cref="RateReachAt"/> with the team's structures, plus the base's own
        /// defense on the hostile side (the standing station, seen or not (H2), known armed platforms and the repairers
        /// covering it). Without them a
        /// capped fleet rated 2–6 at a level-5 station whose fight it lost at 0.55–1.2 (verification battles 2026-12-05):
        /// it assaulted, lost and never damaged the station. Fleets, credits turned into ships within the reach window
        /// and income count on both sides as in every reach rating; the difficulty's attack ratio judges the result.
        /// </summary>
        internal float RateAssaultAt(ForceComposition own, float ownValue, Vector3 area, bool withOwnFleet,
            float heldShipCredits)
        {
            const float RADIUS = EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS;
            CollectReach(own, area, false);
            AssaultJoinShips = withOwnFleet ? AddOwnFleetBeyondReach(area) : 0;
            EnemyStructureScan.AddAlliedArmedStructures(ReachOwnForce, _worldSnapshot, _playerRoster, _forceBuilder,
                _owner.Id, area, RADIUS);
            _nearby.AddTeamStations(ReachOwnForce, area, RADIUS);
            AddHostileBaseDefense(area, byStationReach: false);
            return EnemyFleetRating.Rate(ReachOwnForce, ReachHostileForce, own, ownValue, OwnCredits + heldShipCredits,
                HostileIncomeCredits, RatedOwnForce, RatedHostileForce);
        }

        /// <summary>Own units outside the group that the last assault rating counted as joining it (F1, telemetry).</summary>
        internal int AssaultJoinShips { get; private set; }

        /// <summary>
        /// F1 (battle 20261214_190313): the assault recalls the player's zone and capture forces, so they count wherever
        /// they are. Adds the player's own units that <see cref="CollectReach"/> left out (beyond the reach window) and
        /// returns how many.
        /// </summary>
        private int AddOwnFleetBeyondReach(Vector3 area)
        {
            int added = 0;
            IReadOnlyList<AiWorldSnapshot.Entry> owned = _worldSnapshot.GetOwnedUnits(_owner.Id);
            for (int i = 0; i < owned.Count; i++)
            {
                AiWorldSnapshot.Entry entry = owned[i];
                if (!entry.IsUnit || entry.Entity.Status.IsDestroyed || ReachExcluded.Contains(entry.Id))
                {
                    continue;
                }
                UnitCombatProfile profile = _forceBuilder.GetProfile(entry.UnitTypeId);
                if (CombatMatchup.CanReach(EnemyZoneGeometry.PlanarDistance(entry.Position, area),
                        EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS, profile.Speed,
                        EnemyFleetRating.REACH_WINDOW_SECONDS))
                {
                    continue;
                }
                ReachOwnForce.Add(profile, entry.Hull, entry.Shields, entry.OffenseScale,
                    UnitCombatScaling.GetShieldRegen(profile, entry.Entity.Health()));
                added++;
            }
            return added;
        }

        /// <summary>
        /// G4: intercept rating against an armada. Fleets as in <see cref="RateReachAt"/> at <paramref name="area"/>
        /// without structures; the hostile side adds the base defense within
        /// <see cref="EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS"/> of <paramref name="fight"/>, where the
        /// intercept fights, and (H3) every station whose guns reach <paramref name="fight"/>. Own platforms and stations
        /// stay out: away from them the ships must win alone. Battle 20261210_134157: intercepts into a hostile base
        /// rated 1.36–5.41 on ships alone while the local fight there rated 0.42–0.60; 56 of 111 ships lost. Battles
        /// 20261210_165856/_171153: 9–10 of 12–14 intercept points lay 1,002–1,488 from a station, beyond the fixed
        /// radius but inside a level-5 station's reach.
        /// </summary>
        internal float RateInterceptAt(ForceComposition own, float ownValue, Vector3 area, Vector3 fight)
        {
            CollectReach(own, area, false);
            AddHostileBaseDefense(fight, byStationReach: true);
            return EnemyFleetRating.Rate(ReachOwnForce, ReachHostileForce, own, ownValue, OwnCredits,
                HostileIncomeCredits, RatedOwnForce, RatedHostileForce);
        }

        /// <summary>
        /// A hostile base's own defense at <paramref name="area"/> into <see cref="ReachHostileForce"/>: known armed
        /// platforms and every standing hostile station (H2: seen or not) within
        /// <see cref="EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS"/>, or (H3, <paramref name="byStationReach"/>)
        /// within the station's own reach where that is larger, and the known repairers covering it.
        /// </summary>
        private void AddHostileBaseDefense(Vector3 area, bool byStationReach)
        {
            const float RADIUS = EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS;
            EnemyStructureScan.AddArmedStructures(ReachHostileForce, _worldSnapshot, _playerRoster, _vision,
                _forceBuilder, _intel, _owner.Id, area, RADIUS);
            _nearby.AddStandingHostileBases(ReachHostileForce, area, RADIUS, byStationReach);
            EnemyStructureScan.AddHostileRepairSources(ReachHostileForce, _worldSnapshot, _playerRoster, _vision, _intel,
                _owner.Id, area);
        }

        /// <summary>
        /// W63: fills <see cref="ReachOwnForce"/> with <paramref name="group"/> and the team's other units that reach
        /// <paramref name="area"/> (within <see cref="EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS"/>) in the
        /// reach window, and <see cref="ReachHostileForce"/> with the known hostile units that reach it. Stations and
        /// platforms never move: they are no fleet. <see cref="ReachExcluded"/> holds the group's own ids. Unlimited:
        /// everything counts.
        /// </summary>
        internal void CollectReach(ForceComposition group, Vector3 area, bool unlimited)
        {
            _reachArea = area;
            _reachUnlimited = unlimited;
            ReachOwnForce.CopyFrom(group);
            _forceBuilder.AddReachable(ReachOwnForce, _includeReachableOwn, area,
                unlimited ? float.PositiveInfinity : EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS,
                EnemyFleetRating.REACH_WINDOW_SECONDS);
            _teamPicture.BuildKnownFromConfident(ReachHostileForce, _includeReachableHostile);
        }

        /// <summary>
        /// Credits each side turns into ships within the reach window (W63 addendum): own bank and income limited by the
        /// free unit capacity; hostile income only (bank and capacity unknown), after the same build delay.
        /// </summary>
        internal void UpdateReinforcementCredits(EnemyReinforcementBudget budget)
        {
            OwnCredits = budget.CreditsWithin(OwnIncome, EnemyFleetRating.REACH_WINDOW_SECONDS);
            HostileIncomeCredits = new EnemyReinforcementBudget(0f, float.PositiveInfinity, budget.ReadySeconds)
                .CreditsWithin(HostileIncome, EnemyFleetRating.REACH_WINDOW_SECONDS);
        }

        /// <summary>
        /// Hostile over team income (clamped 1–2; telemetry only since W63). Sets the per-player income shares of both
        /// sides that the reach rating turns into reinforcements.
        /// </summary>
        internal float GetHostileEconomyPressure(PlayerId enemy)
        {
            // Base income provides a floor before the first mines are scouted.
            const float BASE_INCOME_ESTIMATE = 15f;
            const float UNDEVELOPED_MINE_VALUE = 2f;
            float alliedIncome = BASE_INCOME_ESTIMATE;
            foreach (AiWorldSnapshot.Entry structure in _worldSnapshot.RaidStructures)
            {
                if (structure.IsMiningFacility && _playerRoster.IsAllied(_owner.Id, structure.Owner) &&
                    !structure.Entity.Status.IsDestroyed)
                {
                    alliedIncome += structure.Entity.GetFacade<IMiningFacilityFacade>().GrossIncome;
                }
            }

            int livingAllies = Mathf.Max(1, CountLivingAlliedPlayers());
            OwnIncome = alliedIncome / livingAllies;
            HostileIncome = 0f;
            if (enemy.IsNone)
            {
                return 1f;
            }

            float hostileIncome = BASE_INCOME_ESTIMATE;
            foreach (HostileSighting mine in _intel.Mines)
            {
                if (_playerRoster.IsAllied(enemy, mine.Owner))
                {
                    hostileIncome += mine.Income;
                }
            }

            foreach (IEnemyCaptureObjectiveSource source in _captureSources)
            {
                if (source is not EnemySiteObjectives sites)
                {
                    continue;
                }

                var claims = sites.CountKnownMineClaims(enemy, _vision);
                alliedIncome += claims.Allied * UNDEVELOPED_MINE_VALUE;
                hostileIncome += claims.Hostile * UNDEVELOPED_MINE_VALUE;
            }

            // Each allied AI faces its share of the enemy team's unseen fleet; the pressure ratio stays team-wide.
            OwnIncome = alliedIncome / livingAllies;
            HostileIncome = hostileIncome / livingAllies;
            return Mathf.Clamp(hostileIncome / alliedIncome, 1f, 2f);
        }

        private int CountLivingAlliedPlayers()
        {
            _livingAllies.Clear();
            foreach (AiWorldSnapshot.Entry station in _worldSnapshot.Bases)
            {
                if (_playerRoster.IsAllied(_owner.Id, station.Owner) && !station.Entity.Status.IsDestroyed)
                {
                    _livingAllies.Add(station.Owner);
                }
            }

            return _livingAllies.Count;
        }

        private bool IncludeReachableOwn(IEntity entity) =>
            _playerRoster.IsAllied(_owner.Id, entity.Owner) && !ReachExcluded.Contains(entity.Id);

        private bool IncludeReachableHostile(HostileSighting sighting)
        {
            if (!_playerRoster.IsHostile(_owner.Id, sighting.Owner))
            {
                return false;
            }

            if (_reachUnlimited)
            {
                return true;
            }

            return CombatMatchup.CanReach(EnemyZoneGeometry.PlanarDistance(ToVector(sighting.Position), _reachArea),
                EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS, _forceBuilder.GetProfile(sighting.UnitTypeId).Speed,
                EnemyFleetRating.REACH_WINDOW_SECONDS);
        }

    }
}
