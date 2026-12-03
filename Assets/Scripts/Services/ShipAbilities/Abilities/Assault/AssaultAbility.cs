using System;
using EmpireAtWar.Components.Combat;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.Entities.BaseEntity.EntityFacades;
using UnityEngine;

namespace EmpireAtWar.Services.ShipAbilities.Abilities
{
    public sealed class AssaultAbility : IStoppableShipAbility
    {
        private readonly AssaultSettings _settings;
        private CombatModifiers _modifiers;
        private CombatModifierHandle _applied;

        public AssaultAbility(AssaultSettings settings) { _settings = settings; }

        public void Start(IAbilityCasterFacade caster, ShipAbilityDefinition definition, IEntity target)
        {
            if (!caster.Entity.TryGetFacade(out IAttackFacade attack))
                throw new InvalidOperationException($"{nameof(AssaultAbility)} requires an {nameof(IAttackFacade)} on the caster.");

            _modifiers = caster.Modifiers;
            _applied = _modifiers.Add(_settings.StatModifier);
            if (caster.Entity.GetFacade<IUnitOrderObserverFacade>().AttackTarget != target)
                attack.Attack(target, Vector3.zero);
        }

        public void Stop() => _modifiers.Remove(_applied);
    }
}
