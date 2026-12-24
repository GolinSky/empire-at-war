using System;
using EmpireAtWar.Battle.Economy;
using UnityEngine;

namespace EmpireAtWar.Battle.Flow
{
    /// <summary>The last tier of one research line that a ruleset offers.</summary>
    [Serializable]
    public struct ResearchTierLimit
    {
        [SerializeField] private ResearchType type;
        [SerializeField, Min(1)] private int maxTier;

        public ResearchType Type => type;
        public int MaxTier => maxTier;

        public ResearchTierLimit(ResearchType type, int maxTier)
        {
            this.type = type;
            this.maxTier = maxTier;
        }
    }
}
