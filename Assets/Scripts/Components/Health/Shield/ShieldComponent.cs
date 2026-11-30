using System;
using EmpireAtWar.Components.Combat;
using EmpireAtWar.Models.Health;
using UnityEngine;

namespace EmpireAtWar.Components.Ship.Health
{
    /// <summary>Optional health subsystem coordinating the shield surface and its presentation.</summary>
    public sealed class ShieldComponent : IDisposable
    {
        // Abilities that raise shield regeneration (Boost Shield Power, Lock S-Foils) power up the shell.
        private const float BOOSTED_REGEN_MULTIPLIER = 1f;

        private readonly IHealthModelObserver _health;
        private readonly CombatModifiers _modifiers;
        private readonly IShieldView _view;

        private bool _active;

        public ShieldComponent(IHealthModelObserver health, CombatModifiers modifiers, IShieldView view)
        {
            _health = health;
            _modifiers = modifiers;
            _view = view;
        }

        public void Initialize()
        {
            _health.OnValueChanged += UpdateState;
            _modifiers.Changed += UpdateBoost;
            UpdateState();
            UpdateBoost();
        }

        public void Dispose()
        {
            _health.OnValueChanged -= UpdateState;
            _modifiers.Changed -= UpdateBoost;
            _view.SetBoosted(false);
            _active = false;
            _view.SetActive(false);
        }

        public Vector3 GetImpactPosition(Vector3 origin, Vector3 target)
        {
            return _active ? _view.GetSurfacePosition(origin, target) : target;
        }

        public void ShowImpact(Vector3 position, float damage)
        {
            if (_active) _view.ShowImpact(position, damage);
        }

        private void UpdateBoost() => _view.SetBoosted(_modifiers.ShieldRegenMultiplier > BOOSTED_REGEN_MULTIPLIER);

        private void UpdateState()
        {
            _active = _health.HasShields && !_health.IsLostShieldGenerator && !_health.IsDestroyed;
            _view.SetActive(_active);
        }
    }
}
