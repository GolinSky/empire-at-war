using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.Entities.BaseEntity.EntityFacades;

namespace EmpireAtWar.Services.ShipAbilities
{
    public interface IShipAbility
    {
        void Start(IAbilityCasterFacade caster, ShipAbilityDefinition definition, IEntity target);
    }
}
