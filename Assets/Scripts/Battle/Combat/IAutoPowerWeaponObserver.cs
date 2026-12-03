using UnityEngine;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Combat
{
    public interface IAutoPowerWeaponObserver
    {
        bool CanEngageMainWeapon(ShipClass targetClass, Vector3 position);
    }
}
