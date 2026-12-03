using EmpireAtWar.Battle.Economy;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary><see cref="EnemyProductionStrategy"/>'s research choice: the next income or combat tier.</summary>
    internal sealed class EnemyResearchPicker
    {
        private readonly EnemyPurchaseRules _rules;
        private readonly IEnemyPurchaseProcessor _purchaseProcessor;
        private readonly IUnitRequestFactory _requestFactory;
        private readonly IFactionResearchModelObserver _research;

        internal EnemyResearchPicker(
            EnemyPurchaseRules rules,
            IEnemyPurchaseProcessor purchaseProcessor,
            IUnitRequestFactory requestFactory,
            IFactionResearchModelObserver research)
        {
            _rules = rules;
            _purchaseProcessor = purchaseProcessor;
            _requestFactory = requestFactory;
            _research = research;
        }

        /// <summary>
        /// Picks the cheapest unlocked next tier, not already being researched, among the lines that raise income
        /// (<paramref name="raisesIncome"/>) or among the combat lines.
        /// </summary>
        internal bool TrySelectResearch(
            bool raisesIncome,
            out ResearchType selectedType,
            out ResearchTierData selectedTier)
        {
            selectedType = default;
            selectedTier = null;
            if (!raisesIncome && CountCombatResearchInProduction() >= EnemyProductionStrategy.MAX_ACTIVE_COMBAT_RESEARCH)
            {
                return false;
            }

            foreach (ResearchType researchType in _research.ResearchTypes)
            {
                if (!_research.TryGetNextTier(researchType, out ResearchTierData tier) ||
                    RaisesIncome(tier) != raisesIncome ||
                    !_rules.IsAvailable(tier.FactionData) ||
                    !_rules.CanReserve<ResearchUnitRequest>(researchType.ToString(), tier.FactionData))
                {
                    continue;
                }

                int priority = IncomePriority(researchType);
                int selectedPriority = IncomePriority(selectedType);
                if (selectedTier == null || priority > selectedPriority ||
                    priority == selectedPriority && tier.FactionData.Price < selectedTier.FactionData.Price)
                {
                    selectedType = researchType;
                    selectedTier = tier;
                }
            }

            return selectedTier != null;
        }

        internal UnitRequest CreateResearchRequest(ResearchType researchType, ResearchTierData tier)
        {
            return _requestFactory.ConstructUnitRequest(
                tier.FactionData,
                researchType,
                _research.GetCompletedTiers(researchType) + 1);
        }

        private static int IncomePriority(ResearchType type) => type switch
        {
            ResearchType.IncreasedStationIncome => 2,
            ResearchType.IncreasedProduction => 1,
            _ => 0
        };

        private static bool RaisesIncome(ResearchTierData tier)
        {
            foreach (ResearchEffect effect in tier.Effects)
            {
                if (effect.Stat == ResearchStat.Income || effect.Stat == ResearchStat.StationIncome)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>A line in production still offers the tier being built as its next tier.</summary>
        private int CountCombatResearchInProduction()
        {
            int count = 0;
            foreach (ResearchType researchType in _research.ResearchTypes)
            {
                if (_research.TryGetNextTier(researchType, out ResearchTierData tier) && !RaisesIncome(tier) &&
                    _purchaseProcessor.GetQueueRemainingTime(researchType.ToString()) > 0f)
                {
                    count++;
                }
            }

            return count;
        }
    }
}
