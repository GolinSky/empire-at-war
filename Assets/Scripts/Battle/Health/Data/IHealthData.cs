using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Health
{
    public interface IHealthData
    {
        ShipClass ShipClass { get; }
        bool UsesHullHardPointBudget { get; }
        float Hull { get; }
        float Shields { get; }
        float ShieldRegenerateValue { get; }
        float ShieldRegenerateDelay { get; }
        IReadOnlyList<HardPointHealth> HardPointHealth { get; }

        /// <summary>Ignores every structure damage scale and takes full hull and hardpoint damage (space stations).</summary>
        bool TakesFullStructureDamage => false;

        /// <summary>Scale on the hull share the unit's hardpoints split (1 = the shared budget).</summary>
        float HardPointBudgetMultiplier => 1f;
    }
}
