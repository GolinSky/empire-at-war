namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>A <see cref="ShipSpeedRequest"/> for the Burst planner (O4); the route is an index into the shared
    /// arrays.</summary>
    internal readonly struct ShipPlanRequest
    {
        public readonly int Owner;
        public readonly int Order;
        public readonly ShipPlanBox HullNow;
        public readonly int Route;
        public readonly float StartDistance;
        public readonly float StartSpeed;
        public readonly float RouteSpeed;
        public readonly float Acceleration;
        public readonly float HalfLength;
        public readonly float HalfWidth;
        public readonly float SpanBottom;
        public readonly float SpanTop;
        public readonly float WindowSeconds;
        public readonly bool IgnoreHeld;
        public readonly float Margin;

        public ShipPlanRequest(in ShipSpeedRequest request, int route)
        {
            Owner = request.Owner;
            Order = request.Order;
            HullNow = ShipPlanBox.From(request.HullNow);
            Route = route;
            StartDistance = request.StartDistance;
            StartSpeed = request.StartSpeed;
            RouteSpeed = request.RouteSpeed;
            Acceleration = request.Acceleration;
            HalfLength = request.HalfLength;
            HalfWidth = request.HalfWidth;
            SpanBottom = request.Span.Bottom;
            SpanTop = request.Span.Top;
            WindowSeconds = request.WindowSeconds;
            IgnoreHeld = request.IgnoreHeld;
            Margin = request.Margin;
        }
    }
}
