namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>A <see cref="ShipRoute"/> in the Burst planner's shared piece arrays (O4).</summary>
    internal readonly struct ShipPlanRoute
    {
        public readonly int First;
        public readonly int Count;
        public readonly float Length;

        public ShipPlanRoute(int first, int count, float length)
        {
            First = first;
            Count = count;
            Length = length;
        }
    }
}
