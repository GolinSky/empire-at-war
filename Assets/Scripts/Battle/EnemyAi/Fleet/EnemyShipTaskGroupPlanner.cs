using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Owns ship membership. A new ship joins the reserve and gets a zone in the same decision cycle:
    /// <see cref="EnemyZoneAllocator"/> sends forces from the pool to zones, one group per zone, sized to beat its
    /// defenders, and leaves no ship waiting. When nothing can be beaten the pool attacks the weakest outer zone; a
    /// force that retreats from it switches to another outer zone and reinforcements gather there.
    /// </summary>
    public sealed class EnemyShipTaskGroupPlanner
    {
        /// <summary>After an own station is lost no new force leaves this long: ships gather at home in waves.</summary>
        public const float TURTLE_SECONDS = 180f;

        private readonly EnemyStrategicContextBuilder _contextBuilder;
        private readonly IUnitOrderService _orders;
        private readonly IFocusFireSlots _focusFire;
        private readonly EnemyHitAndRunTuning _hitAndRun;
        private readonly List<EnemyShipTaskGroup> _groups = new List<EnemyShipTaskGroup>();
        private readonly List<EnemyShipTaskGroup> _zoneGroups = new List<EnemyShipTaskGroup>();
        private readonly HashSet<IShipEntity> _members = new HashSet<IShipEntity>();
        private readonly EnemyShipTaskGroup _reserve;
        private readonly EnemyStrategicContextBuilder _pool;
        private readonly EnemyZoneAllocator _allocator = new EnemyZoneAllocator();
        private readonly EnemyAllocationPool _allocationPool;
        private readonly EnemyZoneAssignment _assignment = new EnemyZoneAssignment();
        private readonly List<string> _zoneReservations = new List<string>();
        private readonly EnemyZoneBlocks _blocks;
        private readonly EnemyGatherPointPicker _gather;
        private readonly EnemyFlagship _flagship;
        // W49: a zone group emptied for a cycle keeps its builder, decision model and executor memory for its zone.
        private readonly Dictionary<string, EnemyShipTaskGroup> _idleZoneGroups = new Dictionary<string, EnemyShipTaskGroup>();
        private readonly EnemyFallbackRoles _fallback;
        private readonly EnemyZoneScoutGate _scoutGate = new EnemyZoneScoutGate();
        // J1: the station's detachment while the defense holds; null until the defense first held.
        private EnemyShipTaskGroup _homeGuard;
        private int _lastGroupId;
        private bool _reserveTurtle;
        // Why the last allocation sent every zone force home (zoneAlloc telemetry); "none" when the allocator decided.
        private string _recall = "none";
        private readonly EnemyZoneAllocationRecorder _recorder;
        /// <summary>P1d (user 2026-12-05): a hostile station below this hull share keeps its siege.</summary>
        private const float SIEGE_COMMITTED_HULL = 0.5f;
        /// <summary>Money at or above which zone forces keep only what they need (user 2026-12-07: buy ships instead).</summary>
        public const float RICH_BANK = 20000f;
        /// <summary>Below this money a station about to fall still sends ships to empty zones.</summary>
        public const float SIEGE_RAID_BANK = 2000f;

        public IReadOnlyList<EnemyShipTaskGroup> Groups => _groups;

        /// <param name="fleetEmergency">The fleet dies fast: the main force neither gathers on nor waits for its flagship.</param>
        public EnemyGroupRole GetRole(EnemyShipTaskGroup group, bool fleetEmergency) =>
            group == _reserve
                ? new EnemyGroupRole(_reserveTurtle, _fallback.IsReserveLastStand, fleetEmergency ? null : Flagship)
                : default;
        /// <summary>Where the reserve gathers; new ships are sent here. Null before the first allocation.</summary>
        public Vector3? GatherPoint { get; private set; }
        /// <summary>
        /// Center of the zone new ships are needed at most (<see cref="EnemyZoneAllocator.DeployZone"/>); they arrive at
        /// the held relay or station nearest it. Null before the first allocation or when no zone needs ships.
        /// </summary>
        public Vector3? DeploymentPoint { get; private set; }
        /// <summary>Outer zones ships may take this cycle; production sizes capture wings from it.</summary>
        public int EligibleExpansionZoneCount { get; private set; }
        /// <summary>W48: the weak fleet gathers at one team station; every force is recalled and new ships land there.</summary>
        public bool IsLastStand => _fallback.IsLastStand;
        /// <summary>W48: where the last stand gathers; null outside a last stand or with no living team station.</summary>
        public Vector3? LastStandPoint => _fallback.LastStandPoint;
        /// <summary>Turtle after a station loss and the W48 last stand.</summary>
        internal EnemyFallbackRoles Fallback => _fallback;
        /// <summary>A zone this AI holds has hostiles in it (last allocation): production buys now, not saving.</summary>
        public bool HoldsZoneUnderAttack { get; private set; }
        /// <summary>W68: center of a zone a force waits to attack until a scout has seen its defenders; null when none.</summary>
        public Vector3? ScoutTarget { get; private set; }
        /// <summary>
        /// W68: <see cref="DeploymentPoint"/> when its zone is rated (<see cref="EnemyZoneScoutGate.IsRated"/>) and still
        /// to be taken: finished ships land there as one planned wave. Null otherwise and during the opening.
        /// </summary>
        public Vector3? PlannedWaveTarget { get; private set; }
        /// <summary>
        /// P4: the main force's flagship, a landed hero ship (<see cref="EnemyFlagship"/>); null without one. Set by
        /// <see cref="Reconcile"/>.
        /// </summary>
        public IShipEntity Flagship { get; private set; }
        /// <summary>J1: the home guard's ships; empty before the defense first held.</summary>
        private IReadOnlyList<IShipEntity> HomeGuardShips =>
            _homeGuard == null ? Array.Empty<IShipEntity>() : _homeGuard.Ships;

        public EnemyShipTaskGroupPlanner(EnemyStrategicContextBuilder contextBuilder,
            EnemyStrategicDecisionModel decisionModel, EnemyTaskForceExecutor executor,
            IUnitOrderService orders, IFocusFireSlots focusFire, EnemyHitAndRunTuning hitAndRun,
            IEnemyHeroShips heroShips)
        {
            _flagship = contextBuilder.CreateFlagship(heroShips);
            _focusFire = focusFire;
            _hitAndRun = hitAndRun;
            _contextBuilder = contextBuilder;
            _contextBuilder.IsReserve = true;
            _orders = orders;
            _reserve = new EnemyShipTaskGroup(++_lastGroupId, contextBuilder, decisionModel, executor,
                new EnemyStrikeCycleAssessor(contextBuilder.StrikeSituation, focusFire, hitAndRun), isMainForce: true);
            _pool = contextBuilder.CreateGroupBuilder();
            _recorder = new EnemyZoneAllocationRecorder(_pool, contextBuilder);
            _allocationPool = new EnemyAllocationPool(_pool);
            _blocks = new EnemyZoneBlocks(_recorder, zoneId => FindZoneGroup(zoneId) != null);
            _gather = contextBuilder.CreateGatherPointPicker();
            _fallback = new EnemyFallbackRoles(contextBuilder, _gather);
            _groups.Add(_reserve);
        }

        public void Reconcile(IReadOnlyList<IShipEntity> ships, bool stationPressure = false)
        {
            _members.Clear();
            foreach (IShipEntity ship in ships)
            {
                _members.Add(ship);
            }

            _reserve.Ships.RemoveAll(ship => !_members.Contains(ship));
            if (_homeGuard != null)
            {
                _homeGuard.Ships.RemoveAll(ship => !_members.Contains(ship));
            }

            foreach (EnemyShipTaskGroup group in _zoneGroups)
            {
                group.Ships.RemoveAll(ship => !_members.Contains(ship));
                ReturnFlagships(group);
                // A station about to fall recalls every force.
                if (!stationPressure || !_contextBuilder.StationCritical)
                {
                    continue;
                }

                _reserve.Ships.AddRange(group.Ships);
                group.Ships.Clear();
            }
            ParkEmptyZoneGroups();

            _members.Clear();
            foreach (IShipEntity ship in _reserve.Ships)
            {
                _members.Add(ship);
            }

            foreach (IShipEntity ship in HomeGuardShips)
            {
                _members.Add(ship);
            }

            foreach (EnemyShipTaskGroup group in _zoneGroups)
            {
                foreach (IShipEntity ship in group.Ships)
                {
                    _members.Add(ship);
                }
            }
            // New ships join the reserve and gather with it; none flies to a fight alone.
            foreach (IShipEntity ship in ships)
            {
                if (!_members.Contains(ship))
                {
                    _reserve.Ships.Add(ship);
                }
            }
            Flagship = _flagship.Find(_reserve.Ships);
            UpdateHomeGuard();
            // A zone force's strike group may pull back to the main fleet body.
            Vector3? mainBody = _reserve.Ships.Count > 0 ? GetCenter(_reserve.Ships) : (Vector3?)null;
            foreach (EnemyShipTaskGroup group in _zoneGroups)
            {
                group.ContextBuilder.MainBodyPoint = mainBody;
            }

            RebuildGroups();
        }

        /// <summary>
        /// J1 (battle 20261211_095512: the whole fleet sat in DefendBase for ~20 min at a median defense advantage of
        /// 6.24 while the station bled to death): while the station's defense holds
        /// (<see cref="EnemyStationPressureTracker.DefenseHolds"/>) the home guard keeps
        /// <see cref="EnemyDefendBaseState.DetachmentShips"/> of the main force and guard, and the main force strikes
        /// back under the normal rules. Membership is stable: the guard only grows while the defense holds (losses or a
        /// lower advantage add the main-force ships nearest the station, never the flagship; a higher advantage releases
        /// nobody). The whole guard rejoins the main force in the cycle the defense stops holding, a turtle or last stand
        /// starts, or the detachment would be every home ship.
        /// </summary>
        private void UpdateHomeGuard()
        {
            EnemyStationPressureTracker pressure = _contextBuilder.StationPressure;
            int homeShips = _reserve.Ships.Count + HomeGuardShips.Count;
            int target = EnemyDefendBaseState.DetachmentShips(homeShips, pressure.DefenseAdvantage);
            if (!pressure.DefenseHolds || _reserveTurtle || IsLastStand || target >= homeShips)
            {
                DissolveHomeGuard(pressure);
                return;
            }

            _homeGuard ??= CreateHomeGuard();
            if (_homeGuard.Ships.Count < target)
            {
                Vector3 station = _pool.HomeFinder.GetHome(GetCenter(_reserve.Ships));
                while (_homeGuard.Ships.Count < target)
                {
                    int nearest = FindNearestNonFlagship(_reserve.Ships, station);
                    if (nearest < 0)
                    {
                        break;
                    }

                    _homeGuard.Ships.Add(_reserve.Ships[nearest]);
                    _reserve.Ships.RemoveAt(nearest);
                }
            }

            pressure.NoteHomeGuard(_homeGuard.Ships.Count, _homeGuard.Ships.Count > 0 ? _reserve.Ships.Count : 0);
        }

        /// <summary>J1: every home guard ship rejoins the main force, which defends the station as before.</summary>
        private void DissolveHomeGuard(EnemyStationPressureTracker pressure)
        {
            if (_homeGuard != null)
            {
                _reserve.Ships.AddRange(_homeGuard.Ships);
                _homeGuard.Ships.Clear();
            }

            pressure.NoteHomeGuard(0, 0);
        }

        /// <summary>J1: the home guard, built the first time the defense holds and kept for the battle.</summary>
        private EnemyShipTaskGroup CreateHomeGuard()
        {
            EnemyStrategicContextBuilder builder = _contextBuilder.CreateGroupBuilder();
            builder.IsHomeGuard = true;
            return new EnemyShipTaskGroup(++_lastGroupId, builder, new EnemyStrategicDecisionModel(),
                new EnemyTaskForceExecutor(_orders, _focusFire),
                new EnemyStrikeCycleAssessor(builder.StrikeSituation, _focusFire, _hitAndRun));
        }

        /// <summary>Index of the ship nearest <paramref name="station"/> that is not the flagship; -1 when none.</summary>
        private int FindNearestNonFlagship(List<IShipEntity> ships, Vector3 station)
        {
            int nearest = -1;
            float best = float.MaxValue;
            for (int i = 0; i < ships.Count; i++)
            {
                if (_flagship.IsFlagship(ships[i]))
                {
                    continue;
                }

                float distance = EnemyZoneGeometry.PlanarDistance(ships[i].WorldPosition, station);
                if (distance < best)
                {
                    best = distance;
                    nearest = i;
                }
            }

            return nearest;
        }

        /// <summary>P4: a flagship in a zone force (one landed before the rule, or restored) rejoins the main force.</summary>
        private void ReturnFlagships(EnemyShipTaskGroup group)
        {
            for (int i = group.Ships.Count - 1; i >= 0; i--)
            {
                IShipEntity ship = group.Ships[i];
                if (_flagship.IsFlagship(ship))
                {
                    group.Ships.RemoveAt(i);
                    _reserve.Ships.Add(ship);
                }
            }
        }

        /// <summary>
        /// Sends forces from the pool to zones for the next decision cycle. Under station pressure no new force is
        /// sent: forces already out keep their zones or return, and the reserve defends.
        /// </summary>
        public void Allocate(IReadOnlyList<IShipEntity> ships, ISet<string> reservedObjectives, bool stationPressure,
            float now = 0f)
        {
            // New forces pause only while the station is about to fall, or for a while after one was lost.
            stationPressure &= _contextBuilder.StationCritical;
            bool turtle = _fallback.NoteStationLoss(now);
            bool lastStand = _fallback.NoteLastStand(ships, _groups, turtle, now);
            if (LastStandPoint.HasValue)
            {
                GatherPoint = LastStandPoint;
            }

            bool opening = !_contextBuilder.Capture.HoldsOuterZone();
            ScoutTarget = null;
            PlannedWaveTarget = null;
            _blocks.NoteRetreats(_zoneGroups, now);
            _blocks.Prune(now);
            if (_allocationPool.Collect(ships, _reserve, _flagship, HomeGuardShips))
            {
                Vector3 home = _pool.HomeFinder.GetHome(_allocationPool.Ships[0].WorldPosition);
                IReadOnlyList<EnemyZoneObjective> zones = _pool.PoolZones.CollectPoolZones(home, _allocationPool.GetSpeed(),
                    _allocationPool.GetCenter());
                for (int zone = 0; zone < zones.Count; zone++)
                {
                    if (_pool.PoolZones.IsPoolZoneVisible(zone))
                    {
                        _scoutGate.NoteSeen(zones[zone].Id, now);
                    }
                }

                _blocks.NoteStalledSieges(_zoneGroups, zones, _allocationPool, now);
                NoteCurrentZones(zones);
                bool behind = _pool.TeamZones.IsBehindOnZones();
                RunAllocator(zones, behind, out bool press);
                OverrideAllocator(zones, home, press, stationPressure, turtle, lastStand, opening, now);
                MoveShips(zones);
                ParkEmptyZoneGroups();
                SetZoneGuardPoints(zones, home);
                SetGatherAndDeployment(zones, home, turtle, lastStand, opening, now);
                _reserveTurtle = turtle;
                CountExpansionZones(zones);
                _recorder.Allocation(zones, behind, _allocationPool.Ships.Count, _reserve.Ships.Count, _allocator.GatherZone,
                    _contextBuilder.ReserveStagingPoint ?? home, IsLastStand, ScoutTarget, PlannedWaveTarget.HasValue,
                    _recall, _assignment.Target, _allocator, _blocks.ZoneIds);
                _recorder.ZoneDefense(zones, ships, _assignment.Target, _allocator, _reserve, now);
                HoldsZoneUnderAttack = false;
                for (int zone = 0; zone < zones.Count; zone++)
                {
                    if (zones[zone].IsHeldUnderAttack)
                    {
                        HoldsZoneUnderAttack = true;
                    }
                }

                RebuildGroups();
            }
            // Allied AIs see whole zones as taken, not only their individual sites.
            foreach (string reservation in _zoneReservations)
            {
                reservedObjectives.Add(reservation);
            }
        }

        /// <summary>Per pooled ship, the zone its force holds now.</summary>
        private void NoteCurrentZones(IReadOnlyList<EnemyZoneObjective> zones)
        {
            List<int> current = _assignment.Current;
            current.Clear();
            foreach (IShipEntity ship in _allocationPool.Ships)
            {
                EnemyShipTaskGroup group = FindZoneGroup(ship);
                // A retreating or stalled force is free again: the weak-phase loop sends it to another zone.
                current.Add(group == null || _blocks.ZoneIds.Contains(group.ContextBuilder.AssignedZoneId)
                    ? EnemyZoneAllocator.RESERVE : IndexOf(zones, group.ContextBuilder.AssignedZoneId));
            }
        }

        /// <summary>Sets the allocator's rules for this cycle and lets it pick a zone per pooled ship.</summary>
        /// <param name="press">S3 press situation, read once here and reused by the recall rules.</param>
        private void RunAllocator(IReadOnlyList<EnemyZoneObjective> zones, bool behind, out bool press)
        {
            _allocator.StrongEconomy = _pool.Capture.HasStrongEconomy();
            // S3: a fleet that can press the hostile station keeps only what each zone needs out there.
            press = _contextBuilder.PressSituation;
            // User 2026-12-07: a rich AI buys ships rather than spreads them: zone forces keep only what they need.
            bool rich = _contextBuilder.OwnBank >= RICH_BANK;
            // User 2026-12-07: a held center under attack is where the team fights: the other zone forces keep
            // only what they need and the rest joins the main force (battle 20261207_171735: 5 Rebel ships held
            // the center while zone forces sat at both outer zones).
            _allocator.LeanZones = _contextBuilder.LateGameSituation || press || rich || IsCenterUnderAttack(zones);
            _allocator.BlockedZoneIds = _blocks.ZoneIds;
            _allocator.WeakTarget = _allocationPool.SelectWeakTarget(zones, _blocks.ZoneIds);
            _allocator.Allocate(zones, _allocationPool.Forces, _assignment.Current, _allocationPool.Distance, behind,
                _assignment.Target);
        }

        /// <summary>
        /// The rules that override the allocator's pick, in order: end-game strike, allied station, station pressure,
        /// committed siege, then turtle / last stand (everyone home) or the W47 zone plans and W68 scouting.
        /// </summary>
        private void OverrideAllocator(IReadOnlyList<EnemyZoneObjective> zones, Vector3 home, bool press,
            bool stationPressure, bool turtle, bool lastStand, bool opening, float now)
        {
            _recall = "none";
            // S4: in the end game the whole fleet strikes: every zone force returns to the main force. Only while
            // that strike runs: 2026-11-27 the main force could not assault, sat at the center, and every relay was
            // left with 0 ships and never retaken.
            if (press && _contextBuilder.EndGameSituation &&
                _reserve.Decision.State is EnemyStrategicState.AssaultBase or EnemyStrategicState.HuntFleet)
            {
                _recall = "endGameStrike";
                _assignment.RecallAll();
            }
            // F1 (battle 20261214_190313): the assault is rated on the whole fleet, so every zone force that does not
            // hold a zone under attack joins it; the 3–9 ship main group alone never damaged a station.
            else if (_reserve.Decision.State == EnemyStrategicState.AssaultBase)
            {
                _recall = "assault";
                _assignment.RecallUnlessHeldUnderAttack(zones);
            }
            // 2026-11-29 F3: an allied station under pressure gets the whole fleet: every zone force that does not
            // hold a zone under attack joins the answering main force (6 of 17 ships answered, the station fell).
            if (!_reserve.AllyDefenseRequester.IsNone)
            {
                _recall = "allyDefense";
                _assignment.RecallUnlessHeldUnderAttack(zones);
            }
            if (stationPressure)
            {
                // User 2026-12-07: a broke AI under siege still sends a few ships to take empty or lightly held
                // zones (income it cannot buy, a diversion); a station with money keeps every ship at home. J1
                // (battle 20261211_095512: ~20 min at home at defense advantage 6.24, station lost anyway): that holds
                // only while the defense does not hold; while it holds the home guard keeps the detachment and the
                // released main force is pooled and allocated as usual (UpdateHomeGuard).
                _assignment.HoldMoves(zones, siegeRaid: _contextBuilder.OwnBank < SIEGE_RAID_BANK);
            }
            // P1d (user 2026-12-05): a siege that has the hostile station below half hull, or still wins, goes on;
            // a zone under attack gets new ships and zone forces, never the sieging main force.
            if (IsSiegeCommitted())
            {
                _recall = "siege";
                _assignment.KeepReserveShipsHome(_reserve, _allocationPool.Ships);
            }
            // A lost station or a last stand: every force comes home and the fleet gathers before it moves again.
            if (turtle || lastStand)
            {
                _recall = turtle ? "turtle" : "lastStand";
                _assignment.RecallAll();
                _pool.ZoneStrike.ClearRequest();
            }
            else
            {
                _assignment.ApplyZonePlans(zones, home, opening, _allocator, _pool);
                if (!opening && !stationPressure)
                {
                    ScoutTarget = _assignment.ScoutBeforeCommit(zones, _scoutGate, _allocationPool.Ships, _pool, now);
                }
            }
        }

        /// <summary>Moves every pooled ship into the group of its assigned zone, or the reserve.</summary>
        private void MoveShips(IReadOnlyList<EnemyZoneObjective> zones)
        {
            List<IShipEntity> poolShips = _allocationPool.Ships;
            List<int> assignment = _assignment.Target;
            for (int i = 0; i < poolShips.Count; i++)
            {
                IShipEntity ship = poolShips[i];
                EnemyShipTaskGroup target = assignment[i] == EnemyZoneAllocator.RESERVE
                    ? _reserve : GetOrCreateZoneGroup(zones[assignment[i]].Id);
                if (target.Ships.Contains(ship))
                {
                    continue;
                }

                _reserve.Ships.Remove(ship);
                foreach (EnemyShipTaskGroup group in _zoneGroups)
                {
                    group.Ships.Remove(ship);
                }

                target.Ships.Add(ship);
            }
        }

        /// <summary>
        /// Where the reserve gathers (<see cref="GatherPoint"/>, the reserve staging point) and where new ships land
        /// (<see cref="DeploymentPoint"/>, <see cref="PlannedWaveTarget"/>).
        /// </summary>
        private void SetGatherAndDeployment(IReadOnlyList<EnemyZoneObjective> zones, Vector3 home, bool turtle,
            bool lastStand, bool opening, float now)
        {
            // Weak phase: reinforcements gather near the zone the pool attacks, through the same commitment
            // (review 2026-12-06: the override skipped it).
            int gather = SelectGatherZone(zones,
                _allocator.GatherZone == EnemyZoneAllocator.RESERVE && _assignment.Target.Contains(_allocator.WeakTarget)
                    ? _allocator.WeakTarget : _allocator.GatherZone, now);
            _contextBuilder.ReserveStagingPoint = gather == EnemyZoneAllocator.RESERVE || turtle || lastStand
                ? (Vector3?)null : _pool.Capture.GetStagingPoint(gather, home);
            GatherPoint = LastStandPoint ?? _contextBuilder.ReserveStagingPoint ?? _pool.GetIdleGatherPoint(home);
            _gather.NoteSwitch(LastStandPoint.HasValue ? "lastStand" : _contextBuilder.ReserveStagingPoint.HasValue
                ? "zone:" + zones[gather].Id : "home", lastStand ? "invalid:lastStand" : turtle ? "invalid:stationLost" :
                // The commitment's own cause (served, held, ...); the row hard-coded "better" before.
                _gather.LastCause ?? "better", now);
            int deploy = turtle || lastStand ? EnemyZoneAllocator.RESERVE : _allocator.DeployZone;
            DeploymentPoint = deploy == EnemyZoneAllocator.RESERVE ? (Vector3?)null : _pool.PoolZones.GetPoolZoneCenter(deploy);
            // W68: a rated zone still to be taken gets its reinforcements as one wave dropped beside it.
            if (!opening && deploy != EnemyZoneAllocator.RESERVE && !zones[deploy].IsHeld &&
                _scoutGate.IsRated(zones[deploy].Id, false, now))
            {
                PlannedWaveTarget = DeploymentPoint;
            }
        }

        /// <summary>Counts the outer zones ships may take and reserves every zone a force goes to for allied AIs.</summary>
        private void CountExpansionZones(IReadOnlyList<EnemyZoneObjective> zones)
        {
            EligibleExpansionZoneCount = 0;
            _zoneReservations.Clear();
            for (int zone = 0; zone < zones.Count; zone++)
            {
                ReinforcementZone presenter = _pool.PoolZones.GetPoolZone(zone);
                if (presenter == null)
                {
                    continue;
                }

                if (!presenter.IsMain && !zones[zone].IsDenied)
                {
                    EligibleExpansionZoneCount++;
                }

                if (_assignment.Target.Contains(zone))
                {
                    _zoneReservations.Add(_pool.PoolZones.GetExpansionReservationId(presenter));
                }
            }
        }

        private static bool IsCenterUnderAttack(IReadOnlyList<EnemyZoneObjective> zones)
        {
            for (int zone = 0; zone < zones.Count; zone++)
            {
                if (zones[zone].IsCenter && zones[zone].IsHeldUnderAttack)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// P1 (battle 145834: gather switched early 43/40/78 times per AI): the allocator's gather zone, the first zone
        /// it cannot fill this cycle, through <see cref="EnemyTargetCommitment"/>. The kept zone stays while it is
        /// still an unfilled, unheld, open zone; only then does the allocator's new pick take over.
        /// </summary>
        internal int SelectGatherZone(IReadOnlyList<EnemyZoneObjective> zones, int candidate, float now) =>
            _gather.SelectZone(zones, candidate, _blocks.ZoneIds, _assignment.Target, now);

        /// <summary>
        /// P1d: the main force assaults a hostile station that is below half its hull, or its assault gate still holds
        /// (it wins). Battle-log case: the AI nearly killed a station, then turned back to save a zone with money to spare.
        /// </summary>
        private bool IsSiegeCommitted()
        {
            EnemyStrategicContext context = _reserve.Context;
            if (context == null || _reserve.Decision.State != EnemyStrategicState.AssaultBase)
            {
                return false;
            }

            IEntity station = context.EnemyBaseTarget;
            if (station == null || station.Status.IsDestroyed)
            {
                return false;
            }

            return station.Health().HullPercentage < SIEGE_COMMITTED_HULL || context.Snapshot.CanAssaultBase;
        }

        internal static Vector3 GetCenter(IReadOnlyList<IShipEntity> ships)
        {
            if (ships.Count == 0)
            {
                return Vector3.zero;
            }

            Vector3 sum = Vector3.zero;
            foreach (IShipEntity ship in ships)
            {
                sum += ship.WorldPosition;
            }

            return sum / ships.Count;
        }

        /// <summary>
        /// W47: each zone force gets the point it keeps once its zone has no site left to take: the zone center
        /// (garrison, dwell, whole force while hostiles approach), or the hold-back point while a HoldBackAndCounter zone
        /// is owned and quiet.
        /// </summary>
        private void SetZoneGuardPoints(IReadOnlyList<EnemyZoneObjective> zones, Vector3 home)
        {
            foreach (EnemyShipTaskGroup group in _zoneGroups)
            {
                EnemyStrategicContextBuilder builder = group.ContextBuilder;
                int zone = IndexOf(zones, builder.AssignedZoneId);
                if (zone == EnemyZoneAllocator.RESERVE)
                {
                    builder.ZoneGuardPoint = null;
                    builder.ZoneHoldsBack = false;
                    continue;
                }
                EnemyZonePlan plan = _allocator.GetPlan(zone);
                builder.ZoneHoldsBack = EnemyZoneTaskRules.HoldsBack(plan, zones[zone]);
                builder.ZoneGuardPoint = EnemyZoneTaskRules.GetGuardPoint(plan, zones[zone],
                    _pool.PoolZones.GetPoolZoneCenter(zone), _pool.PoolZones.GetPoolHoldBackPoint(zone, home));
            }
        }

        private EnemyShipTaskGroup FindZoneGroup(IShipEntity ship)
        {
            foreach (EnemyShipTaskGroup group in _zoneGroups)
            {
                if (group.Ships.Contains(ship))
                {
                    return group;
                }
            }

            return null;
        }

        private EnemyShipTaskGroup GetOrCreateZoneGroup(string zoneId)
        {
            foreach (EnemyShipTaskGroup existing in _zoneGroups)
            {
                if (existing.ContextBuilder.AssignedZoneId == zoneId)
                {
                    return existing;
                }
            }

            if (_idleZoneGroups.Remove(zoneId, out EnemyShipTaskGroup parked))
            {
                _zoneGroups.Add(parked);
                return parked;
            }
            EnemyStrategicContextBuilder builder = _contextBuilder.CreateGroupBuilder();
            EnemyShipTaskGroup group = new EnemyShipTaskGroup(++_lastGroupId, builder,
                new EnemyStrategicDecisionModel(), new EnemyTaskForceExecutor(_orders, _focusFire),
                new EnemyStrikeCycleAssessor(builder.StrikeSituation, _focusFire, _hitAndRun), isCaptureDetachment: true);
            group.ContextBuilder.AssignedZoneId = zoneId;
            _zoneGroups.Add(group);
            return group;
        }

        private EnemyShipTaskGroup FindZoneGroup(string zoneId)
        {
            foreach (EnemyShipTaskGroup group in _zoneGroups)
            {
                if (group.ContextBuilder.AssignedZoneId == zoneId)
                {
                    return group;
                }
            }

            return null;
        }

        /// <summary>Index of the zone with <paramref name="zoneId"/>, or <see cref="EnemyZoneAllocator.RESERVE"/>.</summary>
        internal static int IndexOf(IReadOnlyList<EnemyZoneObjective> zones, string zoneId)
        {
            for (int i = 0; i < zones.Count; i++)
            {
                if (zones[i].Id == zoneId)
                {
                    return i;
                }
            }

            return EnemyZoneAllocator.RESERVE;
        }

        /// <summary>
        /// W49: an emptied zone group leaves the active list but is kept per zone, so a force sent there again keeps
        /// its decision state, retreat point and order memory instead of starting from nothing.
        /// </summary>
        private void ParkEmptyZoneGroups()
        {
            foreach (EnemyShipTaskGroup group in _zoneGroups)
            {
                if (group.Ships.Count == 0)
                {
                    _idleZoneGroups[group.ContextBuilder.AssignedZoneId] = group;
                }
            }

            _zoneGroups.RemoveAll(group => group.Ships.Count == 0);
        }

        // The reserve is listed first and evaluates first; an empty reserve is listed only when no force is out.
        private void RebuildGroups()
        {
            _groups.Clear();
            if (_reserve.Ships.Count > 0 || _zoneGroups.Count == 0 && HomeGuardShips.Count == 0)
            {
                _groups.Add(_reserve);
            }

            if (HomeGuardShips.Count > 0)
            {
                _groups.Add(_homeGuard);
            }

            _groups.AddRange(_zoneGroups);
        }
    }
}
