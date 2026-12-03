using System;
using System.Collections.Generic;

namespace EmpireAtWar.Battle.Entities
{
    public sealed class CombatModifiers
    {
        private const float UNMODIFIED_MULTIPLIER = 1f;
        private const float FLEET_COMMAND_DAMAGE_MULTIPLIER = 1.1f;
        private const float FLEET_COMMAND_SPEED_MULTIPLIER = 1.1f;
        private const float FLEET_COMMAND_DAMAGE_TAKEN_MULTIPLIER = 0.65f;
        private const float FLEET_COMMAND_HULL_MULTIPLIER = 1.2f;
        private const float FLEET_COMMAND_SHIELDS_MULTIPLIER = 1.1f;
        private const float FLEET_COMMAND_VISION_MULTIPLIER = 1.5f;

        private readonly List<CombatModifierHandle> _active = new List<CombatModifierHandle>();
        private bool _fleetCommandActive;
        private IEntity _focusTarget;
        private float _focusDamageMultiplier = 1f;
        private float _projectileFireDelayMultiplier = 1f;
        private float _otherFireDelayMultiplier = 1f;
        private float _fireDelayMultiplier = 1f;
        private float _weaponPowerReloadMultiplier = 1f;
        private bool _mainBatteriesActive;
        private float _mainBatteryFireDelayMultiplier = 1f;

        public event Action Changed;
        public event Action CloakChanged;

        private bool _superWeaponDisabled;
        private bool _isConstructing;
        private int _ionPulseDisables;
        private int _movementAnchors;
        private int _sensorJammers;
        private int _fighterCoordinations;
        // Set by the ability settings on each Add; every source of one ability carries the same values.
        private float _sensorJammingAccuracyMultiplier = UNMODIFIED_MULTIPLIER;
        private float _fighterCoordinationSpeedMultiplier = UNMODIFIED_MULTIPLIER;
        private float _fighterCoordinationAccuracyMultiplier = UNMODIFIED_MULTIPLIER;
        private int _abilitySuppressions;
        private int _shieldSuppressions;
        public bool IsAbilitySuppressed => _abilitySuppressions > 0;
        public bool AbilitiesSuppressed => IsIonDisabled || IsAbilitySuppressed;
        public bool IsShieldSuppressed => _shieldSuppressions > 0;
        public float ShieldRecoveryDelay { get; private set; }
        public float AccuracyMultiplier =>
            (_sensorJammers > 0 ? _sensorJammingAccuracyMultiplier : UNMODIFIED_MULTIPLIER) *
            (_fighterCoordinations > 0 ? _fighterCoordinationAccuracyMultiplier : UNMODIFIED_MULTIPLIER);
        /// <summary>Translation is blocked; turning and firing stay available.</summary>
        public bool IsAnchored => _movementAnchors > 0;
        public bool IsIonDisabled => _superWeaponDisabled || _ionPulseDisables > 0;
        /// <summary>Effects that abilities or attackers remove later; fleet command is re-evaluated by position instead.</summary>
        public bool HasTemporaryEffects => _active.Count > 0 || _sensorJammers > 0 || _fighterCoordinations > 0 || IsAnchored || IsIonDisabled || IsCloaked || _mainBatteriesActive ||
                                           _focusTarget != null || _projectileFireDelayMultiplier != 1f ||
                                           _otherFireDelayMultiplier != 1f || _weaponPowerReloadMultiplier != 1f ||
                                           WeaponPowerShotIntervalMultiplier != 1f;
        public bool IsCloaked { get; private set; }

        public void AddSensorJamming(float accuracyMultiplier)
        {
            _sensorJammingAccuracyMultiplier = accuracyMultiplier;
            _sensorJammers++;
            Changed?.Invoke();
        }

        public void AddAbilitySuppression()
        {
            _abilitySuppressions++;
            Changed?.Invoke();
        }

        public void RemoveAbilitySuppression()
        {
            if (_abilitySuppressions == 0) throw new InvalidOperationException("No ability suppression is active.");
            _abilitySuppressions--;
            Changed?.Invoke();
        }

        public void AddShieldSuppression(float recoveryDelay = 2f)
        {
            ShieldRecoveryDelay = _shieldSuppressions == 0 ? recoveryDelay : Math.Max(ShieldRecoveryDelay, recoveryDelay);
            _shieldSuppressions++;
            Changed?.Invoke();
        }

