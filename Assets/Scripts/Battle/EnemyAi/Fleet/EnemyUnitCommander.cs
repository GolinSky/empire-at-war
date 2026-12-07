using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Navigation;
using static EmpireAtWar.Battle.Navigation.FormationConversion;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using System;
using System.Collections.Generic;
using EmpireAtWar.Platform.Diagnostics;
using UnityEngine;
using EmpireAtWar.Lifecycle;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Unity.Profiling;
#endif

namespace EmpireAtWar.Battle.EnemyAi
{
    public sealed class EnemyUnitCommander :
        IInitializable,
        ITickable,
        ILateDisposable,
        IObserver<BattleState>,
        IEnemyAiDebugInfo,
        IEnemyAiStateProvider
    {
        private const float MINIMUM_WORLD_CHANGE_DECISION_GAP = 0.5f;
        /// <summary>A reinforcement drop request (D3) lapses after this long without a held ship to drop.</summary>
        private const float DROP_REQUEST_SECONDS = 15f;

        private readonly IShipService _shipService;
        private readonly IReinforcementZonesSystem _reinforcementZonesSystem;
        private readonly IEntityLocator _entityLocator;
        private readonly IGameModelObserver _gameModel;
        private readonly INotifier<BattleState> _battleState;
        private readonly IUnitOrderService _unitOrderService;

        private readonly PlayerSlot _owner;
        private readonly EnemyShipTaskGroupPlanner _taskGroups;
        private readonly EnemyStrategicContextBuilder _contextBuilder;
        private readonly EnemyFleetSituationAssessor _situation;
        private readonly EnemyDeploymentSafety _deploymentSafety;
        private readonly EnemyScuttlePicker _scuttle;
        private readonly EnemyPatrolService _patrol;
        private readonly EnemyPatrolShipController _patrolShips;
        private readonly EnemyAiScheduler _scheduler;
        private readonly List<IShipEntity> _ships = new List<IShipEntity>();
        private readonly HashSet<string> _reservedCaptureObjectives = new HashSet<string>();
        private readonly Dictionary<IShipEntity, Vector3> _zoneExitTargets =
            new Dictionary<IShipEntity, Vector3>();

        private EnemyAiScheduler.WorkHandle _workHandle;
        private bool _cycleInProgress;
        private int _nextGroupIndex;
        private bool _cycleHasPressure;
        private IShipEntity _cyclePatrolShip;
        private IShipEntity _cyclePathfinderShip;
        private EnemyShipTaskGroup _cyclePrimary;
        private int _cycleBodyCount;
        private int _cycleRallyingCount;
        private string _cycleGroupSummary = "";
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private static readonly ProfilerMarker ASSESS_STATION_MARKER = new ProfilerMarker("EnemyAI.Ship.AssessStation");
        private static readonly ProfilerMarker RECONCILE_MARKER = new ProfilerMarker("EnemyAI.Ship.Reconcile");
        private static readonly ProfilerMarker BUILD_GROUP_MARKER = new ProfilerMarker("EnemyAI.Ship.Build");
        private static readonly ProfilerMarker EXECUTOR_MARKER = new ProfilerMarker("EnemyAI.Ship.Executor");
        private static readonly ProfilerMarker CAPTURE_PROBE_MARKER = new ProfilerMarker("EnemyAI.Ship.CaptureProbe");
        private static readonly ProfilerMarker TELEMETRY_MARKER = new ProfilerMarker("EnemyAI.Ship.Telemetry");
        private static readonly ProfilerMarker PATROL_SAMPLE_MARKER = new ProfilerMarker("EnemyAI.Ship.PatrolSample");
        private static readonly ProfilerMarker PATROL_SELECT_MARKER = new ProfilerMarker("EnemyAI.Ship.PatrolSelect");
        public EnemyDecisionDiagnostics DecisionDiagnostics { get; }
        public int WorldChangeNotifications { get; private set; }
#endif

        private bool _hasDecision;
        private bool _isRunning;
        private float _recoveryStartedAt = -1f;
        private EnemyStrategicContext _lastContext;
        private string _actionReason;
        private Vector3 _dropRequest;
        private float _dropRequestUntil = float.NegativeInfinity;
        private readonly EnemyHitAndRunTuning _hitAndRun;
        // Shortest time-to-loss among the groups of the last finished cycle, and where its reinforcements gather.
        private float _fleetTimeToLoss = float.PositiveInfinity;
        private Vector3 _fleetLossPoint;
        private float _cycleFleetTimeToLoss = float.PositiveInfinity;
        private Vector3 _cycleFleetLossPoint;

        public EnemyStrategicDecision LastDecision { get; private set; }
        public EnemyStrategicSnapshot LastSnapshot { get; private set; }
        public bool HasDecision => _hasDecision;
        public EnemyStrategicState CurrentState =>
            _hasDecision ? LastDecision.State : EnemyStrategicState.RebuildFleet;
        public int ActiveShipCount => _ships.Count;
        public bool HoldFinishedReinforcements => true;
        public int EligibleExpansionZoneCount => _taskGroups.EligibleExpansionZoneCount;
        public bool HoldsOuterZone => _contextBuilder.Capture.HoldsOuterZone();
        public bool IsStationCritical => _contextBuilder.StationCritical;
        public bool HasTeamStationPressure => _contextBuilder.TeamStationPressure;
        public bool HoldsZoneUnderAttack => _taskGroups.HoldsZoneUnderAttack;
        public bool IsFightingUnequal => HasTeamStationPressure || TryGetFleetEmergency(out _, out _) ||
            HasDecision && LastSnapshot.OwnShipCount > 0 && (LastSnapshot.FleetAdvantage < 1f ||
                LastSnapshot.StrengthRatio < 1f || LastSnapshot.MustSpend ||
                LastSnapshot.HasLocalThreat && LastSnapshot.LocalAdvantage < 1f);
        public float RateStationDefenseWith(ForceComposition wave) => _situation.RateStationDefenseWith(wave);
        public float GetFlankWaveHoldSeconds(ForceComposition wave, Vector3 enemyCenter) =>
            _situation.GetFlankWaveHoldSeconds(wave, enemyCenter);
        public bool IsLocalFightLost =>HasDecision && LastSnapshot.HasLocalThreat && LastSnapshot.LocalAdvantage < 1f;
        public bool TryCopyOutmatchingArmada(ForceComposition armada) => _situation.TryCopyOutmatchingArmada(armada);

        public void FillDefenseDeploymentThreats(PlacementThreatSnapshot threats) =>
            _deploymentSafety.FillDefenseDeploymentThreats(threats);

        public bool IsCapitalRallySafe(Vector3 rally) => _deploymentSafety.IsCapitalRallySafe(rally);

        public Vector3? ZoneScoutTarget => _taskGroups.ScoutTarget;

        public void ReportReinforcementBudget(EnemyReinforcementBudget budget) =>
            _contextBuilder.OwnReinforcement = budget;

        public bool TryTakeReinforcementDrop(out Vector3 point)
        {
            point = _dropRequest;
            if (BattleClock.CurrentElapsed >= _dropRequestUntil)
            {
                return false;
            }

            _dropRequestUntil = float.NegativeInfinity;
            return true;
        }

        public bool TryGetFleetEmergency(out float timeToLossSeconds, out Vector3 point)
        {
            timeToLossSeconds = _fleetTimeToLoss;
            point = _fleetLossPoint;
            return !_cycleHasPressure && _fleetTimeToLoss < _hitAndRun.FleetEmergencySeconds;
        }

        public bool TryGetPlannedWave(out Vector3 target) =>
            ResolveReinforcementRally(out target, out bool defendHome, out bool plannedWave) && !defendHome && plannedWave;

        public bool TryGetReinforcementRally(out Vector3 rally, out bool defendHome) =>
            ResolveReinforcementRally(out rally, out defendHome, out _);

        public bool TryGetAllyDefenseLanding(out PlayerId host, out Vector3 station)
        {
            foreach (EnemyShipTaskGroup group in _taskGroups.Groups)
            {
                if (!group.IsMainForce || group.AllyDefenseRequester.IsNone || !group.MarkerPoint.HasValue)
                {
                    continue;
                }

                host = group.AllyDefenseRequester;
                station = group.MarkerPoint.Value;
                return true;
            }
            host = PlayerId.None;
            station = default;
            return false;
        }

        private bool ResolveReinforcementRally(out Vector3 rally, out bool defendHome, out bool plannedWave)
        {
            rally = default;
            plannedWave = false;
            defendHome = _deploymentSafety.TryGetDefendedStation(out rally);
            if (defendHome)
            {
                return true;
            }

            if (!_hasDecision)
            {
                return false;
            }

            foreach (EnemyShipTaskGroup group in _taskGroups.Groups)
            {
                IEntity station = group.Context?.OwnBase;
                if (station == null || !group.Context.Snapshot.HasStationPressure ||
                    !_entityLocator.TryGetEntity(station.Id, out IEntity liveStation) ||
                    liveStation.Status.IsDestroyed)
                {
                    continue;
                }

                defendHome = true;
                rally = liveStation.GetFacade<IEntityTransformFacade>().Transform.position;
                return true;
            }
            // W48/W56: under a last stand every new ship lands at the gather point beside the team station.
            if (_taskGroups.IsLastStand && _taskGroups.LastStandPoint is Vector3 lastStand)
            {
                rally = lastStand;
                return true;
            }
            foreach (EnemyShipTaskGroup group in _taskGroups.Groups)
            {
                if (!group.IsMainForce || group.Context == null)
                {
                    continue;
                }

                if (TryGetTaskRally(group, out rally))
                {
                    return true;
                }
            }
            // Every force is out at a zone: a new ship arrives at the held relay or station nearest the zone that needs
            // ships most; without one it gathers for the next force instead of joining a fight alone. A rated zone
            // still to be taken gets them as one planned wave (W68).
            if ((_taskGroups.DeploymentPoint ?? _taskGroups.GatherPoint) is Vector3 gather)
            {
                rally = gather;
                plannedWave = _taskGroups.PlannedWaveTarget.HasValue && _taskGroups.DeploymentPoint.HasValue;
                return true;
            }
            foreach (EnemyShipTaskGroup group in _taskGroups.Groups)
            {
                if (TryGetTaskRally(group, out rally))
                {
                    return true;
                }
            }

            return false;
        }

        private bool TryGetTaskRally(EnemyShipTaskGroup group, out Vector3 rally)
        {
            rally = default;
            EnemyStrategicContext context = group.Context;
            if (context == null)
            {
                return false;
            }

            if (group.Decision.State == EnemyStrategicState.CaptureZone && context.CaptureObjective != null)
            {
                rally = context.CaptureTarget;
                return true;
            }
            // A group holding for a request (armada intercept, defend, allied call) gets its reinforcements where it
            // fights: 2026-11-27 they landed at a far mining site while the main force fought at the center.
            if (group.Decision.State == EnemyStrategicState.Hold && group.MarkerPoint is Vector3 marker)
            {
                rally = marker;
                return true;
            }
            if (group.Decision.State is (EnemyStrategicState.GuardSite or EnemyStrategicState.Consolidate) && context.GuardPosition is Vector3 guard)
            {
                rally = guard;
                return true;
            }
            IEntity target = group.Decision.State switch
            {
                EnemyStrategicState.RaidStructures => context.RaidTarget,
                EnemyStrategicState.EngageLocal => context.LocalThreatTarget,
                EnemyStrategicState.AssaultBase => context.EnemyBaseTarget,
                EnemyStrategicState.HuntFleet => context.EnemyFleetTarget,
                _ => null
            };
            if (target == null || !_entityLocator.TryGetEntity(target.Id, out IEntity liveTarget) ||
                liveTarget.Status.IsDestroyed)
            {
                return false;
            }

            rally = liveTarget.GetFacade<IEntityTransformFacade>().Transform.position;
            return true;
        }

        public EnemyUnitCommander(
            IShipService shipService,
            IReinforcementZonesSystem reinforcementZonesSystem,
            IEntityLocator entityLocator,
            IGameModelObserver gameModel,
            IUnitOrderService unitOrderService,
            EnemyStrategicDecisionModel decisionModel,
            EnemyStrategicContextBuilder contextBuilder,
            EnemyTaskForceExecutor taskForceExecutor,
            PlayerSlot owner, EnemyPatrolService patrol, EnemyPatrolShipController patrolShips,
            INotifier<BattleState> battleState, EnemyAiScheduler scheduler, IFocusFireSlots focusFire,
            IEnemyHitAndRunSettings hitAndRunSettings)
        {
            _owner = owner;
            _hitAndRun = hitAndRunSettings.Get(owner.Difficulty);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            DecisionDiagnostics = new EnemyDecisionDiagnostics("EnemyAI.Ship.Decision." + owner.Id);
#endif
            _patrol = patrol;
            _patrolShips = patrolShips;
            _scheduler = scheduler;
            _shipService = shipService;
            _reinforcementZonesSystem = reinforcementZonesSystem;
            _entityLocator = entityLocator;
            _gameModel = gameModel;
            _battleState = battleState;
            _contextBuilder = contextBuilder;
            _situation = contextBuilder.FleetSituation;
            _deploymentSafety = contextBuilder.DeploymentSafety;
            _scuttle = contextBuilder.Scuttle;
            _taskGroups = new EnemyShipTaskGroupPlanner(contextBuilder, decisionModel, taskForceExecutor, unitOrderService,
                focusFire, _hitAndRun);
            _unitOrderService = unitOrderService;
        }

        public void Initialize()
        {
            // Player scopes initialize before the asynchronous map load finishes.
            float interval = EnemyAiDifficultyProfile.Get(_owner.Difficulty).DecisionInterval;
            float initialDelay = EnemyAiStagger.Offset(_owner.Id, interval);
            _workHandle = _scheduler.Register(
                _owner.Id,
                interval,
                initialDelay,
                RunScheduledUnit,
                () => _contextBuilder.StationCritical,
                () => _cycleInProgress);
            _shipService.ShipAdded += HandleShipChanged;
            _shipService.ShipRemoved += HandleShipRemoved;
            // P1 trigger (2026-12-05): only own ships and zone ownership pull the next cycle forward. Every map
            // entity add/remove did too, so a busy fight ran early cycles and re-ordered ships about 4.7 times per
            // ship-minute; other changes wait for the difficulty interval.
            _reinforcementZonesSystem.OwnershipChanged += HandleWorldChanged;
            _battleState.AddObserver(this);
        }

        public void LateDispose()
        {
            _battleState.RemoveObserver(this);
            _isRunning = false;
            _shipService.ShipAdded -= HandleShipChanged;
            _shipService.ShipRemoved -= HandleShipRemoved;
            _zoneExitTargets.Clear();
            _reinforcementZonesSystem.OwnershipChanged -= HandleWorldChanged;
            _contextBuilder.TeamCooperation.RemovePlayer(_owner.Id);
            if (_workHandle != null)
            {
                _scheduler.Unregister(_workHandle);
                _workHandle = null;
            }
        }

        public void UpdateState(BattleState state)
        {
            _isRunning = state == BattleState.Running;
        }

        public void Tick()
        {
            if (!_isRunning)
            {
                return;
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            DecisionDiagnostics.Tick(Time.deltaTime);
#endif
        }

        // IShipService is battle-wide: it reports every player's ships.
        private void HandleShipChanged(IShipEntity ship)
        {
            if (ship.Owner == _owner.Id)
            {
                HandleWorldChanged();
            }
        }

        private void HandleShipRemoved(IShipEntity ship)
        {
            if (ship.Owner != _owner.Id)
            {
                return;
            }

            _ships.Remove(ship);
            if (_cyclePatrolShip == ship)
            {
                _cyclePatrolShip = null;
            }

            if (_cyclePathfinderShip == ship)
            {
                _cyclePathfinderShip = null;
            }

            _zoneExitTargets.Remove(ship);
            HandleWorldChanged();
        }

        private void HandleWorldChanged()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (_isRunning)
            {
                WorldChangeNotifications++;
            }
#endif
            _scheduler.MarkDirty(_workHandle, MINIMUM_WORLD_CHANGE_DECISION_GAP);
        }

        private void RunScheduledUnit()
        {
            if (!_cycleInProgress)
            {
                BeginDecisionCycle();
            }

            if (EvaluateNextGroup())
            {
                FinishDecisionCycle();
            }
        }

        private void BeginDecisionCycle()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            DecisionDiagnostics.Record();
            using var marker = DecisionDiagnostics.Marker.Auto();
#endif
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (PATROL_SAMPLE_MARKER.Auto())
#endif
                _patrol.Sample(BattleClock.CurrentElapsed);
            _ships.Clear();
            foreach (IShipEntity ship in _shipService.Ships)
            {
                if (ship.Owner == _owner.Id &&
                    _entityLocator.TryGetEntity(ship.EntityId, out IEntity entity) &&
                    !entity.Status.IsDestroyed)
                {
                    _ships.Add(ship);
                }
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (ASSESS_STATION_MARKER.Auto())
#endif
                _cycleHasPressure = _situation.AssessStation(_ships);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (PATROL_SELECT_MARKER.Auto())
#endif
            {
                // P6: a far reinforcement rally gets a pathfinder first; the patrol corvette is never taken for it.
                Vector3? pathfinderRally = ResolveReinforcementRally(out Vector3 rally, out bool defendHome, out _) &&
                                           !defendHome ? (Vector3?)rally : null;
                _cyclePathfinderShip = _patrolShips.SelectPathfinder(_ships, pathfinderRally);
                if (_cyclePathfinderShip != null)
                {
                    _ships.Remove(_cyclePathfinderShip);
                }

                _cyclePatrolShip = _patrolShips.Select(_ships,
                    _contextBuilder.StationCritical);
            }
            if (_cyclePatrolShip != null)
            {
                _ships.Remove(_cyclePatrolShip);
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (RECONCILE_MARKER.Auto())
#endif
                _taskGroups.Reconcile(_ships, _cycleHasPressure);
            _reservedCaptureObjectives.Clear();
            _nextGroupIndex = 0;
            _cyclePrimary = null;
            _cycleBodyCount = 0;
            _cycleRallyingCount = 0;
            _cycleGroupSummary = "";
            _cycleFleetTimeToLoss = float.PositiveInfinity;
            _cycleInProgress = true;
        }

        private bool EvaluateNextGroup()
        {
            if (_nextGroupIndex >= _taskGroups.Groups.Count)
            {
                return true;
            }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using var marker = DecisionDiagnostics.Marker.Auto();
#endif
            EnemyShipTaskGroup group = _taskGroups.Groups[_nextGroupIndex++];
            PruneDeadShips(group.Ships);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (BUILD_GROUP_MARKER.Auto())
#endif
                group.Evaluate(_reservedCaptureObjectives, BattleClock.CurrentElapsed, _taskGroups.GetRole(group));
            _contextBuilder.TeamCooperation.AddReservations(_owner.Id, _reservedCaptureObjectives);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (EXECUTOR_MARKER.Auto())
#endif
            {
                // A group holding at its gather point leaves the spawn zone on that order (W55).
                if (!group.HasMarkerRequest && !group.Executor.HoldsAtGatherPoint &&
                    (group.Decision.State == EnemyStrategicState.RebuildFleet ||
                     group.Decision.State == EnemyStrategicState.Hold &&
                     (!group.IsMainForce || group.Context.Snapshot.IsRegrouped)))
                {
                    MoveShipsOutOfDefaultZone(group.Ships);
                }
                else
                {
                    foreach (IShipEntity ship in group.Ships)
                    {
                        _zoneExitTargets.Remove(ship);
                    }
                }
            }
            RequestReinforcementDrop(group);
            NoteFleetTimeToLoss(group);
            if (group.TryTakeOrderReport(BattleClock.CurrentElapsed, out int orders))
            {
                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "groupOrders", FormattableString.Invariant(
                    $"group={group.Id};orders={orders};ships={group.Ships.Count};state={group.Decision.State};seconds={EnemyShipTaskGroup.ORDER_REPORT_INTERVAL:F0}"));
            }

            _cycleBodyCount += group.Executor.BodyCount;
            _cycleRallyingCount += group.Executor.RallyingCount;
            if (_cyclePrimary == null || _cyclePrimary.IsCaptureDetachment && !group.IsCaptureDetachment ||
                _cyclePrimary.IsCaptureDetachment == group.IsCaptureDetachment && group.Ships.Count > _cyclePrimary.Ships.Count)
            {
                _cyclePrimary = group;
            }

            _cycleGroupSummary += $" {(group.IsCaptureDetachment ? "Capture" : group.IsMainForce ? "Main" : "Combat")} group: " +
                $"{group.Ships.Count} ships, {group.Decision.State}.";

            return _nextGroupIndex >= _taskGroups.Groups.Count;
        }

        /// <summary>
        /// D3: a group ship fighting on its way asks for one held reinforcement to drop beside it; the group keeps
        /// going. One request per group per <see cref="EnemyShipTaskGroup.DROP_REQUEST_INTERVAL"/>.
        /// </summary>
        private void RequestReinforcementDrop(EnemyShipTaskGroup group)
        {
            // A last stand lands every ship at its gather point instead.
            if (_taskGroups.IsLastStand || !group.TryRequestReinforcementDrop(BattleClock.CurrentElapsed, out Vector3 point))
            {
                return;
            }

            _dropRequest = point;
            _dropRequestUntil = BattleClock.CurrentElapsed + DROP_REQUEST_SECONDS;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "reinforcementDrop", FormattableString.Invariant(
                $"group={group.Id};request=({point.x:F0} {point.z:F0})"));
        }

