using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Abilities
{
    public interface IShipAbilityTargetRule
    {
        bool CanTarget(IAbilityCasterFacade caster, IEntity target);
    }
}
