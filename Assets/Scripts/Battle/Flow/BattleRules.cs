using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using UnityEngine;

namespace EmpireAtWar.Battle.Flow
{
    /// <summary>The values of one <see cref="BattleRuleset"/>; every player of a battle shares them.</summary>
    [Serializable]
    public sealed class BattleRules
    {
        [SerializeField] private int maxUnitCapacity;
        [SerializeField] private ShipClass[] bannedShipClasses;
        [SerializeField] private ResearchTierLimit[] researchTierLimits;

        /// <summary>Population each player may field.</summary>
        public int MaxUnitCapacity => maxUnitCapacity;
        public IReadOnlyList<ShipClass> BannedShipClasses => bannedShipClasses;
        public bool BansShips => bannedShipClasses.Length > 0;
        /// <summary>True when a faction's research lines can lose tiers: banned classes or a tier limit.</summary>
        public bool TrimsResearch => BansShips || researchTierLimits.Length > 0;

        public BattleRules(int maxUnitCapacity, params ShipClass[] bannedShipClasses)
            : this(maxUnitCapacity, bannedShipClasses, Array.Empty<ResearchTierLimit>())
        {
        }

        public BattleRules(int maxUnitCapacity, ShipClass[] bannedShipClasses, ResearchTierLimit[] researchTierLimits)
        {
            this.maxUnitCapacity = maxUnitCapacity;
            this.bannedShipClasses = bannedShipClasses;
            this.researchTierLimits = researchTierLimits;
        }

        public bool Allows(ShipClass shipClass) => Array.IndexOf(bannedShipClasses, shipClass) < 0;

        /// <summary>How many of a research line's tiers the rules offer.</summary>
        public int LimitTiers(ResearchType type, int tierCount)
        {
            foreach (ResearchTierLimit limit in researchTierLimits)
            {
                if (limit.Type == type)
                {
                    return Math.Min(tierCount, limit.MaxTier);
                }
            }

            return tierCount;
        }
    }
}
