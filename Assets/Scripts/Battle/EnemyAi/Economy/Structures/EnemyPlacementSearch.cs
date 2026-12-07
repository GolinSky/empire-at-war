using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using System;
using Unity.Profiling;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// The ring search behind every structure placement: <see cref="RING_COUNT"/> rings around an anchor, rings growing
    /// over the map, the map-bounds and away-from-hostiles filters, the hostile-reach safety test, and the search
    /// counters with their <c>placement-search</c> row. One per <see cref="EnemyStructurePlacementService"/>.
    /// </summary>
    internal sealed class EnemyPlacementSearch
    {
        internal const int RING_COUNT = 3;
        internal const float RING_SPACING = 12f;
        internal const int POSITIONS_PER_RING = 32;
        /// <summary>Distance between rings and between candidates on a ring in the map-wide search.</summary>
        internal const float WIDE_SEARCH_SPACING = 48f;
        private const float MINIMUM_ANCHOR_DISTANCE = 64f;

        private static readonly ProfilerMarker _nearMarker = new ProfilerMarker("EnemyAI.Placement.Near");
        private static readonly ProfilerMarker _mapMarker = new ProfilerMarker("EnemyAI.Placement.Map");
        private static readonly ProfilerMarker _safetyMarker = new ProfilerMarker("EnemyAI.Placement.IsPlacementSafe");

        private readonly PlayerSlot _owner;
        private readonly IMapModelObserver _mapModel;
        private readonly PlacementThreatSnapshot _threats;
        private readonly float _placementRadius;
        private int _candidatesTested;
        private int _safetyChecks;

        internal EnemyPlacementSearch(PlayerSlot owner, IMapModelObserver mapModel, PlacementThreatSnapshot threats,
            float placementRadius)
        {
            _owner = owner;
            _mapModel = mapModel;
            _threats = threats;
            _placementRadius = placementRadius;
        }

        /// <summary>
        /// Set by the owner around one search: only candidates on the half facing away from this direction (relative to
        /// the anchor) count. Null: every direction.
        /// </summary>
        internal Vector2? AwayFrom { get; set; }

        internal void ResetCounters()
        {
            _candidatesTested = 0;
            _safetyChecks = 0;
        }

        internal bool IsPlacementSafe(Vector3 candidate)
        {
            using var sample = _safetyMarker.Auto();
            _safetyChecks++;
            return _threats.IsSafe(candidate.x, candidate.z, _placementRadius);
        }

        internal bool TryGetPositionNear(Vector3 anchor, float anchorRadius, Func<Vector3, bool> accept,
            out Vector3 position)
        {
            using var sample = _nearMarker.Auto();
            float firstRadius = GetFirstRingRadius(anchorRadius);
            for (int ring = 0; ring < RING_COUNT; ring++)
            {
                if (TryGetPositionOnRing(anchor, firstRadius + ring * RING_SPACING, POSITIONS_PER_RING,
                        accept, out position))
                {
                    return true;
                }
            }

            position = default;
            return false;
        }

        /// <summary>Rings growing outward from the station until they leave the map; the nearest match wins.</summary>
        internal bool TrySearchMap(Vector3 origin, float originRadius, Func<Vector3, bool> accept, string search,
            out Vector3 position)
        {
            using var sample = _mapMarker.Auto();
            Vector2 min = _mapModel.SizeRange.Min;
            Vector2 max = _mapModel.SizeRange.Max;
            float maxRadius = Vector2.Distance(min, max);
            int rings = 0;
            for (float radius = GetFirstRingRadius(originRadius); radius <= maxRadius; radius += WIDE_SEARCH_SPACING)
            {
                rings++;
                int count = Mathf.Max(POSITIONS_PER_RING,
                    Mathf.CeilToInt(2f * Mathf.PI * radius / WIDE_SEARCH_SPACING));
                if (TryGetPositionOnRing(origin, radius, count, accept, out position))
                {
                    RecordWideSearch(search, rings, true);
                    return true;
                }
            }

            position = default;
            RecordWideSearch(search, rings, false);
            return false;
        }

        private void RecordWideSearch(string search, int rings, bool found)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (rings <= RING_COUNT || !Application.isPlaying)
            {
                return;
            }

            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "placement-search",
                $"search={search};rings={rings};candidates={_candidatesTested};safetyChecks={_safetyChecks};source={(found ? "map" : "none")}");
#endif
        }

        private bool TryGetPositionOnRing(Vector3 anchor, float radius, int count, Func<Vector3, bool> accept,
            out Vector3 position)
        {
            var bounds = _mapModel.SizeRange;
            for (int index = 0; index < count; index++)
            {
                float angle = index * (2f * Mathf.PI / count);
                Vector3 candidate = new Vector3(
                    anchor.x + Mathf.Cos(angle) * radius,
                    0f,
                    anchor.z + Mathf.Sin(angle) * radius);
                if (!InBounds(candidate, bounds) || !IsAwayFromHostiles(candidate, anchor))
                {
                    continue;
                }

                _candidatesTested++;
                if (!accept(candidate))
                {
                    continue;
                }

                position = candidate;
                return true;
            }

            position = default;
            return false;
        }

        internal bool InBounds(Vector3 candidate, Vector2Range bounds) =>
            candidate.x - _placementRadius >= bounds.Min.x &&
            candidate.x + _placementRadius <= bounds.Max.x &&
            candidate.z - _placementRadius >= bounds.Min.y &&
            candidate.z + _placementRadius <= bounds.Max.y;

        internal float GetFirstRingRadius(float anchorRadius) =>
            Mathf.Max(MINIMUM_ANCHOR_DISTANCE, anchorRadius + _placementRadius + RING_SPACING);

        private bool IsAwayFromHostiles(Vector3 candidate, Vector3 anchor) =>
            AwayFrom == null ||
            Vector2.Dot(new Vector2(candidate.x - anchor.x, candidate.z - anchor.z), AwayFrom.Value) <= 0f;
    }
}
