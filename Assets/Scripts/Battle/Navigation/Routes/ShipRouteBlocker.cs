namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// Another ship a new route must not run through (plan Ship_Speed_Planning_SIPP, T1): the hull box of a parked ship,
    /// of a slot about to be parked on, or of an oncoming ship's path. Planar (x, z).
    /// </summary>
    public readonly struct ShipRouteBlocker
    {
        public ShipHullBox Box { get; }
        /// <summary>Oncoming along the route: pass it keeping right (both ships do), not on the shorter side.</summary>
        public bool KeepRight { get; }

        public ShipRouteBlocker(ShipHullBox box, bool keepRight)
        {
            Box = box;
            KeepRight = keepRight;
        }
    }
}
