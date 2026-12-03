using System;
using UnityEngine;

namespace EmpireAtWar.Battle.Economy
{
    [Serializable]
    public class ResearchLineData
    {
        [SerializeField] private ResearchTierData[] tiers;

        public ResearchTierData[] Tiers => tiers;
    }
}
