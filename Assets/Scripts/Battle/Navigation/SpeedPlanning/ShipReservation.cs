namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// One ship in a <see cref="ShipReservationTable"/>: standing (no profile) or flying its profile. The Burst planner
    /// copies these (O4).
    /// </summary>
    internal readonly struct ShipReservation
    {
        public readonly int Owner;
        /// <summary>Null when it stands.</summary>
        public readonly ShipSpeedProfile Profile;
        /// <summary>The hull now (a flying ship's hull where its profile puts it at table time 0).</summary>
        public readonly ShipHullBox Box;
        public readonly float HalfLength;
        public readonly float HalfWidth;
        public readonly ShipHullSpan Span;
        public readonly bool IsHeld;
        public readonly int Order;
        /// <summary>Seconds since the profile was planned: profile time = table time + Age.</summary>
        public readonly float Age;

        public ShipReservation(int owner, ShipSpeedProfile profile, ShipHullBox box, float halfLength, float halfWidth,
            ShipHullSpan span, bool isHeld, int order, float age = 0f)
        {
            Age = age;
            Order = order;
            IsHeld = isHeld;
            Owner = owner;
            Profile = profile;
            Box = box;
            HalfLength = halfLength;
            HalfWidth = halfWidth;
            Span = span;
        }
    }
}
