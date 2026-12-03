using EmpireAtWar.Battle.Entities;
using UnityEngine;

namespace EmpireAtWar.Battle.Abilities
{
    public interface IAbilityFacingFacade : IEntityFacade
    {
        bool IsAbilityFacing { get; }
        void BeginAbilityFacing();
        void FaceAbility(Vector3 direction);
        void EndAbilityFacing();
    }
}
