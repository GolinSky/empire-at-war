using System.Collections.Generic;
using EmpireAtWar.Components.Combat;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.Entities.BaseEntity.EntityFacades;
using EmpireAtWar.Models.Players;
using EmpireAtWar.Utils;

namespace EmpireAtWar.Services.ShipAbilities.Abilities
{
    public sealed class SensorJammingAbility : IAdvancingShipAbility, IReplicaPersistentShipAbility
    {
        private readonly IEntityLocator _entities;
        private readonly IPlayerRelations _relations;
        private readonly SensorJammingSettings _settings;
        private readonly HashSet<CombatModifiers> _affected = new HashSet<CombatModifiers>();
        private readonly HashSet<CombatModifiers> _nearby = new HashSet<CombatModifiers>();
        private IAbilityCasterFacade _caster;
        private float _range;

        public SensorJammingAbility(IEntityLocator entities, IPlayerRelations relations, SensorJammingSettings settings)
        {
            _entities = entities;
            _relations = relations;
            _settings = settings;
        }

        public bool IsComplete => !_settings.HasRequiredSubsystem(_caster.Health) || _caster.Modifiers.AbilitiesSuppressed;

        public void Start(IAbilityCasterFacade caster, ShipAbilityDefinition definition, IEntity target)
        {
            _caster = caster;
            _range = definition.Range;
            Advance(0);
        }

        public void Advance(float deltaTime)
        {
            _nearby.Clear();
            foreach (IEntity entity in _entities.Entities)
            {
                if (entity.HealthModel.IsDestroyed || !_relations.IsHostile(_caster.Entity.Owner, entity.Owner) ||
                    !entity.TryGetFacade(out ICombatModifiersFacade enemy) ||
                    !entity.TryGetFacade(out IEntityTransformFacade transform) ||
                    PlanarGeometry.Distance(_caster.WorldPosition, transform.Transform.position) > _range)
                    continue;
                _nearby.Add(enemy.Modifiers);
                if (_affected.Add(enemy.Modifiers)) enemy.Modifiers.AddSensorJamming();
            }
            _affected.RemoveWhere(RemoveDistant);
        }

        public void Stop()
        {
            foreach (CombatModifiers modifiers in _affected) modifiers.RemoveSensorJamming();
            _affected.Clear();
            _nearby.Clear();
        }

        private bool RemoveDistant(CombatModifiers modifiers)
        {
            if (_nearby.Contains(modifiers)) return false;
            modifiers.RemoveSensorJamming();
            return true;
        }
    }
}
