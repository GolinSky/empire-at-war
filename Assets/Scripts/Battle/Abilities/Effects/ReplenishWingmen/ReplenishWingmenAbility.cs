using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;

namespace EmpireAtWar.Battle.Abilities
{
    public sealed class ReplenishWingmenAbility : IShipAbility
    {
        public void Start(IAbilityCasterFacade caster, ShipAbilityDefinition definition, IEntity target) =>
            caster.Entity.GetFacade<IReplenishWingmenFacade>().ReplenishWingmen();
    }
}
