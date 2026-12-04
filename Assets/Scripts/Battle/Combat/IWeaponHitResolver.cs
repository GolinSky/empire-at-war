using EmpireAtWar.Battle.Health;

namespace EmpireAtWar.Battle.Combat
{
    public interface IWeaponHitResolver
    {
        /// <summary>Chance that one shot of this profile hits the target; a miss is visual only.</summary>
        float GetHitChance(TargetGroup attackData, WeaponProfile profile);

        /// <param name="damageDuration">Seconds after arrival to spread the damage over in ticks; 0 lands it at once.</param>
        /// <param name="missile">In-flight record when the shot can be intercepted; null otherwise.</param>
        void ApplyDamage(TargetGroup attackData, IHardPointTarget hardPointModel, WeaponProfile profile, float attackDelay,
            float damageDuration, IncomingMissile missile);

        bool CommitImpact(TargetGroup attackData, IHardPointTarget hardPointModel, float damage, DamageType damageType,
            int targetId);
    }
}
