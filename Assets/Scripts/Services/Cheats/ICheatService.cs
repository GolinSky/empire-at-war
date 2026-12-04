using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Economy;

namespace EmpireAtWar.Services.Cheats
{
    public interface ICheatService
    {
        void AddMoney(float amount);

        void AddShipReinforcement(ShipUnitRequest request);

        bool ForceSpawnShipAtDefaultZone(ShipUnitRequest request);

        bool GrantSuperWeapon(SuperWeaponType type);

        void SetSuperWeaponCooldownDisabled(bool isDisabled);

        void SetRangeDebug(bool isEnabled);

        int DestroyOwnShips();

        int DestroyOwnSquadrons();

        /// <summary>Takes <paramref name="hullFraction"/> of max hull from each selected unit. Returns how many were hit.</summary>
        int DamageSelectedUnits(float hullFraction);
    }
}
