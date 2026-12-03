using UnityEngine;

namespace EmpireAtWar.Battle.Entities
{
    public interface IAbilityFacingFacade : IEntityFacade
    {
        bool IsAbilityFacing { get; }
        void BeginAbilityFacing();
        void FaceAbility(Vector3 direction);
        void EndAbilityFacing();
    }
}
