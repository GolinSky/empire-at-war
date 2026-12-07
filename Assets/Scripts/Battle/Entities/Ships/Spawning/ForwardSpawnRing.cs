using System;
using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.Ships
{
    /// <summary>
    /// The forward arrival search (round 5, E1b): per unit, <see cref="POINTS"/> fixed points on a ring of
    /// <see cref="RADIUS"/>, the first straight away from the enemy, then alternating left and right; at most
    /// <see cref="MAX_UNITS"/> units. The cheap open test runs before the hull test. When every point failed and some
    /// failed only on the hull test (own or hostile ships stand on the ring), the same units are tried once more on a
    /// ring of <see cref="WIDE_RADIUS"/> in the same call (W40: 50 of 64 late points were <c>notClear</c>).
    /// </summary>
    public static class ForwardSpawnRing
    {
        public const float RADIUS = 250f;
        public const int POINTS = 8;
        public const int MAX_UNITS = 3;
        public const float WIDE_RADIUS = 2f * RADIUS;
        /// <summary>Flank turns (degrees) around the enemy centre, both sides, nearest the fight first.</summary>
        public static readonly float[] FLANK_ANGLES = { 50f, -50f, 70f, -70f, 90f, -90f };

        /// <summary>
        /// The first open and clear point among <paramref name="units"/> turned around <paramref name="enemyCentre"/>
        /// by <see cref="FLANK_ANGLES"/>: the enemy's side, at the unit's range from it.
        /// </summary>
        public static bool TryFindFlank(IReadOnlyList<Vector3> units, Vector3 enemyCentre, Func<Vector3, bool> isOpen,
            Func<Vector3, bool> isClear, out Vector3 position)
        {
            int count = Mathf.Min(units.Count, MAX_UNITS);
            for (int unit = 0; unit < count; unit++)
            {
                Vector2 offset = new Vector2(units[unit].x - enemyCentre.x, units[unit].z - enemyCentre.z);
                foreach (float degrees in FLANK_ANGLES)
                {
                    float radians = degrees * Mathf.Deg2Rad;
                    float cos = Mathf.Cos(radians);
                    float sin = Mathf.Sin(radians);
                    position = new Vector3(enemyCentre.x + offset.x * cos - offset.y * sin, 0f,
                        enemyCentre.z + offset.x * sin + offset.y * cos);
                    if (isOpen(position) && isClear(position)) return true;
                }
            }
            position = default;
            return false;
        }

        public static bool TryFind(IReadOnlyList<Vector3> units, Vector3 awayFrom, Func<Vector3, bool> isOpen,
            Func<Vector3, bool> isClear, out Vector3 position, out ForwardSpawnAttempt attempt)
        {
            attempt = new ForwardSpawnAttempt { UnitIndex = -1 };
            if (TryRing(units, awayFrom, isOpen, isClear, RADIUS, ref attempt, out position)) return true;
            return attempt.NotClear > 0 &&
                   TryRing(units, awayFrom, isOpen, isClear, WIDE_RADIUS, ref attempt, out position);
        }

        private static bool TryRing(IReadOnlyList<Vector3> units, Vector3 awayFrom, Func<Vector3, bool> isOpen,
            Func<Vector3, bool> isClear, float radius, ref ForwardSpawnAttempt attempt, out Vector3 position)
        {
            int count = Mathf.Min(units.Count, MAX_UNITS);
            for (int unit = 0; unit < count; unit++)
            {
                Vector3 center = units[unit];
                Vector2 away = new Vector2(center.x - awayFrom.x, center.z - awayFrom.z);
                float baseAngle = away.sqrMagnitude > 1e-6f ? Mathf.Atan2(away.y, away.x) : 0f;
                for (int point = 0; point < POINTS; point++)
                {
                    // 0, +45, -45, +90, -90, +135, -135, 180 degrees from straight away.
                    int step = (point + 1) / 2;
                    float sign = point % 2 == 1 ? 1f : -1f;
                    float angle = baseAngle + sign * step * (2f * Mathf.PI / POINTS);
                    position = new Vector3(center.x + Mathf.Cos(angle) * radius, 0f,
                        center.z + Mathf.Sin(angle) * radius);
                    attempt.Points++;
                    if (!isOpen(position))
                    {
                        attempt.NotOpen++;
                        continue;
                    }
                    if (!isClear(position))
                    {
                        attempt.NotClear++;
                        continue;
                    }
                    attempt.UnitIndex = unit;
                    return true;
                }
            }

            position = default;
            return false;
        }
    }
}
