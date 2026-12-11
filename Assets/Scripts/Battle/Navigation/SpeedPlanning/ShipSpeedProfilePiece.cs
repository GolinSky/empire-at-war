namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>One piece of constant acceleration of a <see cref="ShipSpeedProfile"/> (blittable: the Burst planner reads
    /// reserved profiles as these, O4).</summary>
    internal readonly struct ShipSpeedProfilePiece
    {
        public readonly float StartTime;
        public readonly float StartDistance;
        public readonly float StartSpeed;
        public readonly float Acceleration;
        public readonly float Duration;

        public ShipSpeedProfilePiece(float startTime, float startDistance, float startSpeed, float acceleration,
            float duration)
        {
            StartTime = startTime;
            StartDistance = startDistance;
            StartSpeed = startSpeed;
            Acceleration = acceleration;
            Duration = duration;
        }

        public float EndTime => StartTime + Duration;
    }
}
