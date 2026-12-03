using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Services.ShipAbilities
{
    public interface IShipAbility
    {
        void Start(IAbilityCasterFacade caster, ShipAbilityDefinition definition, IEntity target);
    }
}
