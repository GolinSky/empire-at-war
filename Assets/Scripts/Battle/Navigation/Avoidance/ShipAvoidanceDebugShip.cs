namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>One registered ship as the speed-planning debug cheat draws it.</summary>
    public readonly struct ShipAvoidanceDebugShip
    {
        /// <summary>The hull box others plan around (live pose).</summary>
        public ShipHullBox Hull { get; }
        /// <summary>Navigation height, where the box is drawn.</summary>
        public float Height { get; }
        public ShipAvoidanceDebugState State { get; }

        public ShipAvoidanceDebugShip(ShipHullBox hull, float height, ShipAvoidanceDebugState state)
        {
            Hull = hull;
            Height = height;
            State = state;
        }
    }
}
