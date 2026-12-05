using System.Collections.Generic;
using UnityEngine;
using EmpireAtWar.Battle.EnemyAi;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>No own unit to spawn beside: forward deployment falls back to the relay or station search.</summary>
    public sealed class NoForwardSpawnAnchors : IEnemyForwardSpawnAnchors
    {
        public static readonly NoForwardSpawnAnchors Instance = new NoForwardSpawnAnchors();

        public bool Collect(Vector3 task, IReadOnlyList<Vector3> landedShips, bool capital,
            List<ForwardSpawnAnchor> anchors,
            out Vector3 awayFrom)
        {
            anchors.Clear();
            awayFrom = default;
            return false;
        }

        public bool CollectPlannedWave(Vector3 task, IReadOnlyList<Vector3> landedShips,
            List<ForwardSpawnAnchor> anchors, out Vector3 awayFrom) =>
            Collect(task, landedShips, false, anchors, out awayFrom);

        /// <summary>No anchor anywhere: every task is far.</summary>
        public bool IsFarTask(Vector3 task) => true;
    }
}
