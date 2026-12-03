using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Mvc;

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

        float GetMultiplier(ResearchStat stat, ShipClass shipClass);
    }
}