        public void RemoveShieldSuppression()
        {
            if (_shieldSuppressions == 0) throw new InvalidOperationException("No shield suppression is active.");
            _shieldSuppressions--;
            Changed?.Invoke();
        }

        public void AddFighterCoordination(float speedMultiplier, float accuracyMultiplier)
        {
            _fighterCoordinationSpeedMultiplier = speedMultiplier;
            _fighterCoordinationAccuracyMultiplier = accuracyMultiplier;
            _fighterCoordinations++;
            Recalculate();
        }

        public void RemoveFighterCoordination()
        {
            if (_fighterCoordinations == 0) throw new InvalidOperationException("No fighter coordination is active.");
            _fighterCoordinations--;
            Recalculate();
        }

        public void RemoveSensorJamming()
        {
            if (_sensorJammers == 0) throw new InvalidOperationException("No sensor jamming is active.");
            _sensorJammers--;
            Changed?.Invoke();
        }

        public void SetCloaked(bool cloaked)
        {
            bool hasChanged = IsCloaked != cloaked;
            IsCloaked = cloaked;
            if (hasChanged) CloakChanged?.Invoke();
            if (Changed != null) Changed.Invoke();
        }

        public float DamageMultiplier { get; private set; } = 1f;
        public float FireDelayMultiplier => _fireDelayMultiplier * _weaponPowerReloadMultiplier;
        public float ShotIntervalMultiplier { get; private set; } = 1f;
        public float WeaponPowerShotIntervalMultiplier { get; private set; } = 1f;
        public float SpeedMultiplier { get; private set; } = 1f;
        public float ShieldRegenMultiplier { get; private set; } = 1f;
        public float DamageTakenMultiplier { get; private set; } = 1f;
        public float HullMultiplier => _fleetCommandActive ? FLEET_COMMAND_HULL_MULTIPLIER : UNMODIFIED_MULTIPLIER;
        public float ShieldsMultiplier => _fleetCommandActive ? FLEET_COMMAND_SHIELDS_MULTIPLIER : UNMODIFIED_MULTIPLIER;
        public float VisionMultiplier => _fleetCommandActive ? FLEET_COMMAND_VISION_MULTIPLIER : UNMODIFIED_MULTIPLIER;

        public float GetFullSalvoFireDelayMultiplier(bool interceptable) =>
            interceptable ? _projectileFireDelayMultiplier : _otherFireDelayMultiplier;

        public float GetWeaponFireDelayMultiplier(bool launcher) =>
            launcher ? _fireDelayMultiplier : FireDelayMultiplier;

        public void SetWeaponPowerTiming(float reloadMultiplier, float shotIntervalMultiplier)
        {
            _weaponPowerReloadMultiplier = reloadMultiplier;
            WeaponPowerShotIntervalMultiplier = shotIntervalMultiplier;
            if (Changed != null) Changed.Invoke();
        }

        /// <summary>Power to Main Batteries or Boost Weapon Power is running.</summary>
        public bool IsWeaponPowerBoosted =>
            _mainBatteriesActive || WeaponPowerShotIntervalMultiplier != UNMODIFIED_MULTIPLIER;

        public bool CanFireWeapon(bool mainBattery) => !_isConstructing && (!_mainBatteriesActive || mainBattery);

        public bool IsConstructing => _isConstructing;

        public void SetConstructionActive(bool constructing) => _isConstructing = constructing;

        public float GetMainBatteryFireDelayMultiplier(bool mainBattery) =>
            mainBattery ? _mainBatteryFireDelayMultiplier : 1f;

        public void SetMainBatteries(bool active, float fireDelayMultiplier)
        {
            _mainBatteriesActive = active;
            _mainBatteryFireDelayMultiplier = fireDelayMultiplier;
            if (Changed != null) Changed.Invoke();
        }

        public void SetFullSalvo(float projectileFireDelayMultiplier, float otherFireDelayMultiplier)
        {
            _projectileFireDelayMultiplier = projectileFireDelayMultiplier;
            _otherFireDelayMultiplier = otherFireDelayMultiplier;
            Changed?.Invoke();
        }

        public void SetFleetCommand(bool active)
        {
            if (_fleetCommandActive == active) return;
            _fleetCommandActive = active;
            Recalculate();
        }

        public void SetIonDisabled(bool disabled)
        {
            _superWeaponDisabled = disabled;
            Changed?.Invoke();
        }

