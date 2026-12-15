using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// Plan Ship_Height_Separation (HS2): whether a hull can change height without entering a map obstacle or dropping
    /// to the map floor. Checks contacts directly: a swept span never builds a new nav graph. Ships are not checked here.
    /// </summary>
    internal static class ShipClimbCheck
    {
        // Same sampling as ShipRouteSweep.CollectHits.
        private const float MIN_STEP = 1f;

        /// <summary>The hull box at one place, over every height of <paramref name="swept"/>.</summary>
        public static bool IsClear(in ShipHullBox hull, ShipHullSpan swept, IReadOnlyList<ObstacleContact> obstacles,
            float floor)
        {
            return swept.Bottom > floor && !TouchesObstacle(hull, swept, obstacles);
        }

        /// <summary>The hull anywhere on its route between <paramref name="fromDistance"/> and
        /// <paramref name="toDistance"/>, over every height of <paramref name="swept"/>.</summary>
        public static bool IsClear(ShipRoute route, float fromDistance, float toDistance, float halfLength,
            float halfWidth, ShipHullSpan swept, IReadOnlyList<ObstacleContact> obstacles, float floor)
        {
            if (swept.Bottom <= floor) return false;
            float from = Mathf.Clamp(fromDistance, 0f, route.Length);
            float to = Mathf.Clamp(toDistance, from, route.Length);
            float step = Mathf.Max(halfLength, MIN_STEP);
            int count = Mathf.CeilToInt((to - from) / step);
            int piece = 0;
            for (int k = 0; k <= count; k++)
            {
                float at = Mathf.Min(from + k * step, to);
                Vector3 point = route.EvaluateDistance(at, ref piece, out Vector3 tangent, out _);
                // Stretched by half a step fore and aft: the samples cover the stretch between them.
                var hull = new ShipHullBox(new Vector2(point.x, point.z), Direction(tangent), halfLength + 0.5f * step,
                    halfWidth);
                if (TouchesObstacle(hull, swept, obstacles)) return false;
            }
            return true;
        }

        private static bool TouchesObstacle(in ShipHullBox hull, ShipHullSpan swept,
            IReadOnlyList<ObstacleContact> obstacles)
        {
            for (int i = 0; i < obstacles.Count; i++)
            {
                ObstacleContact contact = obstacles[i];
                if (contact.IsShip || !swept.Overlaps(new ShipHullSpan(contact.Bottom, contact.Top))) continue;
                if (hull.OverlapsDisc(new Vector2(contact.Position.x, contact.Position.z), contact.Radius)) return true;
            }
            return false;
        }

        private static Vector2 Direction(Vector3 tangent)
        {
            var planar = new Vector2(tangent.x, tangent.z);
            return planar.sqrMagnitude > float.Epsilon ? planar.normalized : Vector2.up;
        }
    }
}
