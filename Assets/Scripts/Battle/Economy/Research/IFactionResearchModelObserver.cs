using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.Economy
{
    public interface IFactionResearchModelObserver : IModelObserver
    {
        event Action<ResearchType> OnResearchCompleted;

        IReadOnlyCollection<ResearchType> ResearchTypes { get; }
        float IncomeMultiplier { get; }
        float StationIncomeMultiplier { get; }

        bool TryGetNextTier(ResearchType researchType, out ResearchTierData tier);

        int GetCompletedTiers(ResearchType researchType);

        /// <summary>Completed tiers of the line that drives the rule; 0 when the faction has no such line.</summary>
        int GetRuleTiers(ResearchRule rule);

        ResearchDefinition GetDefinition(ResearchType researchType);

        float GetMultiplier(ResearchStat stat, ShipClass shipClass);
    }
}
