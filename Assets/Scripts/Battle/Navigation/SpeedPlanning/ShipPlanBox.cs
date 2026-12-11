using Unity.Mathematics;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// <see cref="ShipHullBox"/> for the Burst planner (O4): same fields, same separating-axis test, written with
    /// <c>Unity.Mathematics</c> in the same operation order.
    /// </summary>
    internal readonly struct ShipPlanBox
    {
        public readonly float2 Center;
        public readonly float2 Forward;
        public readonly float HalfLength;
        public readonly float HalfWidth;

        public ShipPlanBox(float2 center, float2 forward, float halfLength, float halfWidth)
        {
            Center = center;
            Forward = forward;
            HalfLength = halfLength;
            HalfWidth = halfWidth;
        }

        public static ShipPlanBox From(in ShipHullBox box) =>
            new ShipPlanBox(new float2(box.Center.x, box.Center.y), new float2(box.Forward.x, box.Forward.y),
                box.HalfLength, box.HalfWidth);

        public float BoundingRadius => math.sqrt(HalfLength * HalfLength + HalfWidth * HalfWidth);

        public static bool Overlaps(in ShipPlanBox a, in ShipPlanBox b)
        {
            float2 offset = b.Center - a.Center;
            float reach = a.BoundingRadius + b.BoundingRadius;
            if (offset.x * offset.x + offset.y * offset.y > reach * reach) return false;
            var aSide = new float2(a.Forward.y, -a.Forward.x);
            var bSide = new float2(b.Forward.y, -b.Forward.x);
            return !Separates(a.Forward, offset, a, b, aSide, bSide) && !Separates(aSide, offset, a, b, aSide, bSide) &&
                !Separates(b.Forward, offset, a, b, aSide, bSide) && !Separates(bSide, offset, a, b, aSide, bSide);
        }

        private static bool Separates(float2 axis, float2 offset, in ShipPlanBox a, in ShipPlanBox b, float2 aSide,
            float2 bSide)
        {
            float projectedA = a.HalfLength * math.abs(Dot(a.Forward, axis)) + a.HalfWidth * math.abs(Dot(aSide, axis));
            float projectedB = b.HalfLength * math.abs(Dot(b.Forward, axis)) + b.HalfWidth * math.abs(Dot(bSide, axis));
            return math.abs(Dot(offset, axis)) > projectedA + projectedB;
        }

        // Vector2.Dot's order: x first, then y.
        private static float Dot(float2 a, float2 b) => a.x * b.x + a.y * b.y;
    }
}
