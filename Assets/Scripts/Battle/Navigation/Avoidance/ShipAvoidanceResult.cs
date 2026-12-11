using Unity.Mathematics;

namespace EmpireAtWar.Battle.Navigation
{
    internal struct ShipAvoidanceResult
    {
        public int Revision;
        /// <summary>0 = keep the route steering; -1 left, +1 right = bend to <see cref="Heading"/>.</summary>
        public int Side;
        public float2 Heading;
        /// <summary>The route steering meets a ship and no bend has less contact.</summary>
        public bool Blocked;
        /// <summary>More neighbours than the budget; the farthest were dropped.</summary>
        public bool Saturated;
        /// <summary>Overlaps a ship on its own height layer now (any ship, telemetry).</summary>
        public bool InContact;
    }
}
