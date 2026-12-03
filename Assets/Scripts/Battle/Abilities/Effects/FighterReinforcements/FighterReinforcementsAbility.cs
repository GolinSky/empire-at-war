using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;

namespace EmpireAtWar.Battle.Abilities
{
    public sealed class FighterReinforcementsAbility : IShipAbility
    {
        public void Start(IAbilityCasterFacade caster, ShipAbilityDefinition definition, IEntity target) =>
            caster.Entity.GetFacade<IHangarFacade>().TryLaunchReplacement();
    }
}
