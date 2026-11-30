using System;

namespace EmpireAtWar.Entities.EnemyFaction.Models
{
    /// <summary>
    /// G4 (D4, 2026-11-30): how much of the live fleet cap the AI fields. Normal play fields <see cref="FIELD_SHARE"/>
    /// and keeps the rest as paid reserve; a fight it would otherwise lose fields the whole cap. A flagship always may
    /// land into the free room above the share, so the room stays open for it instead of filling with small ships.
    /// </summary>
    public static class EnemyFieldCapacityRule
    {
        public const float FIELD_SHARE = 0.75f;
        /// <summary>Population from which a ship is a flagship (Executor, Viscount, MC80 Independence, Xyston).</summary>
        public const int FLAGSHIP_CAPACITY = 20;

        public static int GetFieldCapacity(int maxUnitCapacity, int unitCapacity, bool unequalFight) =>
            unequalFight || unitCapacity >= FLAGSHIP_CAPACITY
                ? maxUnitCapacity
                : (int)Math.Ceiling(maxUnitCapacity * FIELD_SHARE);
    }
}
