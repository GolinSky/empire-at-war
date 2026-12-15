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

        /// <summary>Dev toggle: ship avoidance while moving on or off (avoidance A/B battles).</summary>
        void SetShipAvoidance(bool isEnabled);
        /// <summary>Dev toggle: ships pass over or under each other (height separation trial; off by default).</summary>
        void SetShipHeightSeparation(bool isEnabled);
        void SetAvoidanceDebug(bool isEnabled);

        int DestroyOwnShips();

        int DestroyOwnSquadrons();

        /// <summary>Takes <paramref name="hullFraction"/> of max hull from each selected unit. Returns how many were hit.</summary>
        int DamageSelectedUnits(float hullFraction);
    }
}
