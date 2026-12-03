using UnityEngine;
using EmpireAtWar.Entities.Units;

namespace EmpireAtWar.Battle.Combat
{
    public interface IAutoPowerWeaponObserver
    {
        bool CanEngageMainWeapon(ShipClass targetClass, Vector3 position);
    }
}
