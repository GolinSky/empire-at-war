using EmpireAtWar.Battle.Abilities;

namespace EmpireAtWar.Battle.Economy
{
    public class SuperWeaponUnitRequest : UnitRequest<SuperWeaponType>
    {
        public SuperWeaponUnitRequest(FactionData factionData, SuperWeaponType key) : base(factionData, key, SuperWeaponKeys.Get(key))
        {
        }
    }
}
