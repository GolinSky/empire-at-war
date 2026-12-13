using System.Collections.Generic;
using EmpireAtWar.Core;
using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// T7 (plan Ship_Speed_Planning_SIPP): where a group order sent its ships. The group's center path runs from
    /// <see cref="From"/> to <see cref="To"/>; each ship flies it shifted by its slot's offset from <see cref="To"/>.
    /// Default (unset) for single-ship orders and orders without a formation point.
    /// </summary>
    public readonly struct ShipGroupFormation
    {
        /// <summary>The ships' center when the order was given.</summary>
        public Vector3 From { get; }
        /// <summary>The order point the slots are laid out round.</summary>
        public Vector3 To { get; }
        /// <summary>The farthest slot's distance from <see cref="To"/> (planar).</summary>
        public float Radius { get; }
        public bool IsSet => Radius > 0f;

        public ShipGroupFormation(Vector3 from, Vector3 to, float radius)
        {
            From = from;
            To = to;
            Radius = radius;
        }

        /// <summary>The formation of ships at <paramref name="origins"/> sent to <paramref name="slots"/> round
        /// <paramref name="point"/>; unset for fewer than two ships.</summary>
        public static ShipGroupFormation Create(IReadOnlyList<Vector3> origins, IReadOnlyList<Vector3> slots,
            Vector3 point)
        {
            if (origins.Count < 2)
            {
                return default;
            }
            Vector3 center = Vector3.zero;
            foreach (Vector3 origin in origins)
            {
                center += origin;
            }
            center /= origins.Count;
            float radius = 0f;
            foreach (Vector3 slot in slots)
            {
                radius = Mathf.Max(radius, PlanarGeometry.Distance(slot, point));
            }
            return new ShipGroupFormation(center, point, radius);
        }
    }
}
