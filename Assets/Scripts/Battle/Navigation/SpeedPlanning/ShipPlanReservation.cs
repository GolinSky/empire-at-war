namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>A <see cref="ShipReservation"/> for the Burst planner (O4); a flying one points at its route and profile
    /// pieces in the shared arrays.</summary>
    internal readonly struct ShipPlanReservation
    {
        public readonly int Owner;
        public readonly int Order;
        public readonly bool IsMoving;
        public readonly bool IsHeld;
        public readonly ShipPlanBox Box;
        public readonly float HalfLength;
        public readonly float HalfWidth;
        public readonly float SpanBottom;
        public readonly float SpanTop;
        public readonly int Route;
        public readonly int ProfileFirst;
        public readonly int ProfileCount;
        public readonly float ProfileStartDistance;
        public readonly float ProfileStartSpeed;
        public readonly float Age;

        public ShipPlanReservation(int owner, int order, bool isMoving, bool isHeld, ShipPlanBox box, float halfLength,
            float halfWidth, float spanBottom, float spanTop, int route, int profileFirst, int profileCount,
            float profileStartDistance, float profileStartSpeed, float age)
        {
            Owner = owner;
            Order = order;
            IsMoving = isMoving;
            IsHeld = isHeld;
            Box = box;
            HalfLength = halfLength;
            HalfWidth = halfWidth;
            SpanBottom = spanBottom;
            SpanTop = spanTop;
            Route = route;
            ProfileFirst = profileFirst;
            ProfileCount = profileCount;
            ProfileStartDistance = profileStartDistance;
            ProfileStartSpeed = profileStartSpeed;
            Age = age;
        }
    }
}
