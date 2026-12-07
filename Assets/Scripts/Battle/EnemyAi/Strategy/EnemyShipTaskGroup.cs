using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using UnityEngine;
using GameEntity = EmpireAtWar.Battle.Entities.IEntity;

namespace EmpireAtWar.Battle.EnemyAi
{
    public sealed class EnemyShipTaskGroup
    {
        /// <summary>A group asks for one reinforcement drop beside a ship fighting on its way at most this often (D3).</summary>
        public const float DROP_REQUEST_INTERVAL = 30f;
        /// <summary>One order-count row per group this often (W57).</summary>
        public const float ORDER_REPORT_INTERVAL = 60f;

        private static int _nextGroupId;
        private readonly int _groupId = ++_nextGroupId;
        private bool _hasDecision;
        private int _executedShipCount = -1;
        private readonly bool _unbuiltMinesOnly;
        private float _nextDropRequestAt = float.NegativeInfinity;
        /// <summary>
        /// A team request was dropped for a pull-back or a lost fight; it is taken up again once the group reached its
        /// retreat point or its local fight is over.
        /// </summary>
        private bool _requestPaused;
        private float _nextOrderReportAt = float.NegativeInfinity;
        private int _reportedOrders;
        // The team request answered last cycle (shipLost telemetry): none, allyDefense, intercept or hold.
        private string _answer = "none";
        /// <summary>Stable id of this group for its whole life, also across an empty cycle (W49, W57).</summary>
        public int Id => _groupId;
        public List<IShipEntity> Ships { get; } = new List<IShipEntity>();
        public EnemyStrategicContextBuilder ContextBuilder { get; }
        public EnemyStrategicDecisionModel DecisionModel { get; }
        public EnemyTaskForceExecutor Executor { get; }
        /// <summary>Hit-and-run cycle of the group's strike ships against a hostile big ship.</summary>
        public EnemyStrikeCycleAssessor StrikeCycle { get; }
        public bool IsCaptureDetachment { get; }
        public bool IsMainForce { get; set; }
        public EnemyStrategicContext Context { get; private set; }
        public EnemyStrategicDecision Decision { get; private set; }
        public bool HasMarkerRequest { get; private set; }
        /// <summary>Point of the request the group answers this cycle (intercept: the armada; defend: the asset).</summary>
        public Vector3? MarkerPoint { get; private set; }
        /// <summary>
        /// The main force answers an allied station's defense request or a hostile armada: the allocator leaves its
        /// ships alone until the answer ends.
        /// </summary>
        public bool IsAnsweringTeam { get; private set; }
        /// <summary>The allied AI whose pressured station this main force defends; None otherwise (2026-11-29 F3).</summary>
        public PlayerId AllyDefenseRequester { get; private set; }
        public float RecoveryStartedAt { get; private set; } = -1f;
        public float NoViableCaptureSince { get; internal set; } = -1f;
        /// <summary>A station was lost: only defend or gather until the turtle time ends (no raid, capture or move out).</summary>
        public bool Turtle { get; set; }
        /// <summary>
        /// W48 last stand: the whole fleet gathers at one team station and only defends it, guards it or fights what is
        /// in front of it; no capture, raid, hunt, assault or answered request.
        /// </summary>
        public bool LastStand { get; set; }

        public EnemyShipTaskGroup(EnemyStrategicContextBuilder contextBuilder,
            EnemyStrategicDecisionModel decisionModel, EnemyTaskForceExecutor executor,
            EnemyStrikeCycleAssessor strikeCycle, bool isCaptureDetachment = false, bool unbuiltMinesOnly = false)
        {
            StrikeCycle = strikeCycle;
            ContextBuilder = contextBuilder;
            DecisionModel = decisionModel;
            Executor = executor;
            IsCaptureDetachment = isCaptureDetachment;
            _unbuiltMinesOnly = unbuiltMinesOnly;
        }

