using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// Routes round other ships (plan Ship_Speed_Planning_SIPP, T2): the first hull the own hull would touch along the
    /// route gets circles the tangent builder wraps (<see cref="ShipRouteWrap"/>, one per corner on the passing side):
    /// arc off the bow, tangent, arcs round the hull at no less than the own turn radius, tangent, on. Ships never
    /// enter the nav mesh.
    /// </summary>
    internal static class ShipHullDetours
    {
        // At most this many hulls deep: past that the crowd is for speed planning.
        private const int MAX_WRAPS = 2;

        /// <summary>
        /// The route round the blockers on <paramref name="direct"/>, or <paramref name="direct"/> itself when nothing
        /// is in the way or no wrap fits. <paramref name="detour"/>: where the first wrap's arc starts.
        /// </summary>
        public static ShipRoute Build(IShipPathGraph graph, IReadOnlyList<Vector3> waypoints, Vector3 forward,
            float turnRadius, bool allowEscape, ShipTangentFailureSnapshot.AgentContext context, bool pivotStart,
            ShipRoute direct, IReadOnlyList<ShipRouteBlocker> blockers, float halfLength, float halfWidth, float speed,
            out Vector3? detour)
        {
            detour = null;
            if (blockers == null || blockers.Count == 0) return direct;
            var wraps = new List<ShipRouteWrap>(MAX_WRAPS);
            var trial = new List<ShipRouteWrap>(MAX_WRAPS);
            var bestWraps = new List<ShipRouteWrap>(MAX_WRAPS);
            ShipRoute route = direct;
            for (int depth = 0; depth < MAX_WRAPS; depth++)
            {
                if (!ShipRouteSweep.FirstHit(route, blockers, halfLength, halfWidth, speed, out int hit,
                        out float hitDistance, out Vector2 heading))
                    break;
                ShipRouteBlocker blocker = blockers[hit];
                // T4: a flying ship is wrapped where it will be when this ship gets there.
                ShipHullBox box = blocker.At(hitDistance / Mathf.Max(speed, Mathf.Epsilon));
                FindSegment(waypoints, box.Center, out int segment, out float along);
                ShipRoute best = null;
                // Right of the hull = a left turn round it (sign -1); an oncoming ship is passed keeping right.
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    if (blocker.KeepRight && sign > 0) continue;
                    trial.Clear();
                    trial.AddRange(wraps);
                    ShipRouteSweep.AddWrap(trial, box, heading, sign, halfWidth, turnRadius, segment, along);
                    trial.Sort(CompareWraps);
                    ShipRoute candidate = ShipTangentRouteBuilder.Build(graph, waypoints, forward, turnRadius,
                        allowEscape, context, pivotStart, trial);
                    if (candidate == null || ShipRouteSweep.Hits(candidate, blocker, halfLength, halfWidth, speed) ||
                        best != null && candidate.Length >= best.Length)
                        continue;
                    best = candidate;
                    bestWraps.Clear();
                    bestWraps.AddRange(trial);
                }
                if (best == null) break;
                route = best;
                wraps.Clear();
                wraps.AddRange(bestWraps);
            }
            if (wraps.Count > 0) detour = FindWrapEntry(route, wraps);
            return route;
        }

        // The waypoint segment closest to the hull (earliest on a tie) and how far along it the hull lies.
        private static void FindSegment(IReadOnlyList<Vector3> waypoints, Vector2 point, out int segment,
            out float along)
        {
            segment = 0;
            along = 0f;
            float nearest = float.MaxValue;
            for (int i = 0; i < waypoints.Count - 1; i++)
            {
                var a = new Vector2(waypoints[i].x, waypoints[i].z);
                Vector2 leg = new Vector2(waypoints[i + 1].x, waypoints[i + 1].z) - a;
                float length = leg.magnitude;
                float t = length > Mathf.Epsilon ? Mathf.Clamp(Vector2.Dot(point - a, leg / length), 0f, length) : 0f;
                Vector2 closest = length > Mathf.Epsilon ? a + leg / length * t : a;
                float distance = (point - closest).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance;
                segment = i;
                along = t;
            }
        }

        private static int CompareWraps(ShipRouteWrap a, ShipRouteWrap b) =>
            a.Segment != b.Segment ? a.Segment.CompareTo(b.Segment) : a.Along.CompareTo(b.Along);

        // Telemetry: the start of the first arc the route flies round a wrap circle.
        private static Vector3? FindWrapEntry(ShipRoute route, List<ShipRouteWrap> wraps)
        {
            foreach (ShipRoutePiece piece in route.Pieces)
            {
                if (piece.Curvature == 0f) continue;
                float2 start = ShipRouteGeometry.Planar(piece.Start);
                float2 tangent = ShipRouteGeometry.Planar(piece.InitialTangent);
                float2 center = start + ShipRouteGeometry.Right(tangent) / piece.Curvature;
                foreach (ShipRouteWrap wrap in wraps)
                {
                    if (math.distance(center, wrap.Center) <= 1f &&
                        Mathf.Abs(1f / Mathf.Abs(piece.Curvature) - wrap.Radius) <= 1f)
                        return piece.Start;
                }
            }
            return null;
        }
    }
}
