namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>One ship's speed-planning input (plan Ship_Speed_Planning_SIPP).</summary>
    public readonly struct ShipSpeedRequest
    {
        /// <summary>The ship's id in the reservation table: its own reservation is skipped.</summary>
        public int Owner { get; }
        /// <summary>The hull now: reservations it already overlaps are skipped (it must be able to fly out).</summary>
        public ShipHullBox HullNow { get; }
        public ShipRoute Route { get; }
        /// <summary>Route distance the ship has covered now.</summary>
        public float StartDistance { get; }
        public float StartSpeed { get; }
        /// <summary>Speed the route is flown at (group pace and caps applied); &gt; 0.</summary>
        public float RouteSpeed { get; }
        /// <summary>Units per second squared, both ways.</summary>
        public float Acceleration { get; }
        public float HalfLength { get; }
        public float HalfWidth { get; }
        public ShipHullSpan Span { get; }
        /// <summary>How far ahead in time the plan looks.</summary>
        public float WindowSeconds { get; }
        /// <summary>Aged ship (held too long): plans through ships that only stand because they hold.</summary>
        public bool IgnoreHeld { get; }
        /// <summary>Tracking margin the hull is padded by when planning (tried first; without it only as a fallback).</summary>
        public float Margin { get; }
        /// <summary>The ship's order stamp (0 = none): moving ships of the same order are skipped (R1).</summary>
        public int Order { get; }

        public ShipSpeedRequest(int owner, ShipHullBox hullNow, ShipRoute route, float startDistance, float startSpeed,
            float routeSpeed, float acceleration, float halfLength, float halfWidth, ShipHullSpan span,
            float windowSeconds, bool ignoreHeld = false, float margin = 0f, int order = 0)
        {
            Order = order;
            IgnoreHeld = ignoreHeld;
            Margin = margin;
            Owner = owner;
            HullNow = hullNow;
            Route = route;
            StartDistance = startDistance;
            StartSpeed = startSpeed;
            RouteSpeed = routeSpeed;
            Acceleration = acceleration;
            HalfLength = halfLength;
            HalfWidth = halfWidth;
            Span = span;
            WindowSeconds = windowSeconds;
        }

        public ShipSpeedRequest WithRoute(ShipRoute route, float startDistance) =>
            new ShipSpeedRequest(Owner, HullNow, route, startDistance, StartSpeed, RouteSpeed, Acceleration, HalfLength,
                HalfWidth, Span, WindowSeconds, IgnoreHeld, Margin, Order);
    }
}
