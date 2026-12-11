namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>The ship a hull detour is planned for (plan Ship_Speed_Planning_SIPP, T5): its hull and how it flies.</summary>
    internal readonly struct ShipDetourHull
    {
        public float HalfLength { get; }
        public float HalfWidth { get; }
        /// <summary>Route speed, world units per second.</summary>
        public float Speed { get; }
        public float CurrentSpeed { get; }
        /// <summary>Degrees per second.</summary>
        public float RotationSpeed { get; }

        public ShipDetourHull(float halfLength, float halfWidth, float speed, float currentSpeed, float rotationSpeed)
        {
            HalfLength = halfLength;
            HalfWidth = halfWidth;
            Speed = speed;
            CurrentSpeed = currentSpeed;
            RotationSpeed = rotationSpeed;
        }
    }
}
