using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>Where an outmatched group pulls back to, from one <see cref="EnemyStrategicContextBuilder.Build"/>.</summary>
    internal readonly struct EnemyRetreatPlan
    {
        public EnemyRetreatPlan(Vector3? withdrawPoint, Vector3? retreatAnchor, bool reachedRetreatPoint,
            EnemyWithdrawBlock withdrawBlock, EnemyRouteCheck routeCheck)
        {
            WithdrawPoint = withdrawPoint;
            RetreatAnchor = retreatAnchor;
            ReachedRetreatPoint = reachedRetreatPoint;
            WithdrawBlock = withdrawBlock;
            RouteCheck = routeCheck;
        }

        /// <summary>The gathering point an outmatched group away from held ground withdraws to; null when it holds.</summary>
        public Vector3? WithdrawPoint { get; }
        /// <summary>The withdraw point, else a validated allied retreat anchor nearby; null when none is safe.</summary>
        public Vector3? RetreatAnchor { get; }
        /// <summary>W49: a retreating group has reached the point it retreats to (true when it is not retreating).</summary>
        public bool ReachedRetreatPoint { get; }
        /// <summary>Why this tick's withdraw point search found none; None when it found one (telemetry).</summary>
        public EnemyWithdrawBlock WithdrawBlock { get; }
        /// <summary>The route checked last for this plan (telemetry).</summary>
        public EnemyRouteCheck RouteCheck { get; }
    }
}
