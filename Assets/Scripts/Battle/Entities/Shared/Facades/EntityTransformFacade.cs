using UnityEngine;
using VContainer;
using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Battle.Entities
{
    public sealed class EntityTransformFacade : IEntityTransformFacade
    {
        public Transform Transform { get; }

        public EntityTransformFacade([Key(EntityBindType.ViewTransform)] Transform transform)
        {
            Transform = transform;
        }
    }
}