        // The group that dies fastest sets the fleet emergency; its reinforcements head for its safe point or its ships.
        private void NoteFleetTimeToLoss(EnemyShipTaskGroup group)
        {
            float timeToLoss = group.ContextBuilder.LocalTimeToLossSeconds;
            if (group.Ships.Count == 0 || timeToLoss >= _cycleFleetTimeToLoss)
            {
                return;
            }

            _cycleFleetTimeToLoss = timeToLoss;
            if (group.StrikeCycle.SafePoint is Vector3 safePoint)
            {
                _cycleFleetLossPoint = safePoint;
                return;
            }
            Vector3 center = Vector3.zero;
            foreach (IShipEntity ship in group.Ships)
            {
                center += ship.WorldPosition;
            }

            _cycleFleetLossPoint = center / group.Ships.Count;
        }

        private void FinishDecisionCycle()
        {
            _cycleInProgress = false;
            _fleetTimeToLoss = _cycleFleetTimeToLoss;
            _fleetLossPoint = _cycleFleetLossPoint;
            if (_cyclePrimary == null)
            {
                _contextBuilder.TeamCooperation.PublishReservations(_owner.Id, _reservedCaptureObjectives);
                if (_cyclePatrolShip != null)
                {
                    _ships.Add(_cyclePatrolShip);
                }

                if (_cyclePathfinderShip != null)
                {
                    _ships.Add(_cyclePathfinderShip);
                }

                return;
            }

            _lastContext = _cyclePrimary.Context;
            // The primary group may have been evaluated frames ago; ships and targets gone since must not reach
            // telemetry or allied markers.
            _lastContext.ForgetGone(IsEntityGone);
            EnemyStrategicSnapshot snapshot = _cyclePrimary.Context.Snapshot;
            LastSnapshot = new EnemyStrategicSnapshot(snapshot.VictoryCondition, snapshot.Difficulty,
                _ships.Count + (_cyclePatrolShip == null ? 0 : 1) + (_cyclePathfinderShip == null ? 0 : 1),
                snapshot.EnemyShipCount, snapshot.OwnedCapturableZoneCount,
                snapshot.FleetAdvantage, snapshot.BaseThreatRatio, snapshot.HasCaptureTarget,
                snapshot.HasEnemyBaseTarget, snapshot.HasOwnBase, snapshot.HasThreatenedSite,
                snapshot.LocalAdvantage, snapshot.HasLocalThreat, snapshot.HasRaidTarget,
                snapshot.IsRegrouped, snapshot.HasStationPressure, snapshot.HasSafeRetreat,
                snapshot.HasEconomyRaidTarget, snapshot.LocalRaw, snapshot.FleetRaw,
                snapshot.RecoveryMode, snapshot.IsStationCritical, snapshot.HasGuardSite, snapshot.IsCenterGuardGoal,
                snapshot.CanAssaultBase, snapshot.CanHuntFleet, snapshot.HasSecuredCenter, snapshot.CanDisengage,
                snapshot.RaidWhenBehind);
            _recoveryStartedAt = _cyclePrimary.RecoveryStartedAt;
            _actionReason = _cyclePrimary.Executor.ActionReason + _cycleGroupSummary;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (TELEMETRY_MARKER.Auto())
#endif
            {
                PublishDecision(_cyclePrimary.Decision, _cycleBodyCount, _cycleRallyingCount);
                if (_contextBuilder.AlliedMarkers != null)
                {
                    _contextBuilder.AlliedMarkers.Observe(_cyclePrimary.Context, _cyclePrimary.Decision);
                }
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (CAPTURE_PROBE_MARKER.Auto())
#endif
            {
                PruneDeadShips(_ships);
                _taskGroups.Allocate(_ships, _reservedCaptureObjectives, _cycleHasPressure, BattleClock.CurrentElapsed);
            }
            if (_scuttle.TryFindScuttleShip(_ships, out IEntity scuttled))
            {
                Scuttle(scuttled);
            }

            _contextBuilder.TeamCooperation.PublishReservations(_owner.Id, _reservedCaptureObjectives);
            AddBackIfAlive(_cyclePatrolShip);
            AddBackIfAlive(_cyclePathfinderShip);
        }

        /// <summary>The patrol and pathfinder corvettes count as own ships again once the groups are allocated.</summary>
        private void AddBackIfAlive(IShipEntity ship)
        {
            if (ship != null && _entityLocator.TryGetEntity(ship.EntityId, out IEntity entity) &&
                !entity.Status.IsDestroyed)
            {
                _ships.Add(ship);
            }
        }

        /// <summary>G3: a crippled, lonely ship is destroyed so its population lands a working one.</summary>
        private void Scuttle(IEntity ship)
        {
            IHealthModelObserver health = ship.Health();
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "scuttle",
                FormattableString.Invariant($"entity={ship.Id};hull={health.Hull:F0}"));
            // Precision strike goes straight to the hull; twice the remaining hull and shields ends the ship.
            ship.GetFacade<IDamageableFacade>().ApplyDamage(2f * (health.Hull + health.Shields) + 1f,
                DamageType.PrecisionStrike, 0);
        }

