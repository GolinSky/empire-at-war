using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    public sealed class EnemyShipTaskGroup
    {
        /// <summary>A group asks for one reinforcement drop beside a ship fighting on its way at most this often (D3).</summary>
        public const float DROP_REQUEST_INTERVAL = 30f;
        /// <summary>One order-count row per group this often (W57).</summary>
        public const float ORDER_REPORT_INTERVAL = 60f;
        /// <summary>One groupRoster row per group this often: its ships by fleet job and grade.</summary>
        public const float ROSTER_REPORT_INTERVAL = 60f;

        private readonly int _groupId;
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
        private float _nextRosterReportAt = float.NegativeInfinity;
        // The team request answered last cycle (shipLost telemetry): none, allyDefense, intercept or hold.
        private EnemyTeamAnswerKind _answer = EnemyTeamAnswerKind.None;
        private EnemyGroupRole _role;
        private EnemyGroupRecorder _recorder;
        private readonly EnemyFlagshipWait _flagshipWait = new EnemyFlagshipWait();
        /// <summary>Stable id of this group for its whole life, also across an empty cycle (W49, W57).</summary>
        public int Id => _groupId;
        public List<IShipEntity> Ships { get; } = new();
        public EnemyStrategicContextBuilder ContextBuilder { get; }
        public EnemyStrategicDecisionModel DecisionModel { get; }
        public EnemyTaskForceExecutor Executor { get; }
        /// <summary>Hit-and-run cycle of the group's strike ships against a hostile big ship.</summary>
        public EnemyStrikeCycleAssessor StrikeCycle { get; }
        public bool IsCaptureDetachment { get; }
        public bool IsMainForce { get; }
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
        public EnemyShipTaskGroup(int id, EnemyStrategicContextBuilder contextBuilder,
            EnemyStrategicDecisionModel decisionModel, EnemyTaskForceExecutor executor,
            EnemyStrikeCycleAssessor strikeCycle, bool isCaptureDetachment = false, bool unbuiltMinesOnly = false,
            bool isMainForce = false)
        {
            _groupId = id;
            IsMainForce = isMainForce;
            StrikeCycle = strikeCycle;
            ContextBuilder = contextBuilder;
            DecisionModel = decisionModel;
            Executor = executor;
            IsCaptureDetachment = isCaptureDetachment;
            _unbuiltMinesOnly = unbuiltMinesOnly;
        }

        // Built on the first row, when the old rows first read ContextBuilder: a group that writes no row needs no builder.
        private EnemyGroupRecorder Recorder => _recorder ??= new EnemyGroupRecorder(ContextBuilder.Owner);

        /// <summary>
        /// One decision cycle, in layers: the group's own state, then a team answer that may take the group over, then
        /// its role (turtle, last stand) that may veto; the result is acted on and reported.
        /// </summary>
        public void Evaluate(ISet<string> reservedObjectives, float now, EnemyGroupRole role)
        {
            BuildContext(reservedObjectives, now, role);
            EnemyStrategicDecision next = DecideOwnState(now);
            EnemyTeamRequest request = VetoRequest(AnswerTeam(next.State));
            RecordAnswer(request);
            next = ApplyRole(next);
            if (request != null)
            {
                next = request.Answer.Decide(request, Ships.Count);
            }

            bool execute = CommitDecision(next, request, now);
            Act(request, execute, now);
            ReportExecution(reservedObjectives, now);
        }

        private void BuildContext(ISet<string> reservedObjectives, float now, EnemyGroupRole role)
        {
            _role = role;
            bool assaultUnderWay = _hasDecision && Decision.State == EnemyStrategicState.AssaultBase;
            EnemyGroupCycleInput cycle = new EnemyGroupCycleInput(_groupId, Executor.Body, StrikeCycle.Strikers,
                assaultUnderWay, assaultUnderWay ? DecisionModel.StateHeldSeconds : 0f);
            Context = ContextBuilder.Build(Ships, reservedObjectives, preferStrategicObjectives: IsMainForce,
                unbuiltMinesOnly: _unbuiltMinesOnly, cycle: cycle);
            RecordLosses();
            UpdateStrikeCycle(now);
            if (Context.Snapshot.HasCaptureTarget)
            {
                NoViableCaptureSince = -1f;
            }
            else if (NoViableCaptureSince < 0f)
            {
                NoViableCaptureSince = now;
            }
        }

        /// <summary>The state machine's own decision: a dry run for the assembly gate, then the committed one.</summary>
        private EnemyStrategicDecision DecideOwnState(float now)
        {
            EnemyStrategicDecision next = CommitCaptureShips(
                DecisionModel.Evaluate(Context.Snapshot, IsCaptureDetachment, now: now, commit: false));
            // G1 (2026-11-30): no ship-count gate. Offense rules already need fleet strength from the damage matrix;
            // counting ships kept a 13-capital ally at the center for 30 min while its human ally sieged a base.
            bool canAssemble = Executor.CanAssemble(next, Context);
            // P4: an offensive start waits for the main force's flagship (bounded; never under station defense).
            if (_flagshipWait.Holds(IsOffensiveStart(next.State),
                    Context.Snapshot.HasStationPressure || Context.Snapshot.IsStationCritical, Ships, _role.Flagship,
                    now))
            {
                canAssemble = false;
            }

            RecordFlagshipWait(next.State);
            EnemyAssaultGateText.CanAssemble(Context, canAssemble);
            EnemyAssaultGateText.AssaultRetry(Context, DecisionModel.AssaultRetrySeconds(now));
            return CommitCaptureShips(
                DecisionModel.Evaluate(Context.Snapshot, IsCaptureDetachment, allowOffense: canAssemble, now: now));
        }

        /// <summary>P4: <paramref name="next"/> is an offensive state (assault, hunt, raid) the group is not in yet.</summary>
        private bool IsOffensiveStart(EnemyStrategicState next) =>
            IsOffensive(next) && !(_hasDecision && IsOffensive(Decision.State));

        private static bool IsOffensive(EnemyStrategicState state) =>
            state is EnemyStrategicState.AssaultBase or EnemyStrategicState.HuntFleet or
                EnemyStrategicState.RaidStructures;

        /// <summary>One <c>flagshipWait</c> row per start and per end of a wait.</summary>
        private void RecordFlagshipWait(EnemyStrategicState next)
        {
            if (_flagshipWait.Started)
            {
                Recorder.FlagshipWait(_groupId, "start", "none", _flagshipWait.RowFlagship, next,
                    _flagshipWait.WaitedSeconds);
            }

            if (_flagshipWait.EndReason != null)
            {
                Recorder.FlagshipWait(_groupId, "end", _flagshipWait.EndReason, _flagshipWait.RowFlagship, next,
                    _flagshipWait.WaitedSeconds);
            }
        }

        /// <summary>The main force takes a capture with every ship.</summary>
        private EnemyStrategicDecision CommitCaptureShips(EnemyStrategicDecision decision) =>
            IsMainForce && decision.State == EnemyStrategicState.CaptureZone
                ? new EnemyStrategicDecision(decision.Reason, decision.State, Ships.Count)
                : decision;

        /// <summary>The first request of the group kind's answers, unless the group's own situation defers it.</summary>
        private EnemyTeamRequest AnswerTeam(EnemyStrategicState planned) =>
            DeferTeamRequest(SelectTeamRequest(planned), planned);

        /// <summary>The facts other code reads while the group answers (allocator, rally, shipLost telemetry).</summary>
        private void RecordAnswer(EnemyTeamRequest request)
        {
            IsAnsweringTeam = request != null && request.Answer.IsTeamAnswer;
            _answer = request == null ? EnemyTeamAnswerKind.None : request.Answer.Kind(request);
            AllyDefenseRequester = request == null ? PlayerId.None : request.Answer.Requester(request);
        }

        /// <summary>A turtle gathers at home; a last stand gathers at the team station.</summary>
        private EnemyStrategicDecision ApplyRole(EnemyStrategicDecision next)
        {
            if (_role.IsTurtle && !EnemyGroupStateList.Turtle.Allows(next.State))
            {
                next = new EnemyStrategicDecision("Turtle: a station was lost; the fleet gathers at home.",
                    EnemyStrategicState.Hold, Ships.Count);
            }

            if (_role.IsLastStand && !EnemyGroupStateList.LastStand.Allows(next.State))
            {
                next = new EnemyStrategicDecision("Last stand: the weak fleet gathers at the team station.",
                    EnemyStrategicState.GuardSite, Ships.Count);
            }

            return next;
        }

        /// <summary>
        /// Takes <paramref name="next"/> as the group's decision: marker facts, strike cycle stop, state-switch rows,
        /// recovery stamps. True when the decision must be executed again.
        /// </summary>
        private bool CommitDecision(EnemyStrategicDecision next, EnemyTeamRequest request, float now)
        {
            // X2: a steady Hold or Rebuild executes again when ships joined or left, so a new ship gets the hold order.
            bool execute = HasMarkerRequest || !_hasDecision || Decision.State != next.State ||
                next.State != EnemyStrategicState.Hold && next.State != EnemyStrategicState.RebuildFleet ||
                Ships.Count != _executedShipCount;
            HasMarkerRequest = request != null;
            MarkerPoint = request != null ? request.Marker.Point : (Vector3?)null;
            Context.StateHeldSeconds = DecisionModel.StateHeldSeconds;
            // An allied request, a rally, a turtle or any state that is no fight ends the cycle (G10, G13).
            if (StrikeCycle.IsActive && (request != null || !IsStrikeState(next.State)))
            {
                StrikeCycle.Stop("state", now);
                RecordStrikeCycle();
            }
            StrikeCycle.Apply(Context);
            bool entersAssault = next.State == EnemyStrategicState.AssaultBase &&
                (!_hasDecision || Decision.State != next.State);
            bool restartsFight = ContextBuilder.LocalFight.NoteAssault(
                next.State == EnemyStrategicState.AssaultBase, now);
            RecordStateSwitch(next, entersAssault ? restartsFight ? "restart" : "keep" : "none");

            Decision = next;
            _hasDecision = true;
            if (Context.Snapshot.RecoveryMode && RecoveryStartedAt < 0f)
            {
                RecoveryStartedAt = now;
            }

            if (!Context.Snapshot.RecoveryMode)
            {
                RecoveryStartedAt = -1f;
            }

            return execute;
        }

        /// <param name="fightStart">On an entry into AssaultBase: <c>restart</c> or <c>keep</c> (the fight start rating); else <c>none</c>.</param>
        private void RecordStateSwitch(EnemyStrategicDecision next, string fightStart)
        {
            if (!_hasDecision || Decision.State != next.State)
            {
                Recorder.StateSwitch(_groupId, _hasDecision, Decision.State, next.State, Context, DecisionModel,
                    fightStart);
            }
            else if (DecisionModel.SwitchHeld)
            {
                Recorder.StateSwitchHeld(_groupId, Decision.State, DecisionModel);
            }
        }

        /// <summary>Orders for the decision: the team assault plan, then the request, a rally or the state.</summary>
        private void Act(EnemyTeamRequest request, bool execute, float now)
        {
            // P4: the body of every order forms around the main force's flagship (none for other groups).
            Executor.SetLeader(_role.Flagship);
            // G5: the main force assaulting a station joins its team's assault plan; anything else leaves it.
            if (IsMainForce && request == null && Decision.State == EnemyStrategicState.AssaultBase)
            {
                ContextBuilder.TeamAssault.Update(Context, now);
            }
            else if (IsMainForce)
            {
                ContextBuilder.TeamAssault.Leave();
            }

            if (request != null)
            {
                request.Answer.Execute(Executor, request, Context);
            }
            else if (IsMainForce && Decision.State == EnemyStrategicState.Hold && !Context.Snapshot.IsRegrouped)
            {
                Executor.Rally(Context);
            }
            else if (execute)
            {
                Executor.Execute(Decision, Context, now);
            }

            if (request != null || execute)
            {
                _executedShipCount = Ships.Count;
            }
        }

        /// <summary>Objective switch rows and the capture the group executed this cycle.</summary>
        private void ReportExecution(ISet<string> reservedObjectives, float now)
        {
            string group = _groupId.ToString();
            foreach (string row in Executor.TargetSwitches)
            {
                Recorder.ObjectiveSwitch(group, row);
            }

            Executor.TargetSwitches.Clear();
            EnemyCaptureObjective executedObjective = Decision.State == EnemyStrategicState.CaptureZone &&
                Executor.BodyCount > 0 ? Context.CaptureObjective : null;
            // X9: a force holding while its body assembles is not stalled on its capture.
            ContextBuilder.Capture.ReportCaptureExecution(Executor.IsAssemblingCapture ? null : executedObjective, now);
            if (executedObjective != null)
            {
                reservedObjectives.Add(executedObjective.Id);
            }
        }

        private EnemyTeamRequest SelectTeamRequest(EnemyStrategicState planned)
        {
            // Every group: an accepted allied marker. The main force then: ally defense, armada, allied zone strike,
            // human push. The first request wins; later answers are not asked.
            float now = BattleClock.CurrentElapsed;
            foreach (EnemyTeamAnswer answer in ContextBuilder.TeamAnswersFor(IsMainForce))
            {
                EnemyTeamRequest request = answer.Select(Context, planned, now);
                if (request != null)
                {
                    return request;
                }
            }
            return null;
        }

        /// <summary>
        /// The group's own situation defers a request, in this order: a local fight away from it (unless its answer
        /// keeps it), the pause after a pull-back, a pull-back (pauses), a fight the answer drops (pauses). The pause
        /// ends once the group reached its retreat point or its local fight is over.
        /// </summary>
        private EnemyTeamRequest DeferTeamRequest(EnemyTeamRequest request, EnemyStrategicState planned)
        {
            if (_requestPaused && IsPullBackOver())
            {
                _requestPaused = false;
            }
            if (request == null || !request.Answer.CanDefer(request))
            {
                return request;
            }
            if (IsFightingElsewhere(request.Marker.Point) && !request.Answer.KeepsDespiteLocalFight(request))
            {
                return Defer("localFight", pause: false);
            }
            if (_requestPaused)
            {
                return Defer("pullBackPause", pause: false);
            }
            if (IsPullingBack(planned, DecisionModel.Bypass))
            {
                return Defer("pullBack", pause: true);
            }
            if (request.Answer.DefersForLostFight(request, Context.Snapshot))
            {
                return Defer("lostFight", pause: true);
            }
            return request;
        }

        private EnemyTeamRequest Defer(string reason, bool pause)
        {
            EnemyAssaultGateText.RequestDeferred(Context, reason);
            if (pause)
            {
                _requestPaused = true;
            }
            return null;
        }

        /// <summary>The role vetoes requests: a last stand drops every request; a turtle drops all but a retreat.</summary>
        private EnemyTeamRequest VetoRequest(EnemyTeamRequest request)
        {
            if (request == null || _role.IsLastStand)
            {
                return null;
            }
            if (_role.IsTurtle && !request.IsRetreat)
            {
                return null;
            }
            return request;
        }

        private bool IsPullBackOver() =>
            Context.Snapshot.HasReachedRetreatPoint || !Context.Snapshot.HasLocalThreat;

        /// <summary>
        /// N3: the group has a local threat that is not part of the request: farther from the request point than the
        /// request radius plus the fleet cohesion radius (an ally station's attackers stand within the request radius).
        /// </summary>
        private bool IsFightingElsewhere(Vector3 requestPoint)
        {
            IEntity threat = Context.LocalThreatTarget;
            if (!Context.Snapshot.HasLocalThreat || threat == null || threat.Status.IsDestroyed ||
                !threat.TryGetFacade(out IEntityTransformFacade transform))
            {
                return false;
            }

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
            bool inFight = !_role.IsLastStand && !HasMarkerRequest &&
                (_hasDecision && IsStrikeState(Decision.State) || outmatched);
            StrikeCycle.Update(Context, inFight, now, _role.Flagship);
            if (StrikeCycle.PhaseChanged)
            {
                RecordStrikeCycle();
            }

            Context.Snapshot = snapshot.WithStrikePhase(StrikeCycle.Phase);
        }

        /// <summary>One <c>shipLost</c> row per group ship lost since the last cycle, with the task it died on.</summary>
        private void RecordLosses()
        {
            EnemyLocalFightBuilder fight = ContextBuilder.LocalFight;
            foreach ((long id, UnitTypeId type) in fight.LostShips)
            {
                Recorder.ShipLost(_groupId, id, type, _hasDecision, Decision.State, _answer, Context, fight);
            }
        }

        private void RecordStrikeCycle() => Recorder.StrikeCycle(_groupId, StrikeCycle);

        /// <summary>States in which a group fights a hostile big ship: station defense, a local fight, a hunt or an assault.</summary>
        private static bool IsStrikeState(EnemyStrategicState state) =>
            state is EnemyStrategicState.DefendBase or EnemyStrategicState.EngageLocal or
                EnemyStrategicState.HuntFleet or EnemyStrategicState.AssaultBase;

        /// <summary>The decision pulls the group out of a fight it loses (disengage or a losing fight).</summary>
        internal static bool IsPullingBack(EnemyStrategicState state, EnemyStateBypass bypass) =>
            state == EnemyStrategicState.RetreatValue && bypass is EnemyStateBypass.Disengage or EnemyStateBypass.LosingFight;

        /// <summary>
        /// A strike ship lost in a hit-and-run cycle asks for one reinforcement drop at the safe point of the cycle, at
        /// most once per <see cref="DROP_REQUEST_INTERVAL"/>. False before the first decision.
        /// </summary>
        public bool TryRequestReinforcementDrop(float now, out Vector3 point)
        {
            point = default;
            if (Context == null || now < _nextDropRequestAt ||
                !StrikeCycle.TryTakeLostStriker(out point))
            {
                return false;
            }

            _nextDropRequestAt = now + DROP_REQUEST_INTERVAL;
            return true;
        }

        /// <summary>Orders this group's executor passed on since the last report; one report per <see cref="ORDER_REPORT_INTERVAL"/> (W57).</summary>
        public bool TryTakeOrderReport(float now, out int orders)
        {
            orders = 0;
            if (now < _nextOrderReportAt)
            {
                return false;
            }

            bool first = float.IsNegativeInfinity(_nextOrderReportAt);
            _nextOrderReportAt = now + ORDER_REPORT_INTERVAL;
            orders = Executor.IssuedOrderCount - _reportedOrders;
            _reportedOrders = Executor.IssuedOrderCount;
            return !first;
        }

        /// <summary>True once per <see cref="ROSTER_REPORT_INTERVAL"/>, the first cycle included: the groupRoster row is due.</summary>
        public bool TryTakeRosterReport(float now)
        {
            if (now < _nextRosterReportAt)
            {
                return false;
            }

            _nextRosterReportAt = now + ROSTER_REPORT_INTERVAL;
            return true;
        }
    }
}
