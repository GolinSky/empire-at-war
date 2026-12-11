using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// Route overlay for ships (plan Ship_Speed_Planning_SIPP, R1/R3): before the arcs are built, every straight leg that
    /// runs through another ship (<see cref="ShipRouteBlocker"/>) gets two waypoints beside it, on the far side of a
    /// parked hull or on the right of an oncoming ship's path. Map obstacles stay with the nav mesh; a detour that would
    /// hit one is not taken. Ships themselves never enter the nav mesh (a mesh rebuild per parked ship is too costly).
    /// </summary>
    internal static class ShipRouteDetours
    {
        // A route detours round at most this many ships; more is a crowd for speed planning and the spacing pass.
        private const int MAX_DETOURS = 6;

        public static void Insert(List<Vector3> waypoints, IReadOnlyList<ShipRouteBlocker> blockers, float ownRadius,
            IReadOnlyList<ObstacleContact> contacts, float height, float heightTolerance, float clearance)
        {
            if (blockers == null || blockers.Count == 0 || waypoints.Count < 2) return;
            var passed = new HashSet<int>();
            for (int segment = 0; segment < waypoints.Count - 1 && passed.Count < MAX_DETOURS;)
            {
                if (!TryDetour(waypoints, segment, blockers, passed, ownRadius, contacts, height, heightTolerance,
                        clearance))
                {
                    segment++;
                }
            }
        }

        // Finds the first blocker along waypoints[segment]→[segment + 1] and inserts the detour; true when inserted (the
        // new first leg is checked again).
        private static bool TryDetour(List<Vector3> waypoints, int segment, IReadOnlyList<ShipRouteBlocker> blockers,
            HashSet<int> passed, float ownRadius, IReadOnlyList<ObstacleContact> contacts, float height,
            float heightTolerance, float clearance)
        {
            Vector3 a3 = waypoints[segment];
            Vector3 b3 = waypoints[segment + 1];
            var a = new Vector2(a3.x, a3.z);
            Vector2 leg = new Vector2(b3.x, b3.z) - a;
            float length = leg.magnitude;
            if (length <= Mathf.Epsilon) return false;
            Vector2 forward = leg / length;
            var right = new Vector2(forward.y, -forward.x);

            int first = -1;
            float firstEntry = float.MaxValue;
            float firstExit = 0f;
            float firstOffset = 0f;
            float firstAlternate = 0f;
            for (int i = 0; i < blockers.Count; i++)
            {
                if (passed.Contains(i)) continue;
                ShipRouteBlocker blocker = blockers[i];
                float reach = ownRadius + blocker.Radius;
                float fromAlong = Vector2.Dot(blocker.From - a, forward);
                float toAlong = Vector2.Dot(blocker.To - a, forward);
                float fromSide = Vector2.Dot(blocker.From - a, right);
                float toSide = Vector2.Dot(blocker.To - a, right);
                float entry = Mathf.Min(fromAlong, toAlong) - reach;
                float exit = Mathf.Max(fromAlong, toAlong) + reach;
                if (exit < 0f || entry > length) continue;
                bool crosses = Mathf.Sign(fromSide) != Mathf.Sign(toSide);
                if (!crosses && Mathf.Min(Mathf.Abs(fromSide), Mathf.Abs(toSide)) >= reach) continue;
                // Start or goal inside it: no detour helps (the spacing pass separates those).
                if (DistanceToBlocker(a, blocker) < reach || DistanceToBlocker(new Vector2(b3.x, b3.z), blocker) < reach)
                    continue;
                if (entry >= firstEntry) continue;
                first = i;
                firstEntry = entry;
                firstExit = exit;
                float rightmost = Mathf.Max(fromSide, toSide);
                float leftmost = Mathf.Min(fromSide, toSide);
                // Lateral offset of the detour lane: right of the blocker's rightmost point, or left of its leftmost.
                float passRight = rightmost + reach;
                float passLeft = leftmost - reach;
                bool keepRight = blocker.KeepRight || Mathf.Abs(passRight) <= Mathf.Abs(passLeft);
                firstOffset = keepRight ? passRight : passLeft;
                firstAlternate = blocker.KeepRight ? float.NaN : keepRight ? passLeft : passRight;
            }
            if (first < 0) return false;
            passed.Add(first);

            float along0 = Mathf.Clamp(firstEntry, 0f, length);
            float along1 = Mathf.Clamp(firstExit, along0, length);
            if (Place(waypoints, segment, a, forward, right, along0, along1, firstOffset, contacts, height,
                    heightTolerance, clearance))
                return true;
            return !float.IsNaN(firstAlternate) && Place(waypoints, segment, a, forward, right, along0, along1,
                firstAlternate, contacts, height, heightTolerance, clearance);
        }

        private static bool Place(List<Vector3> waypoints, int segment, Vector2 a, Vector2 forward, Vector2 right,
            float along0, float along1, float offset, IReadOnlyList<ObstacleContact> contacts, float height,
            float heightTolerance, float clearance)
        {
            Vector3 start = waypoints[segment];
            Vector3 end = waypoints[segment + 1];
            Vector2 p0 = a + forward * along0 + right * offset;
            Vector2 p1 = a + forward * along1 + right * offset;
            var w0 = new Vector3(p0.x, start.y, p0.y);
            var w1 = new Vector3(p1.x, end.y, p1.y);
            if (!ShipAvoidancePlanner.IsSegmentClear(start, w0, contacts, height, heightTolerance, clearance) ||
                !ShipAvoidancePlanner.IsSegmentClear(w0, w1, contacts, height, heightTolerance, clearance) ||
                !ShipAvoidancePlanner.IsSegmentClear(w1, end, contacts, height, heightTolerance, clearance))
                return false;
            waypoints.Insert(segment + 1, w1);
            waypoints.Insert(segment + 1, w0);
            return true;
        }

        private static float DistanceToBlocker(Vector2 point, in ShipRouteBlocker blocker)
        {
            Vector2 span = blocker.To - blocker.From;
            float t = span.sqrMagnitude > Mathf.Epsilon
                ? Mathf.Clamp01(Vector2.Dot(point - blocker.From, span) / span.sqrMagnitude)
                : 0f;
            return Vector2.Distance(point, blocker.From + span * t);
        }
    }
}
