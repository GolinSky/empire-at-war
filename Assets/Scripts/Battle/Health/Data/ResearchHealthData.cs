using System.Collections.Generic;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Health
{
    /// <summary>
    /// Decorates base health data with the owning faction's researched hull and shield capacity.
    /// Values are read live, so research completed mid-battle applies to units already on the field.
    /// </summary>
    public sealed class ResearchHealthData : IHealthData
    {
        private readonly IHealthData _healthData;
        private readonly IReadOnlyList<IFactionResearchModelObserver> _research;

        public ShipClass ShipClass => _healthData.ShipClass;
        public bool UsesHullHardPointBudget => _healthData.UsesHullHardPointBudget;
        public float Hull
        {
            get
            {
                float hull = _healthData.Hull;
                for (int i = 0; i < _research.Count; i++)
                    hull *= _research[i].GetMultiplier(ResearchStat.HullCapacity, ShipClass);
                return hull;
            }
        }
        public float Shields
        {
            get
            {
                float shields = _healthData.Shields;
                for (int i = 0; i < _research.Count; i++)
                    shields *= _research[i].GetMultiplier(ResearchStat.ShieldCapacity, ShipClass);
                return shields;
            }
        }
        public float ShieldRegenerateValue => _healthData.ShieldRegenerateValue;
        public float ShieldRegenerateDelay => _healthData.ShieldRegenerateDelay;
        public IReadOnlyList<HardPointHealth> HardPointHealth => _healthData.HardPointHealth;
        public bool TakesFullStructureDamage => _healthData.TakesFullStructureDamage;
        public float HardPointBudgetMultiplier => _healthData.HardPointBudgetMultiplier;

        public ResearchHealthData(IHealthData healthData,
            IReadOnlyList<IFactionResearchModelObserver> research)
        {
            _healthData = healthData;
            _research = research;
        }
    }
}
