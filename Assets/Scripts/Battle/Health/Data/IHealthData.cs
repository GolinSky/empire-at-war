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
    }
}
