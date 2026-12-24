using System;
using UnityEngine;
using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.Economy
{
    public sealed class StructureSpawnClearance : IStructureSpawnClearance
    {
        private readonly int _obstacleMask;
        private Collider[] _obstacles = new Collider[32];

        public float Radius { get; }

        /// <param name="minRadius">Kept when the battle has no or only smaller structure prefabs.</param>
        public StructureSpawnClearance(ILayerService layerService, BoxCollider[] structurePrefabs, float minRadius)
        {
            _obstacleMask = layerService.GetMask(LayerKey.Unit, LayerKey.Obstacle);
            Radius = minRadius;
            foreach (BoxCollider prefab in structurePrefabs)
            {
                Bounds bounds = PrefabSpawnBounds.GetSpawnBounds(prefab);
                Vector3 reach = bounds.extents + new Vector3(
                    Mathf.Abs(bounds.center.x), Mathf.Abs(bounds.center.y), Mathf.Abs(bounds.center.z));
                // Enclose the entire scaled collider, including its offset from the spawn pivot.
                Radius = Mathf.Max(Radius, reach.magnitude);
            }
        }

        public bool IsClear(Vector3 position) =>
            !Physics.CheckSphere(position, Radius, _obstacleMask, QueryTriggerInteraction.Ignore);

        // Limit overlay sphere checks to cells near actual colliders, including colliders just outside the map.
        public ReadOnlySpan<Collider> GetObstacles(Bounds map)
        {
            map.Expand(Radius * 2f);
            int count;
            while ((count = Physics.OverlapBoxNonAlloc(map.center, map.extents, _obstacles,
                       Quaternion.identity, _obstacleMask, QueryTriggerInteraction.Ignore)) == _obstacles.Length)
                Array.Resize(ref _obstacles, _obstacles.Length * 2);
            return new ReadOnlySpan<Collider>(_obstacles, 0, count);
        }
    }
}
