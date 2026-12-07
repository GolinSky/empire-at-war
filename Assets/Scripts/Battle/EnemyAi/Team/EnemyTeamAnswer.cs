using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// One answer of a group to its team: an accepted allied marker, ally defense, armada, allied zone strike or human
    /// push. The answer owns its selection, the rules that keep or defer its request, the decision the request yields,
    /// how it is executed and the facts other code reads while the group answers. <see cref="EnemyShipTaskGroup"/>
    /// asks its group kind's answers in order (<see cref="EnemyStrategicContextBuilder.TeamAnswersFor"/>); the first
    /// request wins and later answers are not asked.
    /// </summary>
    internal abstract class EnemyTeamAnswer
    {
        /// <summary>The request this answer takes up this cycle; null when it has none.</summary>
        public abstract EnemyTeamRequest Select(EnemyStrategicContext context, EnemyStrategicState planned, float now);

        /// <summary>The group answers its team: the allocator leaves its ships alone until the answer ends.</summary>
        public virtual bool IsTeamAnswer => true;

        /// <summary>The group's own fight, a pull-back and its pause may defer the request.</summary>
        public virtual bool CanDefer(EnemyTeamRequest request) => true;

        /// <summary>The request is kept although the group fights a local threat away from it.</summary>
        public virtual bool KeepsDespiteLocalFight(EnemyTeamRequest request) => false;

        /// <summary>An intercept is dropped while the group loses the fight it stands in.</summary>
        public virtual bool DefersForLostFight(EnemyTeamRequest request, in EnemyStrategicSnapshot snapshot) =>
            request.IsIntercept && snapshot.HasLocalThreat &&
            EnemyStrategicDecisionModel.IsCaptureFightLost(snapshot.LocalRaw);

        /// <summary>The allied AI whose station the request defends; None for every other answer.</summary>
        public virtual PlayerId Requester(EnemyTeamRequest request) => PlayerId.None;

        /// <summary>The answer's <c>shipLost</c> telemetry label.</summary>
        public virtual EnemyTeamAnswerKind Kind(EnemyTeamRequest request) =>
            request.IsIntercept ? EnemyTeamAnswerKind.Intercept : EnemyTeamAnswerKind.Hold;

        /// <summary>The group holds for the request, with its reason.</summary>
        public virtual EnemyStrategicDecision Decide(EnemyTeamRequest request, int shipCount) =>
            new EnemyStrategicDecision(request.Reason, EnemyStrategicState.Hold, shipCount);

        /// <summary>The group's ships go to the request's marker, attacking its target when it has one.</summary>
        public virtual void Execute(EnemyTaskForceExecutor executor, EnemyTeamRequest request,
            EnemyStrategicContext context) =>
            executor.ExecuteMarker(request.Marker, request.Target, context, request.Reason);
    }
}
