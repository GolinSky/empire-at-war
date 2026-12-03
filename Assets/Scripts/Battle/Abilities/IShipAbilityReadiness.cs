using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Abilities
{
    public interface IShipAbilityReadiness
    {
        bool IsReady(IAbilityCasterFacade caster);
    }
}
