using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>No valid target: the group holds at its gather point.</summary>
    internal sealed class EnemyHoldState : EnemyGroupState
    {
        public static readonly EnemyStrategicRule NoTarget = new EnemyStrategicRule(EnemyStrategicState.Hold, 0.05f,
            "No valid strategic target is currently available.",
            (s, p) => 1f);

        public override EnemyStrategicState Id => EnemyStrategicState.Hold;

        /// <summary>A must-spend fleet never idles.</summary>
        public override bool Allows(in EnemyGroupStateInput input) => !input.Snapshot.MustSpend;

        public override int CommittedShips(in EnemyGroupStateInput input) => FleetShare(input, keepOneBack: false);

        /// <summary>Holding is never worth keeping against a real task.</summary>
        public override bool IsStillValid(EnemyStrategicState next, in EnemyStrategicSnapshot snapshot,
            float lastStateScore) => false;

        public override Vector3? OrderPoint(EnemyStrategicContext context) => context.GuardPosition;

        public override void Execute(EnemyTaskForceExecutor executor, EnemyStrategicDecision decision,
            EnemyStrategicContext context, float? now) =>
            HoldAtGatherPoint(executor, context);
    }
}
