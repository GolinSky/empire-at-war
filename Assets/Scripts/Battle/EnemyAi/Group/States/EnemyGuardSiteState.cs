using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>The whole group guards the center or a nearby allied mining site.</summary>
    internal sealed class EnemyGuardSiteState : EnemyGroupState
    {
        public static readonly EnemyStrategicRule GuardSite = new EnemyStrategicRule(EnemyStrategicState.GuardSite, 0.08f,
            "Guard the center or nearby allied mining site.",
            (s, p) => ResponseCurve.When(s.HasGuardSite));

        public override EnemyStrategicState Id => EnemyStrategicState.GuardSite;

        /// <summary>A must-spend fleet never idles.</summary>
        public override bool Allows(in EnemyGroupStateInput input) => !input.Snapshot.MustSpend;

        public override int CommittedShips(in EnemyGroupStateInput input) => input.Snapshot.OwnShipCount;

        /// <summary>A secured center that need not spend consolidates instead of guarding.</summary>
        public override EnemyStrategicState Winner(in EnemyGroupStateInput input, ref string reason)
        {
            if (input.Snapshot.HasSecuredCenter && !input.Snapshot.MustSpend)
            {
                reason = "Hold the center while developing owned zones.";
                return EnemyStrategicState.Consolidate;
            }
            return Id;
        }

        /// <summary>A guard holds against a local fight or another guard, otherwise while its rule still scores.</summary>
        public override bool IsStillValid(EnemyStrategicState next, in EnemyStrategicSnapshot snapshot,
            float lastStateScore) =>
            next is EnemyStrategicState.EngageLocal or EnemyStrategicState.GuardSite || lastStateScore > 0f;

        public override Vector3? OrderPoint(EnemyStrategicContext context) => context.GuardPosition;

        public override void Execute(EnemyTaskForceExecutor executor, EnemyStrategicDecision decision,
            EnemyStrategicContext context, float? now) =>
            executor.Cohesion.ExecuteSiteGuard(context);
    }
}
