using UnityEngine;
using EmpireAtWar.Battle.Navigation;

namespace EmpireAtWar.Battle.Map
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Collider))]
    public sealed class MapObstacle : MonoBehaviour
    {
        [SerializeField] private Collider obstacleCollider;

        public Bounds WorldBounds => obstacleCollider.bounds;

        public ObstacleContact Contact => ObstacleContact.FromBounds(obstacleCollider.bounds, false);

    }
}
