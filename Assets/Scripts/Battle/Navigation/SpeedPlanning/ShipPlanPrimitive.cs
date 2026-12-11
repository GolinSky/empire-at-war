namespace EmpireAtWar.Battle.Navigation
{
    /// <summary><see cref="ShipSpeedPlanner.Primitive"/> for the Burst planner (O4): its enter and leave ticks start at
    /// <see cref="First"/> in the shared arrays.</summary>
    internal readonly struct ShipPlanPrimitive
    {
        public readonly int ToLevel;
        public readonly int Segments;
        public readonly int Duration;
        public readonly int First;

        public ShipPlanPrimitive(int toLevel, int segments, int duration, int first)
        {
            ToLevel = toLevel;
            Segments = segments;
            Duration = duration;
            First = first;
        }
    }
}
