using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// Route overlay for ships (plan Ship_Speed_Planning_SIPP, R1/R3): before the arcs are built, every straight leg that
    /// runs through another ship (<see cref="ShipRouteBlocker"/>) gets two waypoints beside it, on the far side of a
    /// parked hull or on the right of an oncoming ship's path. Map obstacles stay with the nav mesh; a detour that would
    /// hit one is not taken. Ships themselves never enter the nav mesh (a mesh rebuild per parked ship is too costly).
    /// T1: a leg runs through a ship when the own hull box swept along it touches that ship's hull box.
    /// </summary>
    internal static class ShipRouteDetours
    {
        // A route detours round at most this many ships; more is a crowd for speed planning and the spacing pass.
        private const int MAX_DETOURS = 6;

        public static void Insert(List<Vector3> waypoints, IReadOnlyList<ShipRouteBlocker> blockers,
            float ownHalfLength, float ownHalfWidth, IReadOnlyList<ObstacleContact> contacts, float height,
            float heightTolerance, float clearance)
        {
            if (blockers == null || blockers.Count == 0 || waypoints.Count < 2) return;
            var passed = new HashSet<int>();
            for (int segment = 0; segment < waypoints.Count - 1 && passed.Count < MAX_DETOURS;)
            {
                if (!TryDetour(waypoints, segment, blockers, passed, ownHalfLength, ownHalfWidth, contacts, height,
                        heightTolerance, clearance))
                {
                    segment++;
                }
            }
        }

        // Finds the first blocker along waypoints[segment]→[segment + 1] and inserts the detour; true when inserted (the
        // new first leg is checked again).
        private static bool TryDetour(List<Vector3> waypoints, int segment, IReadOnlyList<ShipRouteBlocker> blockers,
            HashSet<int> passed, float ownHalfLength, float ownHalfWidth, IReadOnlyList<ObstacleContact> contacts,
            float height, float heightTolerance, float clearance)
        {
            Vector3 a3 = waypoints[segment];
            Vector3 b3 = waypoints[segment + 1];
            var a = new Vector2(a3.x, a3.z);
            var b = new Vector2(b3.x, b3.z);
            Vector2 leg = b - a;
            float length = leg.magnitude;
            if (length <= Mathf.Epsilon) return false;
            Vector2 forward = leg / length;
            var right = new Vector2(forward.y, -forward.x);
            float margin = ShipRouteSweep.Margin(ownHalfWidth);
            float reachAlong = ownHalfLength + margin;
            float reachSide = ownHalfWidth + margin;
            ShipHullBox swept = ShipRouteSweep.Leg(a, b, ownHalfLength, ownHalfWidth);
            ShipHullBox atStart = ShipRouteSweep.At(a, forward, ownHalfLength, ownHalfWidth);
            ShipHullBox atEnd = ShipRouteSweep.At(b, forward, ownHalfLength, ownHalfWidth);

            int first = -1;
            float firstEntry = float.MaxValue;
            float firstExit = 0f;
            float firstOffset = 0f;
            float firstAlternate = 0f;
            for (int i = 0; i < blockers.Count; i++)
            {
                if (passed.Contains(i)) continue;
                ShipRouteBlocker blocker = blockers[i];
                if (!ShipHullBox.Overlaps(swept, blocker.Box)) continue;
                // Start or goal inside it: no detour helps.
                if (ShipHullBox.Overlaps(atStart, blocker.Box) || ShipHullBox.Overlaps(atEnd, blocker.Box)) continue;
                Project(blocker.Box, a, forward, right, out float minAlong, out float maxAlong, out float minSide,
                    out float maxSide);
                float entry = minAlong - reachAlong;
                if (entry >= firstEntry) continue;
                first = i;
                firstEntry = entry;
                firstExit = maxAlong + reachAlong;
                // Lateral offset of the detour lane: right of the hull's rightmost corner, or left of its leftmost.
                float passRight = maxSide + reachSide;
                float passLeft = minSide - reachSide;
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

        // The box's corners on the leg's axes, from the leg start.
        private static void Project(in ShipHullBox box, Vector2 origin, Vector2 forward, Vector2 right,
            out float minAlong, out float maxAlong, out float minSide, out float maxSide)
        {
            var side = new Vector2(box.Forward.y, -box.Forward.x);
            Vector2 center = box.Center - origin;
            float alongReach = box.HalfLength * Mathf.Abs(Vector2.Dot(box.Forward, forward)) +
                box.HalfWidth * Mathf.Abs(Vector2.Dot(side, forward));
            float sideReach = box.HalfLength * Mathf.Abs(Vector2.Dot(box.Forward, right)) +
                box.HalfWidth * Mathf.Abs(Vector2.Dot(side, right));
            float along = Vector2.Dot(center, forward);
            float across = Vector2.Dot(center, right);
            minAlong = along - alongReach;
            maxAlong = along + alongReach;
            minSide = across - sideReach;
            maxSide = across + sideReach;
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
    }
}
