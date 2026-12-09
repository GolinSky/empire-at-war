using EmpireAtWar.Battle.Health;
using System;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using System.Collections.Generic;
using UnityEngine;
using EmpireAtWar.Lifecycle;
using static EmpireAtWar.Battle.Navigation.FormationConversion;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Orders AI wings. Station-launched and bought wings are free and form groups (<see cref="EnemyWingGroup"/>):
    /// group A takes and holds the center; one group B per outer zone takes that zone (2 wings to the nearer one
    /// when wings are cheap, 1 otherwise), then the next outer zone, then raids hostile mines. Groups land on mining
    /// spots, where the mine and the satellite pads in reach flip together, and keep their zone until it is taken
    /// or they fall below half of their peak size. Inside the zone a group works, every wing follows the zone macro
    /// (<see cref="EnemyWingZoneMacro"/>): capture, bomber strike, bomber escort or squadron hunt.
    /// Carrier wings stay with their carrier and are the only wings used as escorts against hostile strikecraft.
    /// Wings without a group zone are spread over all capture targets; they hunt when nothing is left.
    /// </summary>
    public sealed class EnemySquadronCommander : IEnemySquadronCommander, IInitializable, ITickable,
        ILateDisposable, IObserver<BattleState>
    {
        private const float DECISION_INTERVAL = 3f;

        /// <summary>
        /// A wing on an uncontested mining spot switches from attack-move to move within this many spot radii, so it
        /// settles inside the circle instead of drifting out to fight.
        /// </summary>
        private const float HOLD_ENTRY_SCALE = 2f;
        // Matches the ship capture rule: sites this close to an allied station are taken last.
        public const float ALLIED_BASE_SITE_RADIUS = 1000f;

        private readonly IEntityLocator _entityLocator;
        private readonly UnitCombatProfileCatalog _profileCatalog;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public EnemyDecisionDiagnostics PeriodicDiagnostics { get; }
        public EnemyDecisionDiagnostics LaunchDiagnostics { get; }
#endif

        private readonly PlayerSlot _owner;
        private readonly List<ISquadronFacade> _orderBuffer = new List<ISquadronFacade>();
        /// <summary>Wing tables shared by the planners below; <c>Squadrons</c> iteration order is behaviour.</summary>
        private readonly EnemyWingAssignments _assignments = new EnemyWingAssignments();
        /// <summary><see cref="EnemyWingAssignments.Squadrons"/>, the same instance.</summary>
        private readonly Dictionary<ISquadronFacade, CommandedSquadron> _squadrons;
        private readonly EnemyWingEscortPlanner _escortPlanner;
        private readonly EnemyWingRaidPlanner _raidPlanner;
        private readonly EnemyWingPatrol _wingPatrol;
        private readonly EnemyWingGroupPlanner _groupPlanner;
        private readonly EnemyHeroWingDuty _heroWingDuty;
        /// <summary>Uncontested hold spots each wing has reached since it was sent there.</summary>
        private readonly Dictionary<ISquadronFacade, Vector3> _reachedHolds = new Dictionary<ISquadronFacade, Vector3>();

        private readonly EnemyPatrolService _patrol;
        private readonly INotifier<BattleState> _battleState;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly EnemyAiScheduler _scheduler;
        private readonly IVisionService _vision;
        private readonly IFocusFireSlots _focusFire;

        private EnemyAiScheduler.WorkHandle _workHandle;
        private bool _isRunning;

        public void SetStationDefense(Vector3? position) => _assignments.StationDefense = position;

        public void SetZoneScoutTarget(Vector3? target) => _assignments.ZoneScoutTarget = target;

        public void SetOuterWingCount(int count) => _assignments.OuterWingCount = count;

        public void SetWingPatrol(bool enabled) => _assignments.WingPatrolEnabled = enabled;

        public bool NeedsPatrolWing => _assignments.WingPatrolEnabled && _assignments.PatrolWing == null &&
                                       !_assignments.StationDefense.HasValue;

        public bool TryGetSpawnBeacon(out Vector3 position) => _wingPatrol.TryGetSpawnBeacon(out position);

        public bool SetPathfinderTask(Vector3? task) => _wingPatrol.SetPathfinderTask(task);

        public bool TryUsePathfinderShip(IShipEntity ship, out Vector3 staging) =>
            _wingPatrol.TryUsePathfinderShip(ship, out staging);

        public void ReleasePathfinderShip(string reason) => _wingPatrol.ReleasePathfinderShip(reason);

        public bool TryGetPathfinder(out Vector3 position, out Vector3 task) =>
            _wingPatrol.TryGetPathfinder(out position, out task);

        internal EnemyWingAssignments Assignments => _assignments;
        internal EnemyWingGroupPlanner GroupPlanner => _groupPlanner;
        internal EnemyWingRaidPlanner RaidPlanner => _raidPlanner;
        internal EnemyWingEscortPlanner EscortPlanner => _escortPlanner;
        internal EnemyHeroWingDuty HeroWingDuty => _heroWingDuty;

        public EnemySquadronCommander(
            IReadOnlyList<IEnemyCaptureObjectiveSource> captureSources,
            IReinforcementZoneSource zones,
            IEntityLocator entityLocator,
            IPlayerRoster playerRoster,
            ForceCompositionBuilder forceBuilder,
            UnitCombatProfileCatalog profileCatalog,
            IEnemyStructurePlacementService structurePlacement,
            TeamIntelRegistry intelRegistry,
            PlayerSlot owner, EnemyPatrolService patrol, EnemyPatrolSafety patrolSafety,
            INotifier<BattleState> battleState, AiWorldSnapshot worldSnapshot,
            EnemyAiScheduler scheduler, IVisionService vision, IFocusFireSlots focusFire)
        {
            _owner = owner;
            _focusFire = focusFire;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            PeriodicDiagnostics = new EnemyDecisionDiagnostics("EnemyAI.Squadron.Periodic." + owner.Id);
            LaunchDiagnostics = new EnemyDecisionDiagnostics("EnemyAI.Squadron.Launch." + owner.Id);
#endif
            _patrol = patrol;
            _battleState = battleState;
            _worldSnapshot = worldSnapshot;
            _scheduler = scheduler;
            _vision = vision;
            HostileIntelModel intel = intelRegistry.Get(owner.Team);
            _entityLocator = entityLocator;
            _profileCatalog = profileCatalog;
            _squadrons = _assignments.Squadrons;
            _escortPlanner = new EnemyWingEscortPlanner(_assignments, owner, entityLocator, playerRoster, forceBuilder,
                intel, worldSnapshot);
            _raidPlanner = new EnemyWingRaidPlanner(_assignments, owner, zones, entityLocator, playerRoster,
                forceBuilder, intel, worldSnapshot, vision, profileCatalog);
            _wingPatrol = new EnemyWingPatrol(_assignments, owner, captureSources, zones, entityLocator, playerRoster,
                structurePlacement, intel, patrol, patrolSafety, worldSnapshot);
            _groupPlanner = new EnemyWingGroupPlanner(_assignments, _raidPlanner, _wingPatrol, owner, captureSources,
                zones, entityLocator, playerRoster, intel, worldSnapshot);
            _heroWingDuty = new EnemyHeroWingDuty(_assignments, _raidPlanner, _wingPatrol, intel, playerRoster,
                entityLocator, owner);
        }

        public void Initialize()
        {
            float initialDelay = EnemyAiStagger.Offset(_owner.Id, DECISION_INTERVAL);
            _workHandle = _scheduler.Register(_owner.Id, DECISION_INTERVAL, initialDelay, RunPeriodicPass);
            _battleState.AddObserver(this);
        }

        public void UpdateState(BattleState state)
        {
            _isRunning = state == BattleState.Running;
        }

        public void LateDispose()
        {
            if (_workHandle != null)
            {
                _scheduler.Unregister(_workHandle);
                _workHandle = null;
            }
            _battleState.RemoveObserver(this);
            _isRunning = false;
            foreach (KeyValuePair<ISquadronFacade, CommandedSquadron> pair in _squadrons)
            {
                pair.Key.Released -= pair.Value.ReleaseHandler;
            }

            _squadrons.Clear();
        }

        public void Command(ISquadronFacade squadron, SquadronType squadronType)
        {
            Track(squadron, squadronType);
            if (!_isRunning)
            {
                return;
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            LaunchDiagnostics.Record();
            using var marker = LaunchDiagnostics.Marker.Auto();
#endif

            Decide();
            foreach (ISquadronFacade wing in _squadrons.Keys)
            {
                IssueOrder(wing);
            }
        }

        public void Tick()
        {
            // Player scopes tick while the asynchronous map load is still in progress.
            if (!_isRunning)
            {
                return;
            }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            PeriodicDiagnostics.Tick(Time.deltaTime);
            LaunchDiagnostics.Tick(Time.deltaTime);
#endif
        }

        private void RunPeriodicPass()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            PeriodicDiagnostics.Record();
            using var marker = PeriodicDiagnostics.Marker.Auto();
#endif
            _patrol.Sample(BattleClock.CurrentElapsed);
            TrackOwnedSquadrons();
            Decide();
            _orderBuffer.Clear();
            _orderBuffer.AddRange(_squadrons.Keys);
            foreach (ISquadronFacade squadron in _orderBuffer)
            {
                IssueOrder(squadron);
            }
        }

        private void Decide()
        {
            _escortPlanner.AssessThreats();
            _groupPlanner.CollectCaptureTargets();
            _groupPlanner.UpdateGroups();
            _raidPlanner.AssignRaiders();
            _escortPlanner.AssignEscorts();
            _groupPlanner.AssignCaptureTargets();
            _heroWingDuty.Assign(BattleClock.CurrentElapsed);
        }

        /// <summary>
        /// Wings appearing in the world without a purchase were launched from a hangar. Wings launched beside the own
        /// station are free from the start; wings launched beside a carrier stay with it.
        /// </summary>
        internal void TrackOwnedSquadrons()
        {
            IReadOnlyList<AiWorldSnapshot.Entry> owned = _worldSnapshot.GetOwnedUnits(_owner.Id);
            for (int i = 0; i < owned.Count; i++)
            {
                AiWorldSnapshot.Entry entry = owned[i];
                if (!entry.UnitTypeId.IsSquadron ||
                    !entry.Entity.TryGetFacade(out ISquadronFacade squadron) || _squadrons.ContainsKey(squadron))
                {
                    continue;
                }

                if (IsBesideOwnStation(entry.Position))
                {
                    Track(squadron, entry.UnitTypeId.SquadronType);
                }
                else
                {
                    Track(squadron, entry.UnitTypeId.SquadronType,
                        entry.Entity.GetFacade<IUnitOrderObserverFacade>());
                }
            }
        }

        /// <summary>An own station is nearer than every own ship: the wing came from the station hangar.</summary>
        private bool IsBesideOwnStation(Vector3 position)
        {
            float station = float.PositiveInfinity;
            foreach (AiWorldSnapshot.Entry entry in _worldSnapshot.Bases)
            {
                if (entry.Owner == _owner.Id)
                {
                    station = Mathf.Min(station, EnemyZoneGeometry.PlanarDistanceSquared(entry.Position, position));
                }
            }

            if (float.IsPositiveInfinity(station))
            {
                return false;
            }

            IReadOnlyList<AiWorldSnapshot.Entry> owned = _worldSnapshot.GetOwnedUnits(_owner.Id);
            for (int i = 0; i < owned.Count; i++)
            {
                if (owned[i].UnitTypeId.IsShip && !owned[i].IsPlayerBase &&
                    EnemyZoneGeometry.PlanarDistanceSquared(owned[i].Position, position) < station)
                {
                    return false;
                }
            }

            return true;
        }

        internal void Track(ISquadronFacade squadron, SquadronType squadronType)
        {
            if (_squadrons.ContainsKey(squadron))
            {
                return;
            }

            Action handler = () => Release(squadron);
            _squadrons.Add(squadron, new CommandedSquadron(
                _profileCatalog.Get(UnitTypeId.Squadron(squadronType)), handler));
            squadron.Released += handler;
        }

        private void Track(ISquadronFacade squadron, SquadronType squadronType, IUnitOrderObserverFacade orders)
        {
            if (_squadrons.ContainsKey(squadron))
            {
                return;
            }

            Action handler = () => Release(squadron);
            _squadrons.Add(squadron, new CommandedSquadron(
                _profileCatalog.Get(UnitTypeId.Squadron(squadronType)), handler, orders));
            squadron.Released += handler;
        }

        /// <summary>
        /// A direct attack follows the focus fire cap like an issued order: with no free squadron slot on the target
        /// (and none held) the wing attack-moves onto it instead, as order overflow does. Strikes bypassed the cap
        /// before (2026-11-26 review of the 19:24 log).
        /// </summary>
        private void AttackWithinCap(ISquadronFacade squadron, IEntity target)
        {
            IEntity wing = _entityLocator.GetEntity(squadron.EntityId);
            if (_focusFire.HasSlotFor(wing, target))
            {
                wing.GetFacade<IAttackFacade>().Attack(target, Vector3.zero, null);
            }
            else
            {
                squadron.AttackMoveTo(target.GetFacade<IEntityTransformFacade>().Transform.position);
            }
        }

        internal void IssueOrder(ISquadronFacade squadron)
        {
            Vector3? stationDefense = _assignments.StationDefense;
            if (stationDefense.HasValue && !_squadrons[squadron].IsHangarLaunched)
            {
                if (KeepsFight(squadron, stationDefense.Value))
                {
                    return;
                }

                squadron.AttackMoveTo(stationDefense.Value);
                return;
            }

            // P5: a hero wing with a duty strikes the fight's ship (within the focus fire cap) or flies to its strike or
            // scout point.
            if (_heroWingDuty.TryGetOrder(squadron, out IEntity heroTarget, out Vector3 heroPoint))
            {
                if (heroTarget != null && _vision.IsVisible(_owner.Id, heroTarget))
                {
                    AttackWithinCap(squadron, heroTarget);
                }
                else if (!KeepsFight(squadron, heroPoint))
                {
                    squadron.AttackMoveTo(heroPoint);
                }

                return;
            }

            if (squadron == _assignments.Scout)
            {
                squadron.AttackMoveTo(_assignments.ScoutTarget);
                return;
            }

            if (squadron == _assignments.PatrolWing)
            {
                _wingPatrol.IssuePatrolOrder(squadron);
                return;
            }

            if (squadron == _assignments.PathfinderWing)
            {
                _wingPatrol.IssuePathfinderOrder(squadron);
                return;
            }

            if (_assignments.BomberStrikes.TryGetValue(squadron, out IEntity strike) && !strike.Status.IsDestroyed)
            {
                AttackWithinCap(squadron, strike);
                return;
            }

            if (_assignments.BomberHolds.TryGetValue(squadron, out Vector3 bomberHold))
            {
                if (KeepsFight(squadron, bomberHold))
                {
                    return;
                }

                squadron.AttackMoveTo(bomberHold);
                return;
            }

            if (_assignments.Raids.TryGetValue(squadron, out HostileSighting raid) &&
                _entityLocator.TryGetEntity(raid.EntityId, out IEntity raidTarget))
            {
                if (_vision.IsVisible(_owner.Id, raidTarget))
                {
                    AttackWithinCap(squadron, raidTarget);
                }
                else
                {
                    squadron.AttackMoveTo(ToVector(raid.Position));
                }

                return;
            }

            // Zone macro rule 4: guard re-issued to the same bomber is ignored by the squadron.
            if (_assignments.BomberEscorts.TryGetValue(squadron, out ISquadronFacade bomber) &&
                _squadrons.ContainsKey(bomber))
            {
                squadron.Guard(_entityLocator.GetEntity(bomber.EntityId), Vector3.zero);
                return;
            }

            // Zone macro rule 5: hunters attack the hostile squadron in their zone, chasing its last sighting unseen.
            if (_assignments.Hunts.TryGetValue(squadron, out HostileSighting prey) &&
                _entityLocator.TryGetEntity(prey.EntityId, out IEntity preyEntity) && !preyEntity.Status.IsDestroyed)
            {
                if (_vision.IsVisible(_owner.Id, preyEntity))
                {
                    AttackWithinCap(squadron, preyEntity);
                }
                else
                {
                    squadron.AttackMoveTo(ToVector(prey.Position));
                }

                return;
            }

            if (_assignments.Escorts.Contains(squadron))
            {
                // Guard re-issued to the same ship is ignored by the squadron; escorts spread across threatened ships.
                List<IEntity> escortTargets = _assignments.EscortTargets;
                squadron.Guard(escortTargets[_assignments.NextEscortTarget % escortTargets.Count], Vector3.zero);
                _assignments.NextEscortTarget++;
                return;
            }

            // Hangar squadrons fight beside the carrier that launched them; only once their guard ends
            // (the carrier is gone) do they take capture and hunt orders like station purchases.
            CommandedSquadron commanded = _squadrons[squadron];
            if (commanded.IsHangarLaunched && commanded.Orders.CurrentOrder == UnitOrderType.Guard)
            {
                return;
            }

            // Attack-Move re-issued to the same point is ignored by the squadron, so repeats are cheap.
            EnemySquadronCaptureAssignments captureAssignments = _assignments.CaptureAssignments;
            if (captureAssignments.TryGetTarget(squadron, out Vector3 target))
            {
                // On an uncontested mining spot the last leg is a move: a wing that stops to fight would drift out.
                // A wing that reached the spot and was pulled away also comes back by a move.
                bool hold = captureAssignments.TryGetHold(squadron, out float holdRadius);
                if (!hold || !_reachedHolds.TryGetValue(squadron, out Vector3 reached) || reached != target)
                {
                    _reachedHolds.Remove(squadron);
                }

                if (KeepsFight(squadron, target))
                {
                    return;
                }

                float entry = hold ? HOLD_ENTRY_SCALE * holdRadius : 0f;
                bool insideEntry = EnemyZoneGeometry.PlanarDistanceSquared(squadron.WorldPosition, target) <= entry * entry;
                if (hold && insideEntry)
                {
                    _reachedHolds[squadron] = target;
                }

                if (hold && EnemyWingOrderRules.ReturnsByMove(_reachedHolds.ContainsKey(squadron), insideEntry))
                {
                    _entityLocator.GetEntity(squadron.EntityId).GetFacade<IMoveFacade>().MoveTo(target);
                }
                else
                {
                    squadron.AttackMoveTo(target);
                }
            }
            else if (captureAssignments.HasTargets)
            {
                Vector3 home = EnemyZoneGeometry.GetOpeningHome(_worldSnapshot, _owner.Id, squadron.WorldPosition);
                if (KeepsFight(squadron, home))
                {
                    return;
                }

                squadron.AttackMoveTo(home);
            }
            else
            {
                squadron.Hunt();
            }
        }

        /// <summary>No new order for a wing fighting within its idle leash of <paramref name="point"/>.</summary>
        private static bool KeepsFight(ISquadronFacade squadron, Vector3 point) =>
            EnemyWingOrderRules.KeepsFight(squadron.IsEngaging, squadron.WorldPosition, point, squadron.IdleLeashRadius);


        private void Release(ISquadronFacade squadron)
        {
            List<EnemyWingGroup> outerGroups = _assignments.OuterGroups;
            foreach (EnemyWingGroup group in outerGroups)
            {
                if (group.Zone != null && group.Members.Contains(squadron) &&
                    EnemyZoneGeometry.IsInZone(group.Zone, squadron.WorldPosition))
                {
                    group.ZoneDeaths.Add(BattleClock.CurrentElapsed);
                }
            }

            if (squadron == _assignments.PatrolWing)
            {
                _wingPatrol.ReleasePatrolWing("lost");
            }

            if (squadron == _assignments.PathfinderWing)
            {
                _wingPatrol.ReleasePathfinder(EnemyWingPatrol.PATHFINDER_LOST);
            }

            _assignments.BomberHolds.Remove(squadron);
            _assignments.BomberStrikes.Remove(squadron);
            _assignments.BomberEscorts.Remove(squadron);
            _assignments.Hunts.Remove(squadron);
            _heroWingDuty.Release(squadron);
            _reachedHolds.Remove(squadron);
            squadron.Released -= _squadrons[squadron].ReleaseHandler;
            _squadrons.Remove(squadron);
            _assignments.Escorts.Remove(squadron);
            _assignments.CenterGroup.Members.Remove(squadron);
            foreach (EnemyWingGroup group in outerGroups)
            {
                group.Members.Remove(squadron);
            }

            _assignments.CaptureAssignments.Release(squadron);
            _assignments.Raids.Remove(squadron);
            if (_assignments.Scout == squadron)
            {
                _patrol.Release($"squadron:{squadron.EntityId}");
                _assignments.Scout = null;
            }
        }
    }
}
