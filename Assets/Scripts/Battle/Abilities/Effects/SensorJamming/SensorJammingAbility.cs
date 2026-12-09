using EmpireAtWar.Battle.Combat;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.Abilities
{
    public sealed class SensorJammingAbility : IAdvancingShipAbility, IReplicaPersistentShipAbility
    {
        private readonly IEntityLocator _entities;
        private readonly IPlayerRelations _relations;
        private readonly GravityWellEffects _rings;
        private readonly SensorJammingSettings _settings;
        private readonly HashSet<CombatModifiers> _affected = new HashSet<CombatModifiers>();
        private readonly HashSet<CombatModifiers> _nearby = new HashSet<CombatModifiers>();
        private IAbilityCasterFacade _caster;
        private float _range;
        private GravityWellRingVfx _view;

        public SensorJammingAbility(IEntityLocator entities, IPlayerRelations relations, GravityWellEffects rings,
            SensorJammingSettings settings)
        {
            _entities = entities;
            _relations = relations;
            _rings = rings;
            _settings = settings;
        }

        public bool IsComplete => !_settings.HasRequiredSubsystem(_caster.Health) || _caster.Modifiers.AbilitiesSuppressed;

        public void Start(IAbilityCasterFacade caster, ShipAbilityDefinition definition, IEntity target)
        {
            _caster = caster;
            _range = definition.Range;
            _view = _rings.Show(_settings.ViewPrefab, caster.Entity.Owner,
                caster.Entity.GetFacade<IEntityTransformFacade>().Transform, _range,
                caster.Entity.GetFacade<ISelectionObserverFacade>().Selection);
            Advance(0);
        }

        public void Advance(float deltaTime)
        {
            _nearby.Clear();
            foreach (IEntity entity in _entities.Entities)
            {
                if (entity.Status.IsDestroyed || !_relations.IsHostile(_caster.Entity.Owner, entity.Owner) ||
                    !entity.TryGetFacade(out ICombatModifiersFacade enemy) ||
                    !entity.TryGetFacade(out IEntityTransformFacade transform) ||
                    PlanarGeometry.Distance(_caster.WorldPosition, transform.Transform.position) > _range)
                    continue;
                _nearby.Add(enemy.Modifiers);
                if (_affected.Add(enemy.Modifiers)) enemy.Modifiers.AddSensorJamming(_settings.AccuracyMultiplier);
            }
            _affected.RemoveWhere(RemoveDistant);
        }

        public void Stop()
        {
            foreach (CombatModifiers modifiers in _affected) modifiers.RemoveSensorJamming();
            _affected.Clear();
            _nearby.Clear();
            if (_view != null)
            {
                _rings.Hide(_view);
                _view = null;
            }
        }

        private bool RemoveDistant(CombatModifiers modifiers)
        {
            if (_nearby.Contains(modifiers)) return false;
            modifiers.RemoveSensorJamming();
            return true;
        }
    }
}