        private void PruneDeadShips(List<IShipEntity> ships)
        {
            for (int i = ships.Count - 1; i >= 0; i--)
            {
                if (IsEntityGone(ships[i].EntityId))
                {
                    ships.RemoveAt(i);
                }
            }
        }

        private bool IsEntityGone(long entityId) =>
            !_entityLocator.TryGetEntity(entityId, out IEntity entity) || entity.Status.IsDestroyed;

        private void MoveShipsOutOfDefaultZone(IReadOnlyList<IShipEntity> ships)
        {
            List<IShipEntity> unassignedShips = new List<IShipEntity>();
            List<IEntity> unassignedEntities = new List<IEntity>();
            List<FormationPoint> positions = new List<FormationPoint>();
            List<float> radii = new List<float>();
            float maximumRadius = 0f;
            foreach (IShipEntity ship in ships)
            {
                if (!_entityLocator.TryGetEntity(ship.EntityId, out IEntity shipEntity) ||
                    shipEntity.Status.IsDestroyed)
                {
                    _zoneExitTargets.Remove(ship);
                    continue;
                }

                if (_zoneExitTargets.TryGetValue(ship, out Vector3 target))
                {
                    if (_reinforcementZonesSystem.TryGetDefaultZoneExitPosition(
                            _owner.Id, ship.WorldPosition, ship.NavigationRadius, out _))
                    {
                        using (ShipOrderTelemetry.Issue("commander"))
                        {
                            _unitOrderService.IssueMove(new[] { shipEntity }, new[] { target });
                        }

                        continue;
                    }
                    _zoneExitTargets.Remove(ship);
                }

                if (!_reinforcementZonesSystem.TryGetDefaultZoneExitPosition(
                        _owner.Id,
                        ship.WorldPosition,
                        ship.NavigationRadius,
                        out _))
                {
                    _zoneExitTargets.Remove(ship);
                    if (ship.CurrentOrder != UnitOrderType.None)
                    {
                        using (ShipOrderTelemetry.Issue("commander"))
                        {
                            _unitOrderService.IssueStop(new[] { shipEntity });
                        }
                    }

                    continue;
                }

                unassignedShips.Add(ship);
                unassignedEntities.Add(shipEntity);
                positions.Add(ToPoint(ship.WorldPosition));
                radii.Add(ship.NavigationRadius);
                maximumRadius = Mathf.Max(maximumRadius, ship.NavigationRadius);
            }

            if (unassignedShips.Count == 0)
            {
                return;
            }

            float formationClearance = maximumRadius *
                (2f * Mathf.Ceil(Mathf.Sqrt(unassignedShips.Count)) + 1f);
            if (!_reinforcementZonesSystem.TryGetDefaultZoneExitPosition(
                    _owner.Id, unassignedShips[0].WorldPosition,
                    formationClearance, out Vector3 exitPosition))
            {
                throw new InvalidOperationException("An exiting fleet requires its default zone.");
            }

            List<FormationPoint> destinations = new List<FormationPoint>();
            FormationLayout.CalculateCompactDestinations(positions, radii,
                ToPoint(exitPosition), destinations);
            for (int i = 0; i < unassignedShips.Count; i++)
            {
                Vector3 target = ToVector(destinations[i]);
                _zoneExitTargets.Add(unassignedShips[i], target);
                using (ShipOrderTelemetry.Issue("commander"))
                {
                    _unitOrderService.IssueMove(new[] { unassignedEntities[i] }, new[] { target });
                }
            }
        }

