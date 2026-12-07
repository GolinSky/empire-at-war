using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>No combat ships: the group waits at its gather point for new ones.</summary>
    internal sealed class EnemyRebuildFleetState : EnemyGroupState
    {
        public static readonly EnemyStrategicRule NoShips = new EnemyStrategicRule(EnemyStrategicState.RebuildFleet, 1f,
            "No combat ships are available.",
            (s, p) => ResponseCurve.When(s.OwnShipCount == 0));

        public override EnemyStrategicState Id => EnemyStrategicState.RebuildFleet;
        public override bool NeedsQuickShips => true;

        public override int CommittedShips(in EnemyGroupStateInput input) => 0;

        /// <summary>Waiting for ships is never worth keeping against a real task.</summary>
        public override bool IsStillValid(EnemyStrategicState next, in EnemyStrategicSnapshot snapshot,
            float lastStateScore) => false;

        public override Vector3? OrderPoint(EnemyStrategicContext context) => context.GuardPosition;

        public override void Execute(EnemyTaskForceExecutor executor, EnemyStrategicDecision decision,
            EnemyStrategicContext context, float? now) =>
            HoldAtGatherPoint(executor, context);
    }
}
