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
        /// <summary>Holding: why its plan failed and who blocked it; empty otherwise.</summary>
        public string Note { get; }

        public ShipAvoidanceDebugShip(ShipHullBox hull, float height, ShipAvoidanceDebugState state, string note)
        {
            Hull = hull;
            Height = height;
            State = state;
            Note = note;
        }
    }
}