        public void Evaluate(ISet<string> reservedObjectives, float now)
        {
            ContextBuilder.Group.GroupId = _groupId;
            ContextBuilder.CommittedBody = Executor.Body;
            ContextBuilder.AssaultUnderWay = _hasDecision && Decision.State == EnemyStrategicState.AssaultBase;
            ContextBuilder.StrikeCycleShips = StrikeCycle.Strikers;
            Context = ContextBuilder.Build(Ships, reservedObjectives, preferStrategicObjectives: IsMainForce,
                unbuiltMinesOnly: _unbuiltMinesOnly);
            RecordLosses();
            UpdateStrikeCycle(now);
            if (Context.Snapshot.HasCaptureTarget)
                NoViableCaptureSince = -1f;
            else if (NoViableCaptureSince < 0f) NoViableCaptureSince = now;
            EnemyStrategicDecision next = DecisionModel.Evaluate(Context.Snapshot, IsCaptureDetachment, now: now, commit: false);
            if (IsMainForce && next.State == EnemyStrategicState.CaptureZone)
                next = new EnemyStrategicDecision(next.Reason, next.State, Ships.Count);
            // G1 (2026-11-30): no ship-count gate. Offense rules already need fleet strength from the damage matrix;
            // counting ships kept a 13-capital ally at the center for 30 min while its human ally sieged a base.
            bool canAssemble = Executor.CanAssemble(next, Context);
            Context.AssaultGate += $";canAssemble={canAssemble}";
            Context.AssaultGate += System.FormattableString.Invariant($";assaultRetryIn={DecisionModel.AssaultRetrySeconds(now):F0}");
            next = DecisionModel.Evaluate(Context.Snapshot, IsCaptureDetachment, allowOffense: canAssemble, now: now);
            if (IsMainForce && next.State == EnemyStrategicState.CaptureZone)
                next = new EnemyStrategicDecision(next.Reason, next.State, Ships.Count);
            TacticalMarker request = ContextBuilder.AlliedMarkers == null ? null :
                ContextBuilder.AlliedMarkers.SelectRequest(Context, Context.Snapshot.RecoveryMode);
            if (request != null && request.Type != TacticalMarkerType.Retreat &&
                !ContextBuilder.IsMarkerApproachSafe(request.Point)) request = null;
            string requestReason = null;
            GameEntity requestTarget = null;
            AllyDefenseRequester = PlayerId.None;
            bool allyDefense = false;
            if (request == null && IsMainForce)
            {
                request = ContextBuilder.SelectAllyDefenseRequest(out requestTarget);
                allyDefense = request != null;
                if (allyDefense) requestReason = "Answering an allied station under pressure.";
            }
            if (request == null && IsMainForce)
                request = ContextBuilder.SelectArmadaResponse(next.State, out requestReason);
            // W47 AllyCombined: a free main force joins an allied player's combined zone strike.
            if (request == null && IsMainForce)
                request = ContextBuilder.SelectAllyZoneStrike(next.State, out requestReason);
            // User 2026-12-07: the fleet pushes with its human ally once the ally's fleet fights and the team wins there.
            if (request == null && IsMainForce)
                request = ContextBuilder.SelectHumanAllyPush(next.State, out requestReason, out requestTarget);
            // N3 (2026-11-30 battle): a group that meets another armada on its way changes goal: it fights that force
            // (or the decision pulls it back) and takes the request up again once the fight is over.
            // User 2026-12-04: an allied station under the larger threat is not dropped for a smaller fight elsewhere
            // (66 of 89 decisions deferred while 29-31 hostile ships sieged the human station).
            if (request != null && request.Type != TacticalMarkerType.Retreat && IsFightingElsewhere(request.Point) &&
                !(allyDefense && ContextBuilder.IsAllyDefenseThreatLarger(request.Sender)))
            {
                Context.AssaultGate += ";requestDeferred=localFight";
                request = null;
                requestReason = null;
                requestTarget = null;
                allyDefense = false;
            }
            // Battle 20261207_171735: a group defending its ally's station flipped Hold ↔ RetreatValue every 1–20 s
            // (9 flips in 40 s), turning every ship each time. After a pull-back the request waits until the group
            // reached its retreat point or its local fight is over.
            if (_requestPaused && (Context.Snapshot.HasReachedRetreatPoint || !Context.Snapshot.HasLocalThreat))
                _requestPaused = false;
            if (request != null && request.Type != TacticalMarkerType.Retreat && _requestPaused)
            {
                Context.AssaultGate += ";requestDeferred=pullBackPause";
                request = null;
                requestReason = null;
                requestTarget = null;
                allyDefense = false;
            }
            // Spectator battle 20261205_182225: a group losing its fight took a team request and held (Hold) instead of
            // pulling back. Its own pull-back goes first; only a retreat request is still taken.
            if (request != null && request.Type != TacticalMarkerType.Retreat &&
                IsPullingBack(next.State, DecisionModel.Bypass))
            {
                Context.AssaultGate += ";requestDeferred=pullBack";
                _requestPaused = true;
                request = null;
                requestReason = null;
                requestTarget = null;
                allyDefense = false;
            }
            // Spectator 20261207_161230: 87 ships died holding an intercept ("the team's ships beat the armada") while
            // their own local fight, allies there included, rated 0.5–1. A lost local fight drops an intercept like a
            // capture fight; an ally's station defense keeps its own rule (user 2026-12-07: on hold).
            if (request != null && request.Type == TacticalMarkerType.Attack && !allyDefense &&
                Context.Snapshot.HasLocalThreat && EnemyStrategicDecisionModel.IsCaptureFightLost(Context.Snapshot.LocalRaw))
            {
                Context.AssaultGate += ";requestDeferred=lostFight";
                _requestPaused = true;
                request = null;
                requestReason = null;
                requestTarget = null;
            }
            if (Turtle && request != null && request.Type != TacticalMarkerType.Retreat) request = null;
            if (LastStand) request = null;
            IsAnsweringTeam = request != null && requestReason != null;
            _answer = request == null ? "none" : allyDefense ? "allyDefense" :
                request.Type == TacticalMarkerType.Attack ? "intercept" : "hold";
            if (IsAnsweringTeam && allyDefense) AllyDefenseRequester = request.Sender;
            if (Turtle && next.State is not (EnemyStrategicState.DefendBase or EnemyStrategicState.Hold or
                    EnemyStrategicState.RebuildFleet or EnemyStrategicState.RetreatValue))
                next = new EnemyStrategicDecision("Turtle: a station was lost; the fleet gathers at home.",
                    EnemyStrategicState.Hold, Ships.Count);
            if (LastStand && !IsLastStandState(next.State))
                next = new EnemyStrategicDecision("Last stand: the weak fleet gathers at the team station.",
                    EnemyStrategicState.GuardSite, Ships.Count);
            if (request != null)
            {
                next = new EnemyStrategicDecision(requestReason ?? $"Accepted allied {request.Type} request.",
                    request.Type == TacticalMarkerType.Retreat ? EnemyStrategicState.RetreatValue :
                    EnemyStrategicState.Hold, Ships.Count);
            }
            // X2: a steady Hold or Rebuild executes again when ships joined or left, so a new ship gets the hold order.
            bool execute = HasMarkerRequest || !_hasDecision || Decision.State != next.State ||
                next.State != EnemyStrategicState.Hold && next.State != EnemyStrategicState.RebuildFleet ||
                Ships.Count != _executedShipCount;
            HasMarkerRequest = request != null;
            MarkerPoint = request != null ? request.Point : (Vector3?)null;
            Context.StateHeldSeconds = DecisionModel.StateHeldSeconds;
            string group = _groupId.ToString();
            // An allied request, a rally, a turtle or any state that is no fight ends the cycle (G10, G13).
            if (StrikeCycle.IsActive && (request != null || !IsStrikeState(next.State)))
            {
                StrikeCycle.Stop("state", now);
                RecordStrikeCycle();
            }
            StrikeCycle.Apply(Context);
            if (!_hasDecision || Decision.State != next.State)
                ContextBuilder.RecordStabilityEvent("stateSwitch", System.FormattableString.Invariant(
                    $"group={group}; from={(_hasDecision ? Decision.State.ToString() : "none")}; to={next.State}; localRaw={Context.Snapshot.LocalRaw:F3}; localSmoothed={Context.Snapshot.LocalAdvantage:F3}; heldSeconds={DecisionModel.StateHeldSeconds:F1}; bypass={DecisionModel.Bypass}; bestScore={DecisionModel.BestScore:F3}; runnerUp={DecisionModel.RunnerUpScore:F3}"));
            else if (DecisionModel.SwitchHeld)
                ContextBuilder.RecordStabilityEvent("stateSwitchHeld", System.FormattableString.Invariant(
                    $"group={group}; current={Decision.State}; blocked={DecisionModel.BlockedState}; scoreGap={DecisionModel.BestScore - DecisionModel.RunnerUpScore:F3}; heldSeconds={DecisionModel.StateHeldSeconds:F1}"));
            if (next.State == EnemyStrategicState.AssaultBase && (!_hasDecision || Decision.State != next.State))
                ContextBuilder.LocalFight.RestartFight();
            Decision = next;
            _hasDecision = true;
            if (Context.Snapshot.RecoveryMode && RecoveryStartedAt < 0f) RecoveryStartedAt = now;
            if (!Context.Snapshot.RecoveryMode) RecoveryStartedAt = -1f;
            // G5: the main force assaulting a station joins its team's assault plan; anything else leaves it.
            if (IsMainForce && request == null && Decision.State == EnemyStrategicState.AssaultBase)
                ContextBuilder.UpdateTeamAssault(Context, now);
            else if (IsMainForce) ContextBuilder.LeaveTeamAssault();
            if (request != null)
                Executor.ExecuteMarker(request,
                    requestTarget ?? (ContextBuilder.AlliedMarkers != null &&
                    ContextBuilder.AlliedMarkers.TryGetAttackTarget(request, out var attackTarget) ? attackTarget : null),
                    Context, requestReason);
            else if (IsMainForce && Decision.State == EnemyStrategicState.Hold && !Context.Snapshot.IsRegrouped)
                Executor.Rally(Context);
            else if (execute) Executor.Execute(Decision, Context, now);
            if (request != null || execute) _executedShipCount = Ships.Count;
            foreach (string row in Executor.TargetSwitches)
                ContextBuilder.RecordStabilityEvent("objectiveSwitch", $"group={group}; " + row);
            Executor.TargetSwitches.Clear();
            EnemyCaptureObjective executedObjective = Decision.State == EnemyStrategicState.CaptureZone &&
                Executor.BodyCount > 0 ? Context.CaptureObjective : null;
            // X9: a force holding while its body assembles is not stalled on its capture.
            ContextBuilder.ReportCaptureExecution(Executor.IsAssemblingCapture ? null : executedObjective, now);
            if (executedObjective != null) reservedObjectives.Add(executedObjective.Id);
        }

