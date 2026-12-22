namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// What one <see cref="EnemyWithdrawRoute.IsCutOff"/> check found on its route (<c>routeBlockers=</c>,
    /// <c>routeAdvantage=</c>, <c>routeReach=</c> telemetry); default (reach 0) when no route was checked.
    /// </summary>
    public readonly struct EnemyRouteCheck
    {
        public EnemyRouteCheck(int blockerShips, float advantage, float reach)
        {
            BlockerShips = blockerShips;
            Advantage = advantage;
            Reach = reach;
        }

        /// <summary>Known hostile ships on the route; squadrons there count in <see cref="Advantage"/> only.</summary>
        public int BlockerShips { get; }
        /// <summary>The group over the known hostiles on the route; <c>CombatMatchup.MAX_ADVANTAGE</c> with none.</summary>
        public float Advantage { get; }
        /// <summary>How close to the route a hostile counted as a blocker.</summary>
        public float Reach { get; }
    }
}
