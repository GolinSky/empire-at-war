namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>What speed planning did with a ship on its last tick (debug cheat colors).</summary>
    public enum ShipAvoidanceDebugState
    {
        /// <summary>No route, or not planning now: others plan around its pose.</summary>
        Standing,
        /// <summary>Planned at its route speed: nothing in the way.</summary>
        Free,
        /// <summary>Planned slower than its route speed somewhere in the window.</summary>
        Delayed,
        /// <summary>No plan found: it holds (brakes to a stop) and others plan around it.</summary>
        Holding,
        /// <summary>Took a side lane around traffic this tick (P4).</summary>
        SideLane
    }
}
