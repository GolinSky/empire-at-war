using UnityEngine;
using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Battle.Entities
{
    public sealed class EntityTransformFacade : IEntityTransformFacade
    {
        public Transform Transform { get; }

        public EntityTransformFacade(Transform transform)
        {
            Transform = transform;
        }
    }
}
