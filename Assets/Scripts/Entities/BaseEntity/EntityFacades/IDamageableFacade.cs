using EmpireAtWar.Battle.Combat;

namespace EmpireAtWar.Entities.BaseEntity.EntityFacades
{
    public interface IDamageableFacade : IEntityFacade
    {
        void ApplyDamage(float damage, DamageType damageType, int id);
        // todo: add HasCommand<T>: bool
    }
}