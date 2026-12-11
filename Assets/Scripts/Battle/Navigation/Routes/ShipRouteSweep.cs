using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// The own hull box swept along a route (plan Ship_Speed_Planning_SIPP, T1): a route runs through another ship when
    /// this box touches that ship's hull box. The own hull is padded by <see cref="MARGIN_SHARE"/> own half-widths on
    /// every side: room for the follower's tracking error.
    /// </summary>
    internal static class ShipRouteSweep
    {
        private const float MARGIN_SHARE = 0.5f;
        // Route samples are at most this far apart (one world unit) for very small hulls.
        private const float MIN_STEP = 1f;
        // A wrap clears the padded own hull by this share of the own half-width more: the sampled sweep test of the
        // finished route must not touch the hull it went round.
        private const float WRAP_SLACK_SHARE = 0.1f;
        // Corners closer than this along the route (world units) count as level.
        private const float CORNER_TIE = 0.01f;

        public static float Margin(float ownHalfWidth) => ownHalfWidth * MARGIN_SHARE;

        /// <summary>The padded own hull at <paramref name="point"/>, heading <paramref name="forward"/>.</summary>
        public static ShipHullBox At(Vector2 point, Vector2 forward, float halfLength, float halfWidth)
        {
            float margin = Margin(halfWidth);
            return new ShipHullBox(point, forward, halfLength + margin, halfWidth + margin);
        }

        /// <summary>The padded own hull anywhere on the straight leg <paramref name="a"/> → <paramref name="b"/>.</summary>
        public static ShipHullBox Leg(Vector2 a, Vector2 b, float halfLength, float halfWidth)
        {
            Vector2 leg = b - a;
            float length = leg.magnitude;
            Vector2 forward = length > Mathf.Epsilon ? leg / length : Vector2.up;
            return At((a + b) * 0.5f, forward, halfLength + 0.5f * length, halfWidth);
        }

        /// <summary>
        /// The first blocker the padded own hull touches flying <paramref name="route"/>, by route distance: its index,
        /// the route distance and the route heading there. Blockers the hull already touches at the route's start or
        /// end are skipped (no way round helps; speed planning handles them).
        /// </summary>
        public static bool FirstHit(ShipRoute route, IReadOnlyList<ShipRouteBlocker> blockers, float halfLength,
            float halfWidth, out int blocker, out float distance, out Vector2 heading)
        {
            blocker = -1;
            distance = 0f;
            heading = Vector2.up;
            if (blockers.Count == 0) return false;
            float step = Mathf.Max(halfLength, MIN_STEP);
            ShipHullBox start = Pose(route, 0f, halfLength, halfWidth, out _);
            ShipHullBox end = Pose(route, route.Length, halfLength, halfWidth, out _);
            float reach = start.BoundingRadius + 0.5f * step;
            int count = Mathf.CeilToInt(route.Length / step);
            int piece = 0;
            for (int k = 0; k <= count; k++)
            {
                float at = Mathf.Min(k * step, route.Length);
                Vector3 point = route.EvaluateDistance(at, ref piece, out Vector3 tangent, out _);
                var center = new Vector2(point.x, point.z);
                Vector2 forward = Direction(tangent);
                // The hull anywhere within half a step either way of the sample.
                ShipHullBox hull = At(center, forward, halfLength + 0.5f * step, halfWidth);
                for (int i = 0; i < blockers.Count; i++)
                {
                    ShipHullBox box = blockers[i].Box;
                    float near = reach + box.BoundingRadius;
                    if ((box.Center - center).sqrMagnitude > near * near || !ShipHullBox.Overlaps(hull, box)) continue;
                    if (ShipHullBox.Overlaps(start, box) || ShipHullBox.Overlaps(end, box)) continue;
                    blocker = i;
                    distance = at;
                    heading = forward;
                    return true;
                }
            }
            return false;
        }

        /// <summary>Whether the padded own hull flying <paramref name="route"/> touches <paramref name="box"/>.</summary>
        public static bool Hits(ShipRoute route, in ShipHullBox box, float halfLength, float halfWidth) =>
            FirstHit(route, new[] { new ShipRouteBlocker(box, false) }, halfLength, halfWidth, out _, out _, out _);

        /// <summary>
        /// T2: the circles a route wraps round <paramref name="hull"/> passing it on one side
        /// (<paramref name="sign"/> +1 turns right round it = passes on its left), flown at no less than the own turn
        /// radius: one per hull corner on the passing side's outline (first, outermost, last along
        /// <paramref name="direction"/>). Each circle's passing-side edge lies the padded own half-width (and a little
        /// more) beyond its corner, so the route clears the padded own hull and runs straight along a long hull's side
        /// instead of bulging round its whole length. Appended to <paramref name="wraps"/> in route order.
        /// </summary>
        public static void AddWrap(List<ShipRouteWrap> wraps, in ShipHullBox hull, Vector2 direction, int sign,
            float halfWidth, float turnRadius, int segment, float along)
        {
            // Away from the passing side: right of the route for a right turn round the hull.
            Vector2 away = new Vector2(direction.y, -direction.x) * sign;
            float keep = halfWidth + Margin(halfWidth) + halfWidth * WRAP_SLACK_SHARE;
            float radius = Mathf.Max(turnRadius, keep);
            var side = new Vector2(hull.Forward.y, -hull.Forward.x);
            int first = 0;
            int outer = 0;
            int last = 0;
            for (int corner = 1; corner < 4; corner++)
            {
                if (IsBefore(Corner(hull, side, corner), Corner(hull, side, first), direction, away)) first = corner;
                if (IsBefore(Corner(hull, side, last), Corner(hull, side, corner), direction, away)) last = corner;
                if (Vector2.Dot(Corner(hull, side, corner), away) < Vector2.Dot(Corner(hull, side, outer), away))
                    outer = corner;
            }
            int count = wraps.Count;
            Add(wraps, hull, side, first, direction, away, radius, keep, sign, segment, along);
            if (outer != first && outer != last) Add(wraps, hull, side, outer, direction, away, radius, keep, sign,
                segment, along);
            if (last != first) Add(wraps, hull, side, last, direction, away, radius, keep, sign, segment, along);
            wraps.Sort(count, wraps.Count - count, WrapOrder.Instance);
        }

        // Earlier along the route; on a tie the corner nearer the passing side.
        private static bool IsBefore(Vector2 a, Vector2 b, Vector2 direction, Vector2 away)
        {
            float alongA = Vector2.Dot(a, direction);
            float alongB = Vector2.Dot(b, direction);
            if (Mathf.Abs(alongA - alongB) > CORNER_TIE) return alongA < alongB;
            return Vector2.Dot(a, away) < Vector2.Dot(b, away);
        }

        // Corner offset from the hull center: 0 front-right, 1 front-left, 2 back-right, 3 back-left.
        private static Vector2 Corner(in ShipHullBox hull, Vector2 side, int corner) =>
            hull.Forward * (corner < 2 ? hull.HalfLength : -hull.HalfLength) +
            side * (corner % 2 == 0 ? hull.HalfWidth : -hull.HalfWidth);

        private static void Add(List<ShipRouteWrap> wraps, in ShipHullBox hull, Vector2 side, int corner,
            Vector2 direction, Vector2 away, float radius, float keep, int sign, int segment, float along)
        {
            Vector2 offset = Corner(hull, side, corner);
            Vector2 center = hull.Center + offset + away * (radius - keep);
            wraps.Add(new ShipRouteWrap(new float2(center.x, center.y), radius, sign, segment,
                along + Vector2.Dot(offset, direction)));
        }

        private sealed class WrapOrder : IComparer<ShipRouteWrap>
        {
            public static readonly WrapOrder Instance = new WrapOrder();

            public int Compare(ShipRouteWrap a, ShipRouteWrap b) =>
                a.Segment != b.Segment ? a.Segment.CompareTo(b.Segment) : a.Along.CompareTo(b.Along);
        }

        private static ShipHullBox Pose(ShipRoute route, float distance, float halfLength, float halfWidth,
            out Vector2 forward)
        {
            int piece = 0;
            Vector3 point = route.EvaluateDistance(distance, ref piece, out Vector3 tangent, out _);
            forward = Direction(tangent);
            return At(new Vector2(point.x, point.z), forward, halfLength, halfWidth);
        }

        private static Vector2 Direction(Vector3 tangent)
        {
            var planar = new Vector2(tangent.x, tangent.z);
            return planar.sqrMagnitude > float.Epsilon ? planar.normalized : Vector2.up;
        }
    }
}
