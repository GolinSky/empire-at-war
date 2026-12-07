using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>Zone lookups the AI planners share: the main zone, the nearest neighbour, zone membership, opening home.</summary>
    internal static class EnemyZoneGeometry
    {
        internal static ReinforcementZone GetCenter(IReadOnlyList<ReinforcementZone> zones)
        {
            foreach (ReinforcementZone zone in zones)
            {
                if (zone.IsMain)
                {
                    return zone;
                }
            }

            return null;
        }

        /// <summary>Center of the main (center) zone; null on a map without one.</summary>
        internal static Vector3? GetCenterPosition(IReadOnlyList<ReinforcementZone> zones) => GetCenter(zones)?.Center;

        internal static ReinforcementZone GetNeighbour(IReadOnlyList<ReinforcementZone> zones,
            Vector3 home, ReinforcementZone exclude = null)
        {
            ReinforcementZone closest = null;
            float distance = float.PositiveInfinity;
            foreach (ReinforcementZone zone in zones)
            {
                if (!zone.IsCapturable || zone.IsMain || zone == exclude)
                {
                    continue;
                }

                float candidate = PlanarDistanceSquared(home, zone.Center);
                if (candidate >= distance)
                {
                    continue;
                }

                closest = zone;
                distance = candidate;
            }
            return closest;
        }

        internal static bool IsInZone(ReinforcementZone zone, Vector3 position) =>
            PlanarDistanceSquared(zone.Center, position) <= 4f * zone.Radius * zone.Radius;

        internal static Vector3 GetOpeningHome(AiWorldSnapshot world, PlayerId owner, Vector3 fallback)
        {
            foreach (AiWorldSnapshot.Entry station in world.Bases)
            {
                if (station.Owner == owner)
                {
                    return station.Position;
                }
            }

            return fallback;
        }

        /// <summary>Distance on the map plane (height ignored).</summary>
        internal static float PlanarDistance(Vector3 a, Vector3 b)
        {
            Vector3 offset = a - b;
            offset.y = 0f;
            return offset.magnitude;
        }

        internal static float PlanarDistanceSquared(Vector3 a, Vector3 b)
        {
            Vector3 offset = a - b;
            offset.y = 0f;
            return offset.sqrMagnitude;
        }

    }
}
