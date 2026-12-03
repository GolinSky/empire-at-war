using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.Entities.BaseEntity.EntityFacades;

namespace EmpireAtWar.Services.ShipAbilities
{
    public interface IShipAbilityTargetRule
    {
        bool CanTarget(IAbilityCasterFacade caster, IEntity target);
    }
}
