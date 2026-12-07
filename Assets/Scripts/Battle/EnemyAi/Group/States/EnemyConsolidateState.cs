using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// The group holds the secured center while owned zones develop. It has no rule: it is
    /// <see cref="EnemyStrategicState.GuardSite"/> re-labelled when the center is secured and the AI need not spend.
    /// </summary>
    internal sealed class EnemyConsolidateState : EnemyGroupState
    {
        public override EnemyStrategicState Id => EnemyStrategicState.Consolidate;
        public override bool PrefersAssaultCapitals => true;

        public override int CommittedShips(in EnemyGroupStateInput input) => input.Snapshot.OwnShipCount;

        /// <summary>Consolidating continues the guard: the GuardSite rule keeps it held.</summary>
        public override bool ContinuesWith(EnemyStrategicState ruleState) =>
            ruleState is EnemyStrategicState.Consolidate or EnemyStrategicState.GuardSite;

        public override Vector3? OrderPoint(EnemyStrategicContext context) => context.GuardPosition;

        public override void Execute(EnemyTaskForceExecutor executor, EnemyStrategicDecision decision,
            EnemyStrategicContext context, float? now) =>
            executor.Cohesion.ExecuteSiteGuard(context);
    }
}
