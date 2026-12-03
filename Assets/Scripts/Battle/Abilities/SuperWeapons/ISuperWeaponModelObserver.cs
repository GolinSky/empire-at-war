using System;
using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.Abilities
{
    public interface ISuperWeaponModelObserver : IModelObserver
    {
        event Action<SuperWeaponType, SuperWeaponState> OnStateChanged;

        SuperWeaponState GetState(SuperWeaponType type);

        bool CanPurchase(SuperWeaponType type);
    }
}
