using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Components.Hangar;

namespace EmpireAtWar.Services.ShipAbilities.Abilities
{
    public sealed class FighterReinforcementsAbility : IShipAbility
    {
        public void Start(IAbilityCasterFacade caster, ShipAbilityDefinition definition, IEntity target) =>
            caster.Entity.GetFacade<IHangarFacade>().TryLaunchReplacement();
    }
}
