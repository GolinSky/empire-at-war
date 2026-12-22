using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using UnityEngine;

namespace EmpireAtWar.Battle.Abilities
{
    public sealed class IonShotAbility : IAdvancingShipAbility, ITargetedShipAbility, IShipAbilityInterruptionPolicy
    {
        private readonly IonShotSettings _settings;
        private readonly IVisionService _vision;
        private readonly IMatchSession _session;
        private readonly AbilityEffectPool _effects;
        private readonly CombatStatModifier _disable = new CombatStatModifier(1f, 1f, 0f, 1f, 1f);
        private IEntity _target;
        public IEntity Target => _target;
        private CombatModifiers _targetModifiers;
        private CombatModifierHandle _applied;
        private float _remaining;
        private bool _hasHit;
        private bool _disabled;
        private bool _complete;

        public bool IsComplete => _complete;
        public bool SurvivesCasterDeath => true;
        public bool SurvivesHazardSuppression => true;

        public IonShotAbility(IonShotSettings settings, IVisionService vision, IMatchSession session,
            AbilityEffectPool effects)
        {
            _settings = settings;
            _effects = effects;
            _vision = vision;
            _session = session;
        }

        public void Start(IAbilityCasterFacade caster, ShipAbilityDefinition definition, IEntity target)
        {
            _target = target;
            _targetModifiers = target.GetFacade<ICombatModifiersFacade>().Modifiers;
            IHardPointTarget targetUnit = target.Health().GetShipUnits(HardPointType.Any)[0];
            bool fired = false;
            foreach (IHardPointTarget member in caster.Health.GetShipUnits(HardPointType.Any))
            {
                if (member.IsDestroyed) continue;
                ShotEffect shot = _effects.Get(_settings.Projectile.ShotPrefab);
                float travelTime = shot.Fire(member.Transform, targetUnit.Transform, targetUnit.Pivot,
                    Vector3.zero, _settings.Projectile);
                fired = true;
                _effects.ReturnOnCompletion(shot);
                _remaining = Mathf.Max(_remaining, travelTime);
            }
            if (fired && _session.IsAuthority)
                _vision.Reveal(target.Owner, caster.Entity.Id, _vision.FiringRevealSeconds);
        }

        public void Advance(float deltaTime)
        {
            if (_complete) return;
            if (_target.Status.IsDestroyed)
            {
                _complete = true;
                return;
            }

            _remaining -= deltaTime;
            if (_remaining > 0f) return;
            if (_hasHit)
            {
                _complete = true;
                return;
            }

            _hasHit = true;
            _applied = _targetModifiers.Add(_disable);
            _targetModifiers.AddIonPulseDisable();
            _disabled = true;
            _remaining += _settings.DisableDuration;
        }

        public void Stop()
        {
            if (!_disabled) return;
            _targetModifiers.Remove(_applied);
            _targetModifiers.RemoveIonPulseDisable();
            _disabled = false;
        }
    }
}