        /// <summary>
        /// N3: the group has a local threat that is not part of the request: farther from the request point than the
        /// request radius plus the fleet cohesion radius (an ally station's attackers stand within the request radius).
        /// </summary>
        private bool IsFightingElsewhere(Vector3 requestPoint)
        {
            GameEntity threat = Context.LocalThreatTarget;
            if (!Context.Snapshot.HasLocalThreat || threat == null || threat.Status.IsDestroyed ||
                !threat.TryGetFacade(out IEntityTransformFacade transform)) return false;
            Vector3 offset = transform.Transform.position - requestPoint;
            offset.y = 0f;
            return offset.magnitude > AllyAiMarkerRange.REQUEST_RADIUS + FleetCohesion.RADIUS;
        }

        /// <summary>
        /// Rates the hit-and-run cycle before the decision: a running cycle keeps the group from disengaging. The
        /// group is in a fight when its last state was one, or when hostiles near it outmatch it (the decision then
        /// fights in place or disengages).
        /// </summary>
        private void UpdateStrikeCycle(float now)
        {
            EnemyStrategicSnapshot snapshot = Context.Snapshot;
            bool outmatched = snapshot.OwnShipCount > 0 && snapshot.HasLocalThreat && snapshot.LocalAdvantage <=
                EnemyAiDifficultyProfile.Get(snapshot.Difficulty).RetreatAdvantage;
            bool inFight = !LastStand && !HasMarkerRequest &&
                (_hasDecision && IsStrikeState(Decision.State) || outmatched);
            StrikeCycle.Update(Context, inFight, now);
            if (StrikeCycle.PhaseChanged) RecordStrikeCycle();
            Context.Snapshot = snapshot.WithStrikePhase(StrikeCycle.Phase);
        }

