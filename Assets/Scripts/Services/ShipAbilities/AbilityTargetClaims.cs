using System.Collections.Generic;
using EmpireAtWar.Entities.Ship.Abilities;

namespace EmpireAtWar.Services.ShipAbilities
{
    /// <summary>
    /// Which targeted abilities are running on, or about to start on, each target. A running ability holds its
    /// claim until its slot leaves Active; a reservation (target picked, ability not started yet) expires on its own.
    /// </summary>
    public sealed class AbilityTargetClaims
    {
        private readonly List<Entry> _claims = new List<Entry>();

        public void Claim(ShipAbilitySlot slot, long casterId, long targetId, float damage) =>
            Set(new Entry(slot, casterId, targetId, damage, float.PositiveInfinity));

        public void Reserve(ShipAbilitySlot slot, long casterId, long targetId, float damage, float now, float expiresAt)
        {
            for (int i = _claims.Count - 1; i >= 0; i--)
                if (!_claims[i].IsValid(now)) _claims.RemoveAt(i);
            Set(new Entry(slot, casterId, targetId, damage, expiresAt));
        }

        public void Release(ShipAbilitySlot slot)
        {
            for (int i = _claims.Count - 1; i >= 0; i--)
                if (_claims[i].Slot == slot) _claims.RemoveAt(i);
        }

        /// <summary>The entity left the battle: drops its own claims and every claim on it.</summary>
        public void ReleaseEntity(long id)
        {
            for (int i = _claims.Count - 1; i >= 0; i--)
                if (_claims[i].CasterId == id || _claims[i].TargetId == id) _claims.RemoveAt(i);
        }

        /// <summary>Another caster's cast of the same ability is on the target.</summary>
        public bool IsTaken(long targetId, ShipAbilitySlot asking, float now)
        {
            foreach (Entry claim in _claims)
                if (claim.TargetId == targetId && claim.Slot != asking && claim.Slot.Id == asking.Id && claim.IsValid(now))
                    return true;
            return false;
        }

        /// <summary>Expected damage of the other casters' abilities on the target.</summary>
        public float ClaimedDamage(long targetId, ShipAbilitySlot asking, float now)
        {
            float damage = 0f;
            foreach (Entry claim in _claims)
                if (claim.TargetId == targetId && claim.Slot != asking && claim.IsValid(now)) damage += claim.Damage;
            return damage;
        }

        private void Set(Entry claim)
        {
            Release(claim.Slot);
            _claims.Add(claim);
        }

        private readonly struct Entry
        {
            public readonly ShipAbilitySlot Slot;
            public readonly long CasterId;
            public readonly long TargetId;
            public readonly float Damage;
            private readonly float _expiresAt;

            public Entry(ShipAbilitySlot slot, long casterId, long targetId, float damage, float expiresAt)
            {
                Slot = slot;
                CasterId = casterId;
                TargetId = targetId;
                Damage = damage;
                _expiresAt = expiresAt;
            }

            // A running claim has no expiry and lives while its slot is Active.
            public bool IsValid(float now) =>
                float.IsPositiveInfinity(_expiresAt) ? Slot.State == ShipAbilityState.Active : now < _expiresAt;
        }
    }
}
