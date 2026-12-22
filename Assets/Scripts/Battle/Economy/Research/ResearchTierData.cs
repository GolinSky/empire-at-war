using System;
using EmpireAtWar.Battle.Entities;
using UnityEngine;

namespace EmpireAtWar.Battle.Economy
{
    [Serializable]
    public class ResearchTierData
    {
        [SerializeField] private FactionData factionData;
        [Tooltip("Full effect set of the research line once this tier is complete; it replaces the previous tier.")]
        [SerializeField] private ResearchEffect[] effects;

        public FactionData FactionData => factionData;
        public ResearchEffect[] Effects => effects;

        /// <summary>What the tier multiplies one stat of one class by. Income effects count for every class.</summary>
        public float GetMultiplier(ResearchStat stat, ShipClass shipClass)
        {
            float multiplier = 1f;
            foreach (ResearchEffect effect in effects)
            {
                if (effect.Stat == stat && (stat is ResearchStat.Income or ResearchStat.StationIncome ||
                                            Array.IndexOf(effect.ShipClasses, shipClass) >= 0))
                {
                    multiplier *= effect.Multiplier;
                }
            }

            return multiplier;
        }
    }
}
