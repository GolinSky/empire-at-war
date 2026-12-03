using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Services.ShipAbilities
{
    public interface IShipAbilityReadiness
    {
        bool IsReady(IAbilityCasterFacade caster);
    }
}
