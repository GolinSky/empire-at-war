using EmpireAtWar.Battle.Entities;
﻿using EmpireAtWar.Battle.Combat;

namespace EmpireAtWar.Battle.Health
{
    public interface IDamageableFacade : IEntityFacade
    {
        void ApplyDamage(float damage, DamageType damageType, int id);
        // todo: add HasCommand<T>: bool
    }
}