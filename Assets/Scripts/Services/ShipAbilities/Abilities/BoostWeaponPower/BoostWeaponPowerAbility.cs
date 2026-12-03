using EmpireAtWar.Components.Combat;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.Entities.BaseEntity.EntityFacades;

namespace EmpireAtWar.Services.ShipAbilities.Abilities
{
    public sealed class BoostWeaponPowerAbility : IStoppableShipAbility, IReplicaPersistentShipAbility
    {
        private readonly BoostWeaponPowerSettings _settings;
        private CombatModifiers _modifiers;
        private CombatModifierHandle _applied;

        public BoostWeaponPowerAbility(BoostWeaponPowerSettings settings) { _settings = settings; }

        public void Start(IAbilityCasterFacade caster, ShipAbilityDefinition definition, IEntity target)
        {
            _modifiers = caster.Modifiers;
            CombatStatModifier stats = _settings.StatModifier;
            _applied = _modifiers.Add(new CombatStatModifier(stats.DamageMultiplier, 1f,
                stats.SpeedMultiplier, stats.ShieldRegenMultiplier, stats.DamageTakenMultiplier));
            _modifiers.SetWeaponPowerTiming(stats.FireDelayMultiplier,
                stats.ShotIntervalMultiplier * _settings.ShotIntervalMultiplier);
        }

        public void Stop()
        {
            _modifiers.Remove(_applied);
            _modifiers.SetWeaponPowerTiming(1f, 1f);
        }
    }
}
