namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>One ship's speed-planning input (plan Ship_Speed_Planning_SIPP).</summary>
    public readonly struct ShipSpeedRequest
    {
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

        public ShipSpeedRequest(ShipRoute route, float startDistance, float startSpeed, float routeSpeed,
            float acceleration, float halfLength, float halfWidth, ShipHullSpan span, float windowSeconds)
        {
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
    }
}
