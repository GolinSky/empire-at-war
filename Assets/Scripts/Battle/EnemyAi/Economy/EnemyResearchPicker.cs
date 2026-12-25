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
        /// (<paramref name="raisesIncome"/>) or among the combat lines. <paramref name="preferOrbital"/>: an open
        /// <see cref="ResearchRule.OrbitalWeapons"/> tier goes first (station assaults use its ion charge).
        /// </summary>
        internal bool TrySelectResearch(
            bool raisesIncome,
            out ResearchType selectedType,
            out ResearchTierData selectedTier,
            bool preferOrbital = false)
        {
            selectedType = default;
            selectedTier = null;
            int selectedPriority = 0;
            if (!raisesIncome && CountCombatResearchInProduction() >= EnemyProductionStrategy.MAX_ACTIVE_COMBAT_RESEARCH)
            {
                return false;
            }

            foreach (ResearchType researchType in _research.ResearchTypes)
            {
                if (!_research.TryGetNextTier(researchType, out ResearchTierData tier) ||
                    RaisesIncome(tier) != raisesIncome ||
                    !_rules.IsLevelReached(tier.FactionData) ||
                    !_rules.CanReserve<ResearchUnitRequest>(ResearchKeys.Get(researchType), tier.FactionData))
                {
                    continue;
                }

                int priority = Priority(researchType, preferOrbital);
                if (selectedTier == null || priority > selectedPriority ||
                    priority == selectedPriority && tier.FactionData.Price < selectedTier.FactionData.Price)
                {
                    selectedType = researchType;
                    selectedPriority = priority;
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

        internal bool IsEconomy(ResearchType type) => _research.GetDefinition(type).IsEconomy;

        internal bool IsOrbital(ResearchType type) => _research.GetDefinition(type).Rule == ResearchRule.OrbitalWeapons;

        private int Priority(ResearchType type, bool preferOrbital) =>
            preferOrbital && IsOrbital(type) ? int.MaxValue : _research.GetDefinition(type).AiPriority;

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
                    _purchaseProcessor.GetQueueRemainingTime(ResearchKeys.Get(researchType)) > 0f)
                {
                    count++;
                }
            }

            return count;
        }
    }
}
