namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>One placed ship as <see cref="ShipHeightSeparation"/> reads it on a planning tick.</summary>
    internal struct ShipHeightSeparationShip
    {
        /// <summary>Registration id (last tie-break: the lower id yields).</summary>
        public int Id;
        public long EntityId;
        /// <summary>The hull box now.</summary>
        public ShipHullBox Box;
        public float HalfLength;
        public float HalfWidth;
        /// <summary>Hull span at base height (offset 0).</summary>
        public ShipHullSpan BaseSpan;
        /// <summary>Hull span where the hull is now.</summary>
        public ShipHullSpan LiveSpan;
        /// <summary>False for standing, pivoting, anchored, ion-disabled ships and agents outside planning: they never
        /// get a new or larger target.</summary>
        public bool CanYield;
        /// <summary>Its speed plan along its route; null: it stays where it is.</summary>
        public ShipSpeedProfile Profile;
        /// <summary>Seconds since the profile was planned.</summary>
        public float Age;
        public float ClimbRate;
        /// <summary>The height offset target it holds now.</summary>
        public float Target;
        public bool IgnoresMapObstacles;
        /// <summary>Its route and the distance covered now (climb check); null without one.</summary>
        public ShipRoute Route;
        public float RouteDistance;
    }
}
