using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Abilities
{
    /// <summary>Evaluates <see cref="IShipAbilityAutoUseRule"/> settings, so callers need no concrete ability types.</summary>
    public sealed class ShipAbilityAutoUse
    {
        private readonly ShipAbilityDependencies _dependencies;

        public ShipAbilityAutoUse(ShipAbilityDependencies dependencies)
        {
            _dependencies = dependencies;
        }

        public bool ShouldActivate(IAbilityCasterFacade caster, ShipAbilityDefinition definition) =>
            definition.Settings is IShipAbilityAutoUseRule rule && rule.ShouldAutoActivate(_dependencies, caster);

        public bool ShouldStop(IAbilityCasterFacade caster, ShipAbilityDefinition definition) =>
            definition.Settings is IShipAbilityAutoStopRule rule && rule.ShouldAutoStop(_dependencies, caster);

        /// <summary>An auto-power role may pick this slot: no condition, or its condition holds now.</summary>
        public bool AllowsAutoPower(IAbilityCasterFacade caster, ShipAbilityDefinition definition) =>
            !(definition.Settings is IShipAbilityAutoPowerCondition condition) ||
            condition.AllowsAutoPower(_dependencies, caster, definition);
    }
}
