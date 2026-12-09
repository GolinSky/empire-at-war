using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Abilities
{
    /// <summary>
    /// Settings of an auto-power role ability that only helps in some situations: the role's pick skips the slot
    /// while this says no (sensor jamming with no hostile inside its radius).
    /// </summary>
    public interface IShipAbilityAutoPowerCondition
    {
        bool AllowsAutoPower(ShipAbilityDependencies dependencies, IAbilityCasterFacade caster,
            ShipAbilityDefinition definition);
    }
}
