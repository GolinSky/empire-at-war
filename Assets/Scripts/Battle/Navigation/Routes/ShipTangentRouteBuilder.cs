using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    internal static class ShipTangentRouteBuilder
    {
        private static long _nextBuildId;
        private const float COINCIDENT_TOLERANCE = 0.001f;
        // An endpoint on an obstacle's clearance edge joins the mesh through a link this short;
        // a turn rounded there, or a start circle this small, is an in-place turn with a heading kink.
        private const float MIN_TURN_RADIUS = 0.05f;
        // A start arc sweeping more than this turns the long way round (battle 2026-11-30: 430 of 5,590 plans,
        // up to 344°); the hull pivots toward the first leg instead.
        private const float MAX_START_SWEEP = math.PI;
        // Start arcs tried at full, 2/3 and 1/3 of the full-speed turn radius (R2).
        private const int START_ARC_SHARES = 3;
        // Without hull wraps the smallest start arc may shrink to this much less than a third of the turn radius (1/6).
        private const int TIGHT_START_ARC_FACTOR = 2;

        /// <param name="pivotStart">
        /// No start arc: the route leaves straight toward its first corner and the hull turns in place first.
        /// </param>
        /// <param name="wraps">
        /// Circles round other ships' hulls (T2), sorted by segment, then along it. With wraps a failed build returns
        /// null (the caller drops them) instead of the funnel polyline.
        /// </param>
        public static ShipRoute Build(IShipPathGraph graph, IReadOnlyList<Vector3> waypoints,
            Vector3 forward, float turnRadius, bool allowEscape,
            ShipTangentFailureSnapshot.AgentContext context = default, bool pivotStart = false,
            IReadOnlyList<ShipRouteWrap> wraps = null)
        {
            // Dropping an endpoint link can leave a disk repair with no consistent side;
            // the uncollapsed corners still route there, with an in-place turn at the link.
            long buildId = ++_nextBuildId;
            return Build(graph, waypoints, forward, turnRadius, allowEscape, true, buildId, context, pivotStart,
                    wraps) ??
                Build(graph, waypoints, forward, turnRadius, allowEscape, false, buildId, context, pivotStart, wraps);
        }

        private static ShipRoute Build(IShipPathGraph graph, IReadOnlyList<Vector3> waypoints,
            Vector3 forward, float turnRadius, bool allowEscape, bool collapseLinks, long buildId,
            ShipTangentFailureSnapshot.AgentContext context, bool pivotStart, IReadOnlyList<ShipRouteWrap> wraps)
        {
            bool hasWraps = wraps != null && wraps.Count > 0;
            int nextWrap = 0;
            using var circleStorage = new NativeList<ShipRouteCircle>(waypoints.Count + 4, Allocator.TempJob);
            var circles = circleStorage;
            using var pieces = new NativeList<ShipRoutePiece>(waypoints.Count * 2 + 4, Allocator.TempJob);
            float height = waypoints[0].y;
            if (waypoints.Count == 2 && (waypoints[1] - waypoints[0]).sqrMagnitude <= ShipRouteGeometry.EPSILON * ShipRouteGeometry.EPSILON)
                return new ShipRoute(new[] { ShipRoutePiece.Line(waypoints[0], waypoints[1]) });
            int first = allowEscape && waypoints.Count > 2 ? 1 : 0;
            float2 start = ShipRouteGeometry.Planar(waypoints[first]);
            if (first > 0) pieces.Add(ShipRouteGeometry.Line(ShipRouteGeometry.Planar(waypoints[0]), start, height));
            circles.Add(new ShipRouteCircle(start, 0f, 1));
            float2 goal = ShipRouteGeometry.Planar(waypoints[waypoints.Count - 1]);
            bool tagged = graph.RouteCorners.Count == waypoints.Count && waypoints.Count > 2;
            bool collapsed = false;
            for (int i = first + 1; i < waypoints.Count - 1; i++)
            {
                if (hasWraps) AddWraps(circles, wraps, i - 1, ref nextWrap);
                float2 position = ShipRouteGeometry.Planar(waypoints[i]);
                int diskIndex = tagged ? graph.RouteCorners[i].DiskIndex : -1;
                float2 incoming = math.normalizesafe(position - ShipRouteGeometry.Planar(waypoints[i - 1]));
                float2 outgoing = math.normalizesafe(ShipRouteGeometry.Planar(waypoints[i + 1]) - position);
                float turn = math.atan2(-ShipRouteGeometry.Cross(incoming, outgoing), math.dot(incoming, outgoing));
                int sign = turn < 0f ? -1 : 1;
                if (diskIndex >= 0)
                {
                    float3 disk = graph.Disks[diskIndex];
                    int taggedSign = graph.RouteCorners[i].TurnSign;
                    if (taggedSign != 0) sign = -taggedSign;
                    ShipRouteCircle previous = circles[circles.Length - 1];
                    if (previous.DiskIndex == diskIndex && previous.Sign == sign)
                    {
                        previous.SweepHint += math.abs(turn);
                        circles[circles.Length - 1] = previous;
                    }
                    else
                    {
                        var circle = new ShipRouteCircle(disk.xy, disk.z, sign, diskIndex) { SweepHint = math.abs(turn) };
                        circles.Add(circle);
                    }
                }
                else
                {
                    float half = math.abs(turn) * 0.5f;
                    if (half < ShipRouteGeometry.EPSILON) continue;
                    if (collapseLinks && (i == first + 1 && math.distance(position, start) <= MIN_TURN_RADIUS ||
                        i == waypoints.Count - 2 && math.distance(position, goal) <= MIN_TURN_RADIUS))
                    {
                        collapsed = true;
                        continue;
                    }
                    float tangent = math.tan(half);
                    float shorter = math.min(math.distance(position, ShipRouteGeometry.Planar(waypoints[i - 1])),
                        math.distance(position, ShipRouteGeometry.Planar(waypoints[i + 1])));
                    float radius = math.min(turnRadius, 0.5f * shorter / tangent);
                    if (tagged && graph.RouteCorners[i].PortalWidth > 0f)
                        radius = math.min(radius, 0.5f * graph.RouteCorners[i].PortalWidth /
                            math.max(1f / math.cos(half) - 1f, ShipRouteGeometry.EPSILON));
                    float2 offset = -incoming * tangent + ShipRouteGeometry.Right(incoming) * sign;
                    radius = LimitRadius(graph, position, offset, radius);
                    float2 center = position + offset * radius;
                    // Equal turns at both ends of a short leg get fillets capped at half that leg,
                    // which lie on one circle; coincident circles have no tangent, so keep it once.
                    ShipRouteCircle previous = circles[circles.Length - 1];
                    if (previous.DiskIndex < 0 && previous.Sign == sign && previous.Radius > 0f &&
                        math.distance(previous.Center, center) + math.abs(previous.Radius - radius) <= COINCIDENT_TOLERANCE)
                    {
                        previous.SweepHint += math.abs(turn);
                        circles[circles.Length - 1] = previous;
                        continue;
                    }
                    circles.Add(new ShipRouteCircle(center, radius, sign) { SweepHint = math.abs(turn) });
                }
            }
            if (hasWraps) AddWraps(circles, wraps, waypoints.Count - 2, ref nextWrap);
            circles.Add(new ShipRouteCircle(goal, 0f, 1));
            bool directEscape = allowEscape && first == 0;
            // The longer turn direction is kept as a fallback: if the shorter start arc is
            // blocked, the ship turns the other way instead of stopping to turn in place.
            ShipRouteCircle alternateStart = default;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            string startCandidates = pivotStart ? "pivot" : null;
#endif
            if (!pivotStart && first == 0 && math.distancesq(start, goal) > ShipRouteGeometry.EPSILON)
            {
                // Try both turn directions; turning towards the first corner's wrap side
                // can sweep almost a full circle when that corner lies on the other side.
                float2 direction = math.normalizesafe(ShipRouteGeometry.Planar(forward), new float2(0f, 1f));
                float shortest = float.MaxValue;
                // R2 (plan Ship_Speed_Planning_SIPP): a turn radius is speed ÷ turn rate, so a ship slowed to a share of
                // its speed turns on that share of the radius. The widest arc that fits wins; only when even the tightest
                // is blocked does the ship turn in place (no arc fitted at full speed, and ships rotated, then moved).
                // Smallest arc: a third of the turn radius; without hull wraps a map obstacle next to the start may
                // squeeze it to a sixth before the hull turns in place (battle 2026-12-11 22:15: a Captor pivoted 57°
                // with the goal 21° off rather than fly a radius-71 arc).
                for (int pass = 0; pass < 2 && shortest == float.MaxValue && (pass == 0 || !hasWraps); pass++)
                for (int share = START_ARC_SHARES; share >= 1 && shortest == float.MaxValue; share--)
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    float minimumRadius = pass == 0
                        ? turnRadius / START_ARC_SHARES
                        : turnRadius / (START_ARC_SHARES * TIGHT_START_ARC_FACTOR);
                    string rejected = TryStartCircle(graph, start, direction, circles[1], sign,
                        turnRadius * share / START_ARC_SHARES, minimumRadius, directEscape,
                        out ShipRouteCircle circle, out float length, out float sweep);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    startCandidates += string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "{0}{1}:r={2:F0},len={3:F0},sweep={4:F0}{5}", startCandidates == null ? null : ";",
                        sign < 0 ? "left" : "right", circle.Radius, length, math.degrees(sweep),
                        rejected == null ? null : "," + rejected);
#endif
                    if (rejected != null) continue;
                    if (length >= shortest)
                    {
                        alternateStart = circle;
                        continue;
                    }
                    if (circles[0].Radius > 0f) alternateStart = circles[0];
                    shortest = length;
                    circles[0] = circle;
                }
                // T3: no start arc of at least a third of the turn radius reaches the first wrap: the detour is
                // dropped, never flown from a pivot.
                if (hasWraps && shortest == float.MaxValue) return null;
            }
            bool hasStartArc = circles[0].Radius > 0f;
            using var failure = new NativeReference<int>(Allocator.TempJob);
            using var repairMetrics = new NativeReference<int2>(Allocator.TempJob);
            var job = new ShipTangentRouteJob
            {
                Disks = graph.Disks, DiskBuckets = graph.DiskBuckets, Layout = graph.Layout,
                Circles = circles, AlternateStart = alternateStart, Pieces = pieces, Failure = failure,
                Start = start, Height = height, Escape = directEscape, RepairMetrics = repairMetrics
            };
            job.Run();
            if (failure.Value != ShipTangentRouteJob.FAILURE_NONE)
            {
                // The wraps do not fit (a wrap round a hull next to the goal, or overlapping another): no route with
                // them; the caller drops them.
                if (hasWraps) return null;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                ShipTangentFailureSnapshot.Create(graph, waypoints, forward, turnRadius, allowEscape,
                    collapseLinks, buildId, context, job).SaveAndReport();
#endif
                if (collapsed) return null;
                string message = $"[ShipNavigation] Tangent route build failed (code {failure.Value}); " +
                    "following the funnel polyline with turns in place.";
                if (failure.Value == ShipTangentRouteJob.FAILURE_NO_TANGENT)
                    Debug.LogWarning(message);
                else
                    Debug.LogError(message);
                return BuildPolyline(waypoints);
            }
            // T3: the job turned the start arc into a pivot (blocked by the map, or no tangent): same, drop the wraps.
            if (hasWraps && hasStartArc && circles[0].Radius <= 0f) return null;
            if (first > 0) FilletEscapeJoin(graph, pieces, turnRadius, height);
            if (pieces.Length == 0) pieces.Add(ShipRouteGeometry.Line(start, goal, height));
            var route = new ShipRoute(pieces.AsArray());
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            route.StartCandidates = startCandidates;
#endif
            return route;
        }

        /// <returns>
        /// Null when the circle is usable; otherwise why not: <c>blocked</c> (an obstacle at the start side),
        /// <c>tight</c> (shrunk under <paramref name="minimumRadius"/> to fit an obstacle or the first corner; T3: a radius
        /// 1–16 arc was a pivot in all but name), <c>noTangent</c>, or <c>longWay</c> (sweep over
        /// <see cref="MAX_START_SWEEP"/>). Bounds and the escape arc are checked later by the job.
        /// </returns>
        private static string TryStartCircle(IShipPathGraph graph, float2 start, float2 direction,
            ShipRouteCircle target, int sign, float turnRadius, float minimumRadius, bool allowEscape,
            out ShipRouteCircle circle, out float length, out float sweep)
        {
            float2 normal = ShipRouteGeometry.Right(direction) * sign;
            float radius = LimitRadius(graph, start, normal, turnRadius, allowEscape);
            // Keep the start circle disjoint from the first corner circle so both tangents exist.
            float2 delta = target.Center - start;
            float denominator = 2f * (math.dot(normal, delta) + target.Radius);
            if (denominator > 0f)
                radius = math.min(radius, math.max(0f, (math.lengthsq(delta) - target.Radius * target.Radius) /
                    denominator - ShipRouteGeometry.EPSILON));
            circle = new ShipRouteCircle(start + normal * radius, radius, sign);
            length = 0f;
            sweep = 0f;
            if (radius <= MIN_TURN_RADIUS) return "blocked";
            if (radius < minimumRadius) return "tight";
            if (!ShipRouteGeometry.Tangent(circle, target, out float2 exit, out float2 entry)) return "noTangent";
            sweep = ShipRouteGeometry.Sweep(start - circle.Center, exit - circle.Center, sign);
            if (sweep < -ShipRouteGeometry.EPSILON) sweep += 2f * math.PI;
            sweep = math.max(0f, sweep);
            length = sweep * radius + math.distance(exit, entry);
            return sweep > MAX_START_SWEEP ? "longWay" : null;
        }

        // The funnel polyline lies in walkable triangles; the follower turns in place at each corner.
        private static ShipRoute BuildPolyline(IReadOnlyList<Vector3> waypoints)
        {
            var pieces = new List<ShipRoutePiece>(waypoints.Count);
            for (int i = 1; i < waypoints.Count; i++)
            {
                Vector3 delta = waypoints[i] - waypoints[i - 1];
                if (delta.x * delta.x + delta.z * delta.z <= ShipRouteGeometry.EPSILON * ShipRouteGeometry.EPSILON)
                    continue;
                pieces.Add(ShipRoutePiece.Line(waypoints[i - 1], waypoints[i]));
            }
            if (pieces.Count == 0) pieces.Add(ShipRoutePiece.Line(waypoints[0], waypoints[waypoints.Count - 1]));
            return new ShipRoute(pieces);
        }

        // T2: the wraps of every segment up to <segment>, in order, as circles the route turns round (no map disk).
        private static void AddWraps(NativeList<ShipRouteCircle> circles, IReadOnlyList<ShipRouteWrap> wraps,
            int segment, ref int next)
        {
            for (; next < wraps.Count && wraps[next].Segment <= segment; next++)
            {
                ShipRouteWrap wrap = wraps[next];
                circles.Add(new ShipRouteCircle(wrap.Center, wrap.Radius, wrap.Sign));
            }
        }

        private static void FilletEscapeJoin(IShipPathGraph graph, NativeList<ShipRoutePiece> pieces, float turnRadius, float height)
        {
            if (pieces.Length < 2 || pieces[1].Curvature != 0f) return;
            ShipRoutePiece escape = pieces[0];
            ShipRoutePiece next = pieces[1];
            float2 incoming = new float2(math.sin(escape.Heading), math.cos(escape.Heading));
            float2 outgoing = new float2(math.sin(next.Heading), math.cos(next.Heading));
            float turn = math.atan2(-ShipRouteGeometry.Cross(incoming, outgoing), math.dot(incoming, outgoing));
            if (math.abs(turn) < ShipRouteGeometry.EPSILON) return;
            int sign = turn < 0f ? -1 : 1;
            float tangent = math.tan(math.abs(turn) * 0.5f);
            float2 anchor = ShipRouteGeometry.Planar(next.Start);
            float2 offset = -incoming * tangent + ShipRouteGeometry.Right(incoming) * sign;
            float radius = LimitRadius(graph, anchor, offset,
                math.min(turnRadius, 0.5f * math.min(escape.Length, next.Length) / tangent));
            if (radius <= ShipRouteGeometry.EPSILON) return;
            float trim = radius * tangent;
            float2 entry = anchor - incoming * trim;
            var circle = new ShipRouteCircle(anchor + offset * radius, radius, sign);
            ShipRoutePiece arc = ShipRouteGeometry.Arc(circle, entry, math.abs(turn), height);
            if (!ShipRouteGeometry.InsideBounds(arc, graph.Layout)) return;
            pieces[0] = ShipRouteGeometry.Line(ShipRouteGeometry.Planar(escape.Start), entry, height);
            pieces[1] = ShipRouteGeometry.Line(anchor + outgoing * trim, ShipRouteGeometry.Point(next, next.Length), height);
            pieces.Add(default);
            for (int i = pieces.Length - 1; i > 1; i--) pieces[i] = pieces[i - 1];
            pieces[1] = arc;
        }

        private static float LimitRadius(IShipPathGraph graph, float2 anchor, float2 offset, float radius,
            bool allowEscape = false)
        {
            // The entire candidate circle is outside neighbouring disks. Solve the first
            // contact of |disk - (anchor + offset*r)| = diskRadius + r analytically.
            float2 extentMin = math.min(anchor, anchor + offset * radius - radius);
            float2 extentMax = math.max(anchor, anchor + offset * radius + radius);
            int2 first = graph.Layout.Cell(extentMin);
            int2 last = graph.Layout.Cell(extentMax);
            for (int y = first.y; y <= last.y; y++)
            for (int x = first.x; x <= last.x; x++)
            foreach (int index in graph.DiskBuckets.GetValuesForKey(NavMeshBuckets.Key(x, y)))
            {
                float3 disk = graph.Disks[index];
                float2 delta = disk.xy - anchor;
                float c = math.lengthsq(delta) - disk.z * disk.z;
                float b = math.dot(delta, offset) + disk.z;
                float a = math.lengthsq(offset) - 1f;
                if (c < 0f && allowEscape) continue; // CheckStart validates the actual escape arc.
                if (c <= 0f) return 0f;
                if (b <= 0f) continue;
                float discriminant = b * b - a * c;
                if (discriminant < 0f) continue;
                radius = math.min(radius, c / (b + math.sqrt(discriminant)));
            }
            // Full-circle bounds are conservative for the start, and exact arc bounds
            // are checked in the job. Keep the candidate radius here for that check.
            return math.max(0f, radius);
        }
    }
}
