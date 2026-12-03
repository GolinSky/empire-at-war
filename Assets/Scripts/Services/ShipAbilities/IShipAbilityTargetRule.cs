using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Services.ShipAbilities
{
    public interface IShipAbilityTargetRule
    {
        bool CanTarget(IAbilityCasterFacade caster, IEntity target);
    }
}