        /// <summary>One <c>shipLost</c> row per group ship lost since the last cycle, with the task it died on.</summary>
        private void RecordLosses()
        {
            EnemyLocalFightBuilder fight = ContextBuilder.LocalFight;
            foreach ((long id, UnitTypeId type) in fight.LostShips)
                ContextBuilder.RecordStabilityEvent("shipLost", System.FormattableString.Invariant(
                    $"group={_groupId}; ship={id}; type={type}; state={(_hasDecision ? Decision.State.ToString() : "none")}; answer={_answer}; inFight={Context.Snapshot.HasLocalThreat}; localRaw={Context.Snapshot.LocalRaw:F3}; startRaw={fight.FightStartRaw:F3}"));
        }

        private void RecordStrikeCycle() =>
            ContextBuilder.RecordStabilityEvent("strikeCycle", System.FormattableString.Invariant(
                $"group={_groupId};phase={StrikeCycle.Phase};strikers={StrikeCycle.Strikers.Count};target={(StrikeCycle.Target == null ? 0 : StrikeCycle.Target.Id)};reason={StrikeCycle.Reason}"));

        /// <summary>States in which a group fights a hostile big ship: station defense, a local fight, a hunt or an assault.</summary>
        private static bool IsStrikeState(EnemyStrategicState state) =>
            state is EnemyStrategicState.DefendBase or EnemyStrategicState.EngageLocal or
                EnemyStrategicState.HuntFleet or EnemyStrategicState.AssaultBase;

