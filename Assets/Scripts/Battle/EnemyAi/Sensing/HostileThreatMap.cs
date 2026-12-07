using System;
using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// P4 (user 2026-12-06): one team-wide grid of known hostile strength. Each confident sighting adds its unit's price
    /// times the intel confidence to its cell, so old sightings fade. Rebuilt with <see cref="TeamAiPicture"/>; read by
    /// route choices that compare places (withdraw points) instead of a fixed radius around one point.
    /// </summary>
    public sealed class HostileThreatMap
    {
        public const float CELL_SIZE = 500f;

        private readonly Dictionary<(int X, int Z), float> _cells = new Dictionary<(int X, int Z), float>();

        public void Clear() => _cells.Clear();

        public void Add(Vector3 position, float value)
        {
            (int X, int Z) key = Cell(position);
            _cells.TryGetValue(key, out float current);
            _cells[key] = current + value;
        }

        /// <summary>Hostile value in the cells whose center lies within <paramref name="radius"/> of <paramref name="point"/>.</summary>
        public float StrengthNear(Vector3 point, float radius)
        {
            (int X, int Z) center = Cell(point);
            int reach = Mathf.CeilToInt(radius / CELL_SIZE);
            float radiusSquared = radius * radius;
            float sum = 0f;
            for (int x = center.X - reach; x <= center.X + reach; x++)
            {
                for (int z = center.Z - reach; z <= center.Z + reach; z++)
            {
                if (!_cells.TryGetValue((x, z), out float value))
                    {
                        continue;
                    }

                    float dx = (x + 0.5f) * CELL_SIZE - point.x;
                float dz = (z + 0.5f) * CELL_SIZE - point.z;
                if (dx * dx + dz * dz <= radiusSquared)
                    {
                        sum += value;
                    }
                }
            }

            return sum;
        }

        private static (int X, int Z) Cell(Vector3 position) =>
            ((int)Math.Floor(position.x / CELL_SIZE), (int)Math.Floor(position.z / CELL_SIZE));
    }
}
