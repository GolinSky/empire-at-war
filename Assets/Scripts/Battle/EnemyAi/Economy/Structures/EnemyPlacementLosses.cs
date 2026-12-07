using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Where own structures were lost: the last <see cref="MAX_RECENT_DESTROYED_POSITIONS"/> destroyed structure points
    /// (no new structure right there) and every lost own base (its area stays closed for the battle), with the time the
    /// last base fell (miner pause). One per <see cref="EnemyStructurePlacementService"/>.
    /// </summary>
    internal sealed class EnemyPlacementLosses
    {
        private const int MAX_RECENT_DESTROYED_POSITIONS = 10;
        private const float DESTROYED_POSITION_EXCLUSION_RADIUS = 32f;
        /// <summary>A lost own base closes its station radius plus this distance for the rest of the battle.</summary>
        private const float LOST_BASE_CLOSED_MARGIN = 400f;

        private readonly Queue<Vector3> _recentDestroyedPositions = new Queue<Vector3>();
        private readonly List<Vector3> _lostBases = new List<Vector3>();
        private readonly float _placementRadius;
        private readonly float _stationRadius;

        internal EnemyPlacementLosses(float placementRadius, float stationRadius)
        {
            _placementRadius = placementRadius;
            _stationRadius = stationRadius;
        }

        /// <summary>Battle time the last tracked own base was found destroyed; negative infinity before.</summary>
        internal float BaseLostAt { get; private set; } = float.NegativeInfinity;

        internal void RecordDestroyed(Vector3 position)
        {
            if (_recentDestroyedPositions.Count == MAX_RECENT_DESTROYED_POSITIONS)
            {
                _recentDestroyedPositions.Dequeue();
            }

            _recentDestroyedPositions.Enqueue(position);
        }

        internal void RecordBaseLost(Vector3 center, float now)
        {
            _lostBases.Add(center);
            BaseLostAt = now;
        }

        internal void Clear()
        {
            _recentDestroyedPositions.Clear();
            _lostBases.Clear();
            BaseLostAt = float.NegativeInfinity;
        }

        internal bool IsNearRecentDestroyedPosition(Vector3 candidate)
        {
            float exclusionRadiusSquared =
                Mathf.Pow(Mathf.Max(DESTROYED_POSITION_EXCLUSION_RADIUS, _placementRadius), 2f);
            foreach (Vector3 destroyedPosition in _recentDestroyedPositions)
            {
                if ((candidate - destroyedPosition).sqrMagnitude <= exclusionRadiusSquared)
                {
                    return true;
                }
            }

            return false;
        }

        internal bool IsInLostBaseArea(Vector3 candidate)
        {
            float closed = _stationRadius + LOST_BASE_CLOSED_MARGIN;
            foreach (Vector3 lost in _lostBases)
            {
                if (EnemyZoneGeometry.PlanarDistanceSquared(candidate, lost) <= closed * closed)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Planar distance to the nearest recent destroyed point; positive infinity when none.</summary>
        internal float GetNearestDestroyedDistance(Vector3 position)
        {
            float destroyedDistance = float.PositiveInfinity;
            foreach (Vector3 destroyed in _recentDestroyedPositions)
            {
                destroyedDistance = Mathf.Min(destroyedDistance, Vector2.Distance(
                    new Vector2(position.x, position.z), new Vector2(destroyed.x, destroyed.z)));
            }

            return destroyedDistance;
        }
    }
}