        public void AddIonPulseDisable()
        {
            _ionPulseDisables++;
            Changed?.Invoke();
        }

        public void RemoveIonPulseDisable()
        {
            if (_ionPulseDisables == 0) throw new InvalidOperationException("No ion pulse disable is active.");
            _ionPulseDisables--;
            Changed?.Invoke();
        }

        public void AddMovementAnchor()
        {
            _movementAnchors++;
            Changed?.Invoke();
        }

        public void RemoveMovementAnchor()
        {
            if (_movementAnchors == 0) throw new InvalidOperationException("No movement anchor is active.");
            _movementAnchors--;
            Changed?.Invoke();
        }

        public bool IsDamageDealtModified() => DamageMultiplier != UNMODIFIED_MULTIPLIER;

        public float GetDamageMultiplier(IEntity target) =>
            DamageMultiplier * (ReferenceEquals(target, _focusTarget) ? _focusDamageMultiplier : 1f);

        public void SetFocusFire(IEntity target, float damageMultiplier)
        {
            _focusTarget = target;
            _focusDamageMultiplier = damageMultiplier;
            Changed?.Invoke();
        }

        public void ClearFocusFire()
        {
            _focusTarget = null;
            _focusDamageMultiplier = 1f;
            Changed?.Invoke();
        }

        public bool IsFireDelayModified() => FireDelayMultiplier != UNMODIFIED_MULTIPLIER;

        public bool IsSpeedModified() => SpeedMultiplier != UNMODIFIED_MULTIPLIER;

        public bool IsDamageTakenModified() => DamageTakenMultiplier != UNMODIFIED_MULTIPLIER;

        /// <summary>Applies the modifier; pass the returned handle to <see cref="Remove"/> to end this application.</summary>
        public CombatModifierHandle Add(CombatStatModifier modifier) => Add(modifier, null);

        /// <summary>
        /// Applies the modifier under a stack key: while another application with the same key is active,
        /// this one counts only after that one is removed.
        /// </summary>
        public CombatModifierHandle Add(CombatStatModifier modifier, object stackKey)
        {
            var handle = new CombatModifierHandle(modifier, stackKey);
            _active.Add(handle);
            Recalculate();
            return handle;
        }

        public void Remove(CombatModifierHandle handle)
        {
            if (!_active.Remove(handle))
                throw new InvalidOperationException("Combat modifier was not active.");
            Recalculate();
        }

        private void Recalculate()
        {
            float damage = _fleetCommandActive ? FLEET_COMMAND_DAMAGE_MULTIPLIER : UNMODIFIED_MULTIPLIER;
            float fireDelay = UNMODIFIED_MULTIPLIER;
            float shotInterval = UNMODIFIED_MULTIPLIER;
            float speed = (_fleetCommandActive ? FLEET_COMMAND_SPEED_MULTIPLIER : UNMODIFIED_MULTIPLIER) *
                          (_fighterCoordinations > 0 ? _fighterCoordinationSpeedMultiplier : UNMODIFIED_MULTIPLIER);
            float shieldRegen = UNMODIFIED_MULTIPLIER;
            // Defense is represented by incoming damage reduction in this combat system.
            float damageTaken = _fleetCommandActive ? FLEET_COMMAND_DAMAGE_TAKEN_MULTIPLIER : UNMODIFIED_MULTIPLIER;
            for (int i = 0; i < _active.Count; i++)
            {
                if (IsStackedDuplicate(i)) continue;
                CombatStatModifier modifier = _active[i].Modifier;
                damage *= modifier.DamageMultiplier;
                fireDelay *= modifier.FireDelayMultiplier;
                shotInterval *= modifier.ShotIntervalMultiplier;
                speed *= modifier.SpeedMultiplier;
                shieldRegen *= modifier.ShieldRegenMultiplier;
                damageTaken *= modifier.DamageTakenMultiplier;
            }

            DamageMultiplier = damage;
            _fireDelayMultiplier = fireDelay;
            ShotIntervalMultiplier = shotInterval;
            SpeedMultiplier = speed;
            ShieldRegenMultiplier = shieldRegen;
            DamageTakenMultiplier = damageTaken;
            Changed?.Invoke();
        }

        private bool IsStackedDuplicate(int index)
        {
            object key = _active[index].StackKey;
            if (key == null) return false;
            for (int i = 0; i < index; i++)
                if (ReferenceEquals(_active[i].StackKey, key)) return true;
            return false;
        }
    }
}
