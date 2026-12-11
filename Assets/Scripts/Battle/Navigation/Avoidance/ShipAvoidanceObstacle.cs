using Unity.Mathematics;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>A map obstacle circle with its height span (asteroid field, station).</summary>
    internal struct ShipAvoidanceObstacle
    {
        public float2 Position;
        public float Radius;
        public float Bottom;
        public float Top;
    }
}
