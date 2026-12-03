using UnityEngine;

namespace EmpireAtWar.Battle.Entities
{
    public interface IEntityTransformFacade : IEntityFacade
    {
        Transform Transform { get; }
    }
}
