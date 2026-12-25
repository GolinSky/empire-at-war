using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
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

        private readonly IShipService _shipService;
        private readonly IReinforcementZonesSystem _reinforcementZonesSystem;
        private readonly IEntityLocator _entityLocator;
        private readonly IGameModelObserver _gameModel;
        private readonly INotifier<BattleState> _battleState;
        private readonly IUnitOrderService _unitOrderService;
        private readonly GameDefaultsData _defaults;

        private readonly PlayerSlot _owner;
        private readonly EnemyGroupRecorder _recorder;
        private readonly EnemyShipTaskGroupPlanner _taskGroups;
        private readonly EnemyStrategicContextBuilder _contextBuilder;
        private readonly EnemyFleetSituationAssessor _situation;
        private readonly EnemyDeploymentSafety _deploymentSafety;
        private readonly EnemyScuttlePicker _scuttle;
        private readonly EnemyPatrolService _patrol;
        private readonly EnemyPatrolShipController _patrolShips;
        private readonly EnemyStealthScout _stealthScout;
        private readonly EnemyAiScheduler _scheduler;
        private readonly List<IShipEntity> _ships = new List<IShipEntity>();
        private readonly HashSet<string> _reservedCaptureObjectives = new HashSet<string>();
        private readonly EnemyReinforcementRally _rally;
        private readonly EnemyReinforcementDropRequest _dropRequests;
        private readonly EnemyFleetLossWatch _fleetLoss;
        private readonly EnemySpawnZoneExit _spawnZoneExit;

        private EnemyAiScheduler.WorkHandle _workHandle;
        private bool _cycleInProgress;
        private int _nextGroupIndex;
        private bool _cycleHasPressure;
        private IShipEntity _cyclePatrolShip;
        private IShipEntity _cyclePathfinderShip;
        private IShipEntity _cycleStealthScout;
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
        private readonly EnemyHitAndRunTuning _hitAndRun;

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
        public string StationCriticalFields => _contextBuilder.StationCriticalFields;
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

        public bool TryTakeReinforcementDrop(out Vector3 point) => _dropRequests.TryTake(out point);

        public bool TryGetFleetEmergency(out float timeToLossSeconds, out Vector3 point) =>
            _fleetLoss.TryGet(_cycleHasPressure, out timeToLossSeconds, out point);

        public bool TryGetPlannedWave(out Vector3 target) =>
            _rally.Resolve(_hasDecision, out target, out bool defendHome, out bool plannedWave) && !defendHome && plannedWave;

        public bool TryGetReinforcementRally(out Vector3 rally, out bool defendHome) =>
            _rally.Resolve(_hasDecision, out rally, out defendHome, out _);

        public bool TryGetAllyDefenseLanding(out PlayerId host, out Vector3 station) =>
            _rally.TryGetAllyDefenseLanding(out host, out station);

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
            IEnemyHitAndRunSettings hitAndRunSettings, IEnemyHeroShips heroShips, EnemyStealthScout stealthScout,
            GameDefaultsData defaults)
        {
            _defaults = defaults;
            _owner = owner;
            _recorder = new EnemyGroupRecorder(owner);
            _hitAndRun = hitAndRunSettings.Get(owner.Difficulty);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            DecisionDiagnostics = new EnemyDecisionDiagnostics("EnemyAI.Ship.Decision." + owner.Id);
#endif
            _patrol = patrol;
            _patrolShips = patrolShips;
            _stealthScout = stealthScout;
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
                focusFire, _hitAndRun, heroShips);
            _unitOrderService = unitOrderService;
            _rally = new EnemyReinforcementRally(_taskGroups, _deploymentSafety, entityLocator);
            _dropRequests = new EnemyReinforcementDropRequest(_recorder);
            _fleetLoss = new EnemyFleetLossWatch(_hitAndRun, _owner);
            _spawnZoneExit = new EnemySpawnZoneExit(reinforcementZonesSystem, entityLocator, unitOrderService, owner.Id);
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
            _spawnZoneExit.Clear();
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

            if (_cycleStealthScout == ship)
            {
                _cycleStealthScout = null;
            }

            if (_cyclePathfinderShip == ship)
            {
                _cyclePathfinderShip = null;
            }

            _spawnZoneExit.Forget(ship);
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
                // P6 stealth scout: it belongs to no group, and the pathfinder and patrol never take it.
                _cycleStealthScout = _stealthScout.Select(_ships);
                if (_cycleStealthScout != null)
                {
                    _ships.Remove(_cycleStealthScout);
                }

                // P6: a far reinforcement rally gets a pathfinder first; the patrol corvette is never taken for it.
                Vector3? pathfinderRally = _rally.Resolve(_hasDecision, out Vector3 rally, out bool defendHome, out _) &&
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
            _fleetLoss.BeginCycle();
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
                group.Evaluate(_reservedCaptureObjectives, BattleClock.CurrentElapsed, _taskGroups.GetRole(group,
                    TryGetFleetEmergency(out _, out _)));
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
                    _spawnZoneExit.MoveShipsOut(group.Ships);
                }
                else
                {
                    foreach (IShipEntity ship in group.Ships)
                    {
                        _spawnZoneExit.Forget(ship);
                    }
                }
            }
            _dropRequests.Request(group, _taskGroups.IsLastStand);
            _fleetLoss.Note(group);
            if (group.TryTakeOrderReport(BattleClock.CurrentElapsed, out int orders))
            {
                _recorder.GroupOrders(group, orders);
            }

            if (group.TryTakeRosterReport(BattleClock.CurrentElapsed))
            {
                _recorder.GroupRoster(group, _entityLocator, group.IsMainForce ? _taskGroups.Flagship : null);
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

        private void FinishDecisionCycle()
        {
            _cycleInProgress = false;
            _fleetLoss.FinishCycle(BattleClock.CurrentElapsed);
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

                if (_cycleStealthScout != null)
                {
                    _ships.Add(_cycleStealthScout);
                }

                return;
            }

            _lastContext = _cyclePrimary.Context;
            // The primary group may have been evaluated frames ago; ships and targets gone since must not reach
            // telemetry or allied markers.
            _lastContext.ForgetGone(IsEntityGone);
            LastSnapshot = ToFleetSnapshot(_cyclePrimary.Context.Snapshot,
                _ships.Count + (_cyclePatrolShip == null ? 0 : 1) + (_cyclePathfinderShip == null ? 0 : 1) +
                (_cycleStealthScout == null ? 0 : 1));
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
            AddBackIfAlive(_cycleStealthScout);
        }

        /// <summary>
        /// The primary group's snapshot with the whole fleet's ship count, for telemetry and the economy. It leaves
        /// <see cref="EnemyStrategicSnapshot.StrengthRatio"/> and <see cref="EnemyStrategicSnapshot.MustSpend"/> at their
        /// defaults, which <see cref="IsFightingUnequal"/> reads: passing them changes production.
        /// </summary>
        internal static EnemyStrategicSnapshot ToFleetSnapshot(EnemyStrategicSnapshot snapshot, int ownShipCount) =>
            new EnemyStrategicSnapshot(snapshot.VictoryCondition, snapshot.Difficulty,
                ownShipCount,
                snapshot.EnemyShipCount, snapshot.OwnedCapturableZoneCount,
                snapshot.FleetAdvantage, snapshot.BaseThreatRatio, snapshot.HasCaptureTarget,
                snapshot.HasEnemyBaseTarget, snapshot.HasOwnBase, snapshot.HasThreatenedSite,
                snapshot.LocalAdvantage, snapshot.HasLocalThreat, snapshot.HasRaidTarget,
                snapshot.IsRegrouped, snapshot.HasStationPressure, snapshot.HasSafeRetreat,
                snapshot.HasEconomyRaidTarget, snapshot.LocalRaw, snapshot.FleetRaw,
                snapshot.RecoveryMode, snapshot.IsStationCritical, snapshot.HasGuardSite, snapshot.IsCenterGuardGoal,
                snapshot.CanAssaultBase, snapshot.CanHuntFleet, snapshot.HasSecuredCenter, snapshot.CanDisengage,
                snapshot.RaidWhenBehind, snapshot.IsLateGame, snapshot.HasReachedRetreatPoint,
                snapshot.TradeCorrection);

        /// <summary>The patrol, pathfinder and stealth scout ships count as own ships again once the groups are allocated.</summary>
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
            _recorder.Scuttle(ship, health.Hull);
            // Hull strike damage goes straight to the hull; twice the remaining hull and shields ends the ship.
            ship.GetFacade<IDamageableFacade>().ApplyDamage(2f * (health.Hull + health.Shields) + 1f,
                _defaults.HullStrikeDamage, 0);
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

        private void PublishDecision(EnemyStrategicDecision decision, int bodyCount, int rallyingCount)
        {
            bool hasChanged = !_hasDecision ||
                LastDecision.State != decision.State ||
                LastDecision.CommittedShipCount != decision.CommittedShipCount ||
                LastDecision.Reason != decision.Reason;
            LastDecision = decision;
            _hasDecision = true;
            _recorder.Decision(hasChanged, decision, LastSnapshot, bodyCount, rallyingCount, _lastContext, _actionReason,
                _recoveryStartedAt < 0f ? 0f : BattleClock.CurrentElapsed - _recoveryStartedAt, _cyclePrimary);
            if (!hasChanged)
            {
                return;
            }

            if (DiagnosticsSwitches.DetailedConsoleLogs)
            {
                Debug.Log(
                $"[EnemyAI] BattleTime={BattleClock.CurrentElapsed:F1}, Player={_owner.Id}:{FactionLogKeys.Get(_owner.Faction)}, Difficulty={_owner.Difficulty}, " +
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
