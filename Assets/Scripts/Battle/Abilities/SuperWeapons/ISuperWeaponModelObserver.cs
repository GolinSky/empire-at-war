using System;
using EmpireAtWar.Mvc;

namespace EmpireAtWar.Battle.Abilities
{
    public interface ISuperWeaponModelObserver : IModelObserver
    {
        event Action<SuperWeaponType, SuperWeaponState> OnStateChanged;

        SuperWeaponState GetState(SuperWeaponType type);

        bool CanPurchase(SuperWeaponType type);
    }
}
