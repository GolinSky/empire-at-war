using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Abilities
{
    public interface IShipAbility
    {
        void Start(IAbilityCasterFacade caster, ShipAbilityDefinition definition, IEntity target);
    }
}
