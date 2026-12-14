using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    /// <summary>
    /// Every fighter has its own hull and shields; a hit only damages the fighter it lands on.
    /// The squadron is destroyed when its last fighter dies.
    /// </summary>
    public sealed class SquadronHealthModel : Model
    {
        private readonly ISquadronHealthData _data;

        private readonly DamageMatrixData _damageMatrix;
        private readonly CombatModifiers _modifiers;
        private float _hullMultiplier;
        private float _shieldsMultiplier;
        private float[] _shields = Array.Empty<float>();

        public event Action OnValueChanged;

        public event Action OnDestroy;

        public HardPointModel[] Members { get; private set; } = Array.Empty<HardPointModel>();
        public ShipClass ShipClass => _data.ShipClass;
        public float Hull { get; private set; }
        public float Shields { get; private set; }
        public float HullPercentage => MaxHull <= 0f ? 0f : Hull / MaxHull;
        public float ShieldPercentage => MaxShields <= 0f ? 0f : Shields / MaxShields;
        public float ShieldRegenFractionPerSecond => _data.ShieldRegenFractionPerSecond;
        public float ShieldRegenerateDelay => _data.ShieldRegenerateDelay;
        public bool IsDestroyed { get; private set; }
        public bool IsShieldSuppressed { get; private set; }
        public bool HasShields => Shields > 0f;
        public bool HasUnits => !IsDestroyed && Members.Length > 0;
        public bool HasLiveHardPoints => AliveCount > 0;
        public int AliveCount { get; private set; }
        /// <summary>Max shields of the live fighters (suppression ignored): the base for shield regeneration.</summary>
        public float AliveMaxShields { get; private set; }
        public float MaxHull => Members.Length == 0 ? 0f :
            (GetMemberHull(0) + _data.MemberHull * (Members.Length - 1)) * _hullMultiplier;
        public float MaxShields => Members.Length == 0 ? 0f :
            (GetMemberMaxShields(0) + _data.MemberShields * (Members.Length - 1)) * _shieldsMultiplier;
        public bool CanReplenishWingmen => !IsDestroyed && Members.Length > 1 &&
            !Members[0].IsDestroyed && AliveCount < Members.Length;

        private float GetMemberHull(int index) => index == 0 && _data.LeaderHull > 0f
            ? _data.LeaderHull : _data.MemberHull;
        private float GetMemberMaxShields(int index) => index == 0 && _data.LeaderHull > 0f
            ? _data.LeaderShields : _data.MemberShields;

        public SquadronHealthModel(ISquadronHealthData data, DamageMatrixData damageMatrix,
            CombatModifiers modifiers)
        {
            _data = data;
            _damageMatrix = damageMatrix;
            _modifiers = modifiers;
            _hullMultiplier = modifiers.HullMultiplier;
            _shieldsMultiplier = modifiers.ShieldsMultiplier;
        }

        public void InitializeMembers(IReadOnlyList<HardPointModel> members)
        {
            IsShieldSuppressed = _modifiers.IsShieldSuppressed;
            _hullMultiplier = _modifiers.HullMultiplier;
            _shieldsMultiplier = _modifiers.ShieldsMultiplier;
            Members = new HardPointModel[members.Count];
            _shields = new float[members.Count];
            IsDestroyed = false;
            for (int i = 0; i < members.Count; i++)
            {
                Members[i] = members[i];
                Members[i].SetHealth(GetMemberHull(i) * _hullMultiplier, 1f);
                _shields[i] = IsShieldSuppressed ? 0f : GetMemberMaxShields(i) * _shieldsMultiplier;
            }

            Recalculate();
        }

        public float GetMemberShields(int memberId) => _shields[memberId];

        public float GetMemberShieldPercentage(int memberId)
        {
            float max = GetMemberMaxShields(memberId) * _shieldsMultiplier;
            return max <= 0f ? 0f : _shields[memberId] / max;
        }

        /// <summary>Applies saved fractions of each fighter's hull and shields; a fighter at zero hull stays dead.</summary>
        public void Restore(IReadOnlyList<float> memberHull, IReadOnlyList<float> memberShields) =>
            SetMembers(memberHull, memberShields, isReplica: false);

        /// <summary>Online client: the host's fighter health; a fighter the host lost explodes here too.</summary>
        public void ApplyReplica(IReadOnlyList<float> memberHull, IReadOnlyList<float> memberShields) =>
            SetMembers(memberHull, memberShields, isReplica: true);

        private void SetMembers(IReadOnlyList<float> memberHull, IReadOnlyList<float> memberShields, bool isReplica)
        {
            if (memberHull.Count != Members.Length || memberShields.Count != Members.Length)
                throw new InvalidOperationException(
                    $"Saved {memberHull.Count} fighters; the squadron has {Members.Length}.");
            for (int i = 0; i < Members.Length; i++)
            {
                if (isReplica) Members[i].ApplyReplicaHealth(memberHull[i]);
                else Members[i].Restore(memberHull[i]);
                _shields[i] = Members[i].IsDestroyed || IsShieldSuppressed ? 0f : GetMemberMaxShields(i) * _shieldsMultiplier * memberShields[i];
            }

            Recalculate();
            OnValueChanged?.Invoke();
        }

        public void RefreshStatModifiers()
        {
            if (_hullMultiplier == _modifiers.HullMultiplier &&
                _shieldsMultiplier == _modifiers.ShieldsMultiplier) return;
            float hullRatio = _modifiers.HullMultiplier / _hullMultiplier;
            float shieldRatio = _modifiers.ShieldsMultiplier / _shieldsMultiplier;
            _hullMultiplier = _modifiers.HullMultiplier;
            _shieldsMultiplier = _modifiers.ShieldsMultiplier;
            for (int i = 0; i < Members.Length; i++)
            {
                Members[i].ScaleHealth(hullRatio);
                _shields[i] = IsShieldSuppressed ? 0f : _shields[i] * shieldRatio;
            }
            Recalculate();
            OnValueChanged?.Invoke();
        }

        /// <summary>Destroys every fighter at once (online clients follow the host's death this way).</summary>
        public void Kill()
        {
            if (IsDestroyed) return;
            for (int i = 0; i < Members.Length; i++)
            {
                Members[i].Restore(0f);
                _shields[i] = 0f;
            }

            Recalculate();
            OnValueChanged?.Invoke();
            IsDestroyed = true;
            OnDestroy?.Invoke();
        }

        public void ApplyDamage(float damage, DamageType damageType, int memberId)
        {
            if (_data.ProtectLeaderUntilEscortsLost && memberId == 0 && !IsDestroyed &&
                !Members[0].IsDestroyed)
            {
                for (int i = 1; i < Members.Length; i++)
                {
                    if (Members[i].IsDestroyed) continue;
                    memberId = i;
                    break;
                }
            }
            HardPointModel member = Members[memberId];
            if (IsDestroyed || member.IsDestroyed)
            {
                return;
            }

            damage *= _modifiers.DamageTakenMultiplier;
            bool absorbed = false;
            if (!IsShieldSuppressed && _shields[memberId] > 0f && !_damageMatrix.IsShieldPiercing(damageType))
            {
                // Shields take the same class multiplier as hull; the part the shield could not hold carries on to the hull.
                float shieldMultiplier = _damageMatrix.GetDamageMultiplier(damageType, ShipClass) *
                    (damageType is DamageType.Laser or DamageType.FighterLaser or DamageType.InterceptorLaser
                        or DamageType.HeroLaser
                        ? _data.LaserShieldDamageMultiplier
                        : 1f);
                float shieldDamage = damage * shieldMultiplier;
                absorbed = shieldDamage <= _shields[memberId];
                if (absorbed)
                    _shields[memberId] -= shieldDamage;
                else
                {
                    damage = (shieldDamage - _shields[memberId]) / shieldMultiplier;
                    _shields[memberId] = 0f;
                }
            }

            if (!absorbed)
            {
                member.ApplyDamage(damage * _damageMatrix.GetDamageMultiplier(damageType, ShipClass));
                if (member.IsDestroyed)
                {
                    _shields[memberId] = 0f;
                }
            }

            Recalculate();
            OnValueChanged?.Invoke();
            if (AliveCount == 0)
            {
                IsDestroyed = true;
                OnDestroy?.Invoke();
            }
        }

        /// <summary>Restores <paramref name="fraction"/> of each live fighter's own max shields, so the leader and wingmen refill equally fast.</summary>
        public void RegenerateShields(float fraction)
        {
            if (IsShieldSuppressed) return;
            for (int i = 0; i < Members.Length; i++)
            {
                if (!Members[i].IsDestroyed)
                {
                    float max = GetMemberMaxShields(i) * _shieldsMultiplier;
                    _shields[i] = Math.Min(max, _shields[i] + max * fraction);
                }
            }

            Recalculate();
            OnValueChanged?.Invoke();
        }

        public void RepairHull(float value)
        {
            if (IsDestroyed || value <= 0f) return;
            bool changed = false;
            foreach (HardPointModel member in Members)
            {
                if (member.IsDestroyed || member.Health >= member.MaxHealth) continue;
                member.Repair(value);
                changed = true;
            }
            if (!changed) return;
            Recalculate();
            OnValueChanged?.Invoke();
        }

        public void ReplenishWingmen()
        {
            if (!CanReplenishWingmen) return;
            for (int i = 1; i < Members.Length; i++)
            {
                if (!Members[i].IsDestroyed) continue;
                Members[i].SetHealth(GetMemberHull(i) * _hullMultiplier, 1f);
                _shields[i] = IsShieldSuppressed ? 0f : GetMemberMaxShields(i) * _shieldsMultiplier;
            }
            Recalculate();
            OnValueChanged?.Invoke();
        }

        public void SetShieldSuppressed(bool suppressed)
        {
            if (IsShieldSuppressed == suppressed) return;
            IsShieldSuppressed = suppressed;
            if (suppressed) Array.Clear(_shields, 0, _shields.Length);
            Recalculate();
            OnValueChanged?.Invoke();
        }

        private void Recalculate()
        {
            float hull = 0f;
            float shields = 0f;
            float aliveMaxShields = 0f;
            int alive = 0;
            for (int i = 0; i < Members.Length; i++)
            {
                if (Members[i].IsDestroyed) continue;
                hull += Members[i].Health;
                shields += _shields[i];
                aliveMaxShields += GetMemberMaxShields(i) * _shieldsMultiplier;
                alive++;
            }

            Hull = hull;
            Shields = shields;
            AliveCount = alive;
            AliveMaxShields = aliveMaxShields;
        }
    }
}
