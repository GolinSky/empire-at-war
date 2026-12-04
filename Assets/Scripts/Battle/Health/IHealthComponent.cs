using EmpireAtWar.Battle.Combat;

namespace EmpireAtWar.Battle.Health
{
    public interface IHealthComponent
    {
        bool Destroyed { get; }
        IHealthModelObserver HealthModelObserver { get; }

        void ApplyDamage(float damage, DamageType damageType, int shipUnitId);
    }
}
