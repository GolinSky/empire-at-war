using Unity.Mathematics;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// A circle a route wraps round another ship's hull (plan Ship_Speed_Planning_SIPP, T2): the tangent builder flies it
    /// as an arc between the waypoints of <see cref="Segment"/> (waypoints[Segment] → [Segment + 1]), in
    /// <see cref="Along"/> order. Sign +1: the route turns right round it (the hull on its right).
    /// </summary>
    internal readonly struct ShipRouteWrap
    {
        public float2 Center { get; }
        public float Radius { get; }
        public int Sign { get; }
        public int Segment { get; }
        /// <summary>Distance along the segment from its start: orders wraps on one segment.</summary>
        public float Along { get; }

        public ShipRouteWrap(float2 center, float radius, int sign, int segment, float along)
        {
            Center = center;
            Radius = radius;
            Sign = sign;
            Segment = segment;
            Along = along;
        }
    }
}
