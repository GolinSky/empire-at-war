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
        /// <summary>No safe timing found: it flies on at route speed (never stops) and asks once for a route round it.</summary>
        Blocked,
        /// <summary>Asked to rebuild its route this tick: a hull parked, or a slot landed, on it (T6).</summary>
        Rerouted
    }
}
