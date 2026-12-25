using System;
using System.Linq;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using UnityEngine;

namespace EmpireAtWar.Battle.Economy
{
    [Serializable]
    public class ResearchLineData
    {
        [SerializeField] private ResearchDefinition definition;
        [SerializeField] private ResearchTierData[] tiers;

        public ResearchDefinition Definition => definition;

        public ResearchTierData[] Tiers => tiers;

        public ResearchLineData(ResearchDefinition definition, ResearchTierData[] tiers)
        {
            this.definition = definition;
            this.tiers = tiers;
        }

        /// <summary>
        /// A copy without the tiers above the rules' limit and the last tiers that improve only classes the rules ban.
        /// The first tier always stays.
        /// </summary>
        public ResearchLineData TrimFor(ResearchType type, BattleRules rules)
        {
            int count = rules.LimitTiers(type, tiers.Length);
            while (count > 1 && ChangesOnlyBannedClasses(tiers[count - 1], tiers[count - 2], rules))
            {
                count--;
            }

            return new ResearchLineData(definition, tiers.Take(count).ToArray());
        }

        /// <summary>
        /// False when the tiers have equal effects: such a tier works through its number alone (Orbital Weapons).
        /// </summary>
        private static bool ChangesOnlyBannedClasses(ResearchTierData tier, ResearchTierData previous, BattleRules rules)
        {
            bool changesBannedClass = false;
            foreach (ResearchStat stat in Enum.GetValues(typeof(ResearchStat)))
            {
                foreach (ShipClass shipClass in Enum.GetValues(typeof(ShipClass)))
                {
                    if (tier.GetMultiplier(stat, shipClass) == previous.GetMultiplier(stat, shipClass))
                    {
                        continue;
                    }

                    if (rules.Allows(shipClass))
                    {
                        return false;
                    }

                    changesBannedClass = true;
                }
            }

            return changesBannedClass;
        }
    }
}
