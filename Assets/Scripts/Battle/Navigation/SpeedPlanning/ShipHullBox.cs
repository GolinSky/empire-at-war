using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// A hull's planar footprint as an oriented rectangle (baked half-length along the heading, half-width across).
    /// Plan Ship_Speed_Planning_SIPP, rule 1: circles cannot model long hulls side by side.
    /// </summary>
    public readonly struct ShipHullBox
    {
        public Vector2 Center { get; }
        /// <summary>Unit heading in the XZ plane (x, z).</summary>
        public Vector2 Forward { get; }
        public float HalfLength { get; }
        public float HalfWidth { get; }

        public ShipHullBox(Vector2 center, Vector2 forward, float halfLength, float halfWidth)
        {
            Center = center;
            Forward = forward;
            HalfLength = halfLength;
            HalfWidth = halfWidth;
        }

        /// <summary>Radius of the circle around the box, for a cheap reject before <see cref="Overlaps"/>.</summary>
        public float BoundingRadius => Mathf.Sqrt(HalfLength * HalfLength + HalfWidth * HalfWidth);

        /// <summary>Separating-axis test of two oriented rectangles.</summary>
        public static bool Overlaps(in ShipHullBox a, in ShipHullBox b)
        {
            Vector2 offset = b.Center - a.Center;
            float reach = a.BoundingRadius + b.BoundingRadius;
            if (offset.sqrMagnitude > reach * reach) return false;
            var aSide = new Vector2(a.Forward.y, -a.Forward.x);
            var bSide = new Vector2(b.Forward.y, -b.Forward.x);
            return !Separates(a.Forward, offset, a, b, aSide, bSide) && !Separates(aSide, offset, a, b, aSide, bSide) &&
                !Separates(b.Forward, offset, a, b, aSide, bSide) && !Separates(bSide, offset, a, b, aSide, bSide);
        }

        /// <summary>Exact test against a disc (a map obstacle's footprint): the disc center moved into the box frame,
        /// clamped to the half extents, against the radius.</summary>
        public bool OverlapsDisc(Vector2 center, float radius)
        {
            Vector2 offset = center - Center;
            var side = new Vector2(Forward.y, -Forward.x);
            float along = Vector2.Dot(offset, Forward);
            float across = Vector2.Dot(offset, side);
            float outAlong = along - Mathf.Clamp(along, -HalfLength, HalfLength);
            float outAcross = across - Mathf.Clamp(across, -HalfWidth, HalfWidth);
            return outAlong * outAlong + outAcross * outAcross <= radius * radius;
        }

        private static bool Separates(Vector2 axis, Vector2 offset, in ShipHullBox a, in ShipHullBox b, Vector2 aSide,
            Vector2 bSide)
        {
            float projectedA = a.HalfLength * Mathf.Abs(Vector2.Dot(a.Forward, axis)) +
                a.HalfWidth * Mathf.Abs(Vector2.Dot(aSide, axis));
            float projectedB = b.HalfLength * Mathf.Abs(Vector2.Dot(b.Forward, axis)) +
                b.HalfWidth * Mathf.Abs(Vector2.Dot(bSide, axis));
            return Mathf.Abs(Vector2.Dot(offset, axis)) > projectedA + projectedB;
        }
    }
}
