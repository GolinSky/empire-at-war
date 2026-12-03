namespace EmpireAtWar.Battle.Orders
{
    /// <summary>Attack-move rules for ships: when a transit is blocked and which enemy a ship faces first.</summary>
    public static class AttackMoveRules
    {
        /// <summary>This many non-strikecraft enemies in reach ahead block the route.</summary>
        public const int TRANSIT_BLOCKING_SHIPS = 3;
        // Ship facing rank steps; ship threat ranks are 0–2 (ShipEngagement.ThreatRank).
        private const int SHIP_PREFERRED_RANK = 3;
        private const int SHIP_AHEAD_RANK = 6;
        private const int SHIP_IN_REACH_RANK = 12;

        /// <summary>Enemies in reach ahead block a transit: enough of them, or one capital-size hull or larger.</summary>
        public static bool TransitBlocks(int enemiesAheadInReach, bool capitalAhead) =>
            capitalAhead || enemiesAheadInReach >= TRANSIT_BLOCKING_SHIPS;

        /// <summary>
        /// Facing priority of a ship on attack-move, used with no preferred filter: in weapon reach first, then not
        /// behind the hull (<paramref name="ahead"/>), then the loadout's preferred class, then
        /// <paramref name="threatRank"/> (0–2). A far preferred enemy no longer turns a ship away from one in reach
        /// (battle 2026-11-30: 584 facing switches to an enemy out of reach); an enemy behind is faced only when none
        /// in reach is ahead (battle 2026-12-01: a Victory II turned 162° to a frigate behind it).
        /// </summary>
        public static int ShipFacingRank(bool inReach, bool ahead, bool preferred, int threatRank) =>
            (inReach ? SHIP_IN_REACH_RANK : 0) + (ahead ? SHIP_AHEAD_RANK : 0) + (preferred ? SHIP_PREFERRED_RANK : 0) +
            threatRank;
    }
}
