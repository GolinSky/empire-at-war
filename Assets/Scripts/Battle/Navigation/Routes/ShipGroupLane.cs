using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// T7 (plan Ship_Speed_Planning_SIPP): one ship's lane of a group route. The group's center path is shifted by the
    /// ship's slot offset (its destination minus the formation point), so the lanes of one order run side by side and
    /// never cross. The ship joins its lane at the first corner still ahead of it; corners it has passed are dropped.
    /// </summary>
    internal static class ShipGroupLane
    {
        // A destination this far past the formation's farthest slot is not a slot of the order (closeIn, attack legs).
        private const float SLOT_TOLERANCE = 1f;

        /// <summary>
        /// Fills <paramref name="waypoints"/> with origin, the shifted corners of <paramref name="centerPath"/> still
        /// ahead, and the destination. False (waypoints untouched) when the path has no corner, the destination is not
        /// one of the formation's slots, or every corner is behind the ship.
        /// </summary>
        public static bool TryBuild(IReadOnlyList<Vector3> centerPath, ShipGroupFormation formation, Vector3 origin,
            Vector3 destination, List<Vector3> waypoints)
        {
            if (centerPath == null || centerPath.Count < 3 || !formation.IsSet)
            {
                return false;
            }
            Vector3 offset = destination - formation.To;
            offset.y = 0f;
            if (offset.magnitude > formation.Radius + SLOT_TOLERANCE)
            {
                return false;
            }
            int first = 1;
            int last = centerPath.Count - 2;
            while (first <= last && IsPassed(centerPath, first, offset, origin))
            {
                first++;
            }
            if (first > last)
            {
                return false;
            }
            waypoints.Clear();
            waypoints.Add(origin);
            for (int i = first; i <= last; i++)
            {
                Vector3 corner = centerPath[i] + offset;
                corner.y = origin.y;
                waypoints.Add(corner);
            }
            destination.y = origin.y;
            waypoints.Add(destination);
            return true;
        }

        // The ship is level with or past the shifted corner, measured along the center leg that arrives at it.
        private static bool IsPassed(IReadOnlyList<Vector3> centerPath, int corner, Vector3 offset, Vector3 origin)
        {
            Vector3 leg = centerPath[corner] - centerPath[corner - 1];
            Vector3 toShip = origin - (centerPath[corner] + offset);
            return leg.x * toShip.x + leg.z * toShip.z >= 0f;
        }
    }
}