        private void PublishDecision(EnemyStrategicDecision decision, int bodyCount, int rallyingCount)
        {
            bool hasChanged = !_hasDecision ||
                LastDecision.State != decision.State ||
                LastDecision.CommittedShipCount != decision.CommittedShipCount ||
                LastDecision.Reason != decision.Reason;
            LastDecision = decision;
            _hasDecision = true;
            EnemyAiTelemetry.RecordDecision(_owner.Id, _owner.Faction, hasChanged, decision, LastSnapshot,
                bodyCount, rallyingCount, _lastContext,
                _actionReason,
                _recoveryStartedAt < 0f ? 0f : BattleClock.CurrentElapsed - _recoveryStartedAt,
                _cyclePrimary == null ? "" : System.FormattableString.Invariant(
                    $"group={_cyclePrimary.Id}; groupKind={(_cyclePrimary.IsMainForce ? "main" : "zone:" + _cyclePrimary.ContextBuilder.AssignedZoneId)}; "));
            if (!hasChanged)
            {
                return;
            }

            if (DiagnosticsSwitches.DetailedConsoleLogs)
            {
                Debug.Log(
                $"[EnemyAI] BattleTime={BattleClock.CurrentElapsed:F1}, Player={_owner.Id}:{_owner.Faction}, Difficulty={_owner.Difficulty}, " +
                $"Group={_cyclePrimary.Id}:{(_cyclePrimary.IsMainForce ? "main" : _cyclePrimary.ContextBuilder.AssignedZoneId)}, " +
                $"Objective={_gameModel.VictoryCondition}, State={decision.State}, " +
                $"Committed={decision.CommittedShipCount}/{LastSnapshot.OwnShipCount}, " +
                $"EnemyShips={LastSnapshot.EnemyShipCount}, " +
                $"FleetAdvantage={LastSnapshot.FleetAdvantage:F2}, " +
                $"BaseThreat={LastSnapshot.BaseThreatRatio:F2}, LocalAdvantage={LastSnapshot.LocalAdvantage:F2}, " +
                $"ControlledZones={LastSnapshot.OwnedCapturableZoneCount}, " +
                $"Reason={decision.Reason}");
            }
        }
    }
}
