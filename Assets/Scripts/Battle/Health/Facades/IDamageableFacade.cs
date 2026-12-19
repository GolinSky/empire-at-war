using EmpireAtWar.Battle.Entities;
﻿using EmpireAtWar.Battle.Combat;

namespace EmpireAtWar.Battle.Health
{
    public interface IDamageableFacade : IEntityFacade
    {
        void ApplyDamage(float damage, DamageType damageType, int id);

        /// <summary>A squadron's hit: ship hull and hardpoints take the squadron damage scale.</summary>
        void ApplyStrikecraftDamage(float damage, DamageType damageType, int id) => ApplyDamage(damage, damageType, id);
        // todo: add HasCommand<T>: bool
    }
}