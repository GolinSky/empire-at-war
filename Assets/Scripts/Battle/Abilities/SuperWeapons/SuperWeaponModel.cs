using System;
using System.Collections.Generic;
using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.Abilities
{
    /// <summary>
    /// Superweapon charges of one faction. One purchase is one shot: a weapon charges, becomes ready,
    /// fires once and must be bought again. After firing, that weapon type cannot fire again for
    /// <see cref="COOLDOWN_DURATION"/> seconds, but a new charge can be built meanwhile.
    /// Other weapon types can fire independently.
    /// </summary>
    public sealed class SuperWeaponModel : Model, ISuperWeaponModelObserver
    {
        public const float COOLDOWN_DURATION = 120f;

        private readonly Dictionary<SuperWeaponType, SuperWeaponState> _states = new();
        private readonly Dictionary<SuperWeaponType, float> _cooldownLeft = new();
        private readonly List<SuperWeaponType> _cooling = new();

        public event Action<SuperWeaponType, SuperWeaponState> OnStateChanged;
        public bool IsRestoring { get; private set; }

        /// <summary>Cheat: firing starts no cooldown, so a weapon can fire again as soon as it is ready.</summary>
        public bool IsCooldownDisabled { get; private set; }

        public SuperWeaponState GetState(SuperWeaponType type)
        {
            return _states.TryGetValue(type, out SuperWeaponState state) ? state : SuperWeaponState.Unavailable;
        }

        public float GetCooldownRemaining(SuperWeaponType type)
        {
            return _cooldownLeft.TryGetValue(type, out float timeLeft) ? timeLeft : 0f;
        }

        public bool CanPurchase(SuperWeaponType type) => GetState(type) == SuperWeaponState.Unavailable;

        public bool CanFire(SuperWeaponType type) =>
            GetState(type) == SuperWeaponState.Ready && !_cooldownLeft.ContainsKey(type);

        public void StartCharging(SuperWeaponType type) =>
            Transition(type, SuperWeaponState.Unavailable, SuperWeaponState.Charging);

        public void CancelCharging(SuperWeaponType type) =>
            Transition(type, SuperWeaponState.Charging, SuperWeaponState.Unavailable);

        public void CompleteCharging(SuperWeaponType type) =>
            Transition(type, SuperWeaponState.Charging, SuperWeaponState.Ready);

        public void Consume(SuperWeaponType type)
        {
            if (_cooldownLeft.ContainsKey(type))
            {
                throw new InvalidOperationException($"{SuperWeaponKeys.Get(type)} is still cooling down.");
            }

            Transition(type, SuperWeaponState.Ready, SuperWeaponState.Unavailable);
            if (!IsCooldownDisabled) _cooldownLeft[type] = COOLDOWN_DURATION;
        }

        /// <summary>Turning the cooldown off also ends every cooldown in progress.</summary>
        public void SetCooldownDisabled(bool isDisabled)
        {
            IsCooldownDisabled = isDisabled;
            if (isDisabled) Tick(float.PositiveInfinity);
        }

        /// <summary>Loads a saved state and remaining cooldown for one weapon.</summary>
        public void Restore(SuperWeaponType type, SuperWeaponState state, float cooldownLeft)
        {
            _states[type] = state;
            if (cooldownLeft > 0f) _cooldownLeft[type] = cooldownLeft;
            else _cooldownLeft.Remove(type);
            IsRestoring = true;
            try
            {
                OnStateChanged?.Invoke(type, state);
            }
            finally
            {
                IsRestoring = false;
            }
        }

        public void Tick(float deltaTime)
        {
            _cooling.Clear();
            _cooling.AddRange(_cooldownLeft.Keys);
            foreach (SuperWeaponType type in _cooling)
            {
                float timeLeft = _cooldownLeft[type] - deltaTime;
                if (timeLeft > 0f)
                {
                    _cooldownLeft[type] = timeLeft;
                    continue;
                }

                _cooldownLeft.Remove(type);
                // Re-announce the unchanged state so a charge that waited out the cooldown becomes fireable.
                OnStateChanged?.Invoke(type, GetState(type));
            }
        }

        private void Transition(SuperWeaponType type, SuperWeaponState from, SuperWeaponState to)
        {
            SuperWeaponState current = GetState(type);
            if (current != from)
            {
                throw new InvalidOperationException($"{SuperWeaponKeys.Get(type)} cannot move from {current} to {to}.");
            }

            _states[type] = to;
            OnStateChanged?.Invoke(type, to);
        }
    }
}
