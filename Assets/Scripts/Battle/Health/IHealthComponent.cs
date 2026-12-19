using EmpireAtWar.Battle.Combat;

namespace EmpireAtWar.Battle.Health
{
    public interface IHealthComponent
    {
        bool Destroyed { get; }
        IHealthModelObserver HealthModelObserver { get; }

        void ApplyDamage(float damage, DamageType damageType, int shipUnitId);

        /// <summary>A squadron's hit: hull and hardpoints take the squadron damage scale instead of the ship one.</summary>
        void ApplyStrikecraftDamage(float damage, DamageType damageType, int shipUnitId) =>
            ApplyDamage(damage, damageType, shipUnitId);
    }
}