        /// <summary>W48: under a last stand the fleet only defends the station, guards its gather point or fights locally.</summary>
        /// <summary>The decision pulls the group out of a fight it loses (disengage or a losing fight).</summary>
        internal static bool IsPullingBack(EnemyStrategicState state, string bypass) =>
            state == EnemyStrategicState.RetreatValue && bypass is "disengage" or "losingFight";

        internal static bool IsLastStandState(EnemyStrategicState state) =>
            state is EnemyStrategicState.DefendBase or EnemyStrategicState.GuardSite or
                EnemyStrategicState.EngageLocal or EnemyStrategicState.RebuildFleet;

        /// <summary>
        /// A strike ship lost in a hit-and-run cycle asks for one reinforcement drop at the safe point of the cycle, at
        /// most once per <see cref="DROP_REQUEST_INTERVAL"/>. False before the first decision.
        /// </summary>
        public bool TryRequestReinforcementDrop(float now, out Vector3 point)
        {
            point = default;
            if (Context == null || now < _nextDropRequestAt ||
                !StrikeCycle.TryTakeLostStriker(out point))
                return false;
            _nextDropRequestAt = now + DROP_REQUEST_INTERVAL;
            return true;
        }

        /// <summary>Orders this group's executor passed on since the last report; one report per <see cref="ORDER_REPORT_INTERVAL"/> (W57).</summary>
        public bool TryTakeOrderReport(float now, out int orders)
        {
            orders = 0;
            if (now < _nextOrderReportAt) return false;
            bool first = float.IsNegativeInfinity(_nextOrderReportAt);
            _nextOrderReportAt = now + ORDER_REPORT_INTERVAL;
            orders = Executor.IssuedOrderCount - _reportedOrders;
            _reportedOrders = Executor.IssuedOrderCount;
            return !first;
        }
    }
}
