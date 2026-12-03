using EmpireAtWar.Components.Combat;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.Entities.BaseEntity.EntityFacades;

namespace EmpireAtWar.Services.ShipAbilities.Abilities
{
    public sealed class PowerToMainBatteriesAbility : IStoppableShipAbility, IReplicaPersistentShipAbility
    {
        private readonly PowerToMainBatteriesSettings _settings;
        private CombatModifiers _modifiers;
        private CombatModifierHandle _applied;

        public PowerToMainBatteriesAbility(PowerToMainBatteriesSettings settings) { _settings = settings; }

        public void Start(IAbilityCasterFacade caster, ShipAbilityDefinition definition, IEntity target)
        {
            _modifiers = caster.Modifiers;
            _modifiers.SetMainBatteries(true, _settings.FireDelayMultiplier);
            _applied = _modifiers.Add(_settings.StatModifier);
        }

        public void Stop()
        {
            _modifiers.SetMainBatteries(false, 1f);
            _modifiers.Remove(_applied);
        }
    }
}
