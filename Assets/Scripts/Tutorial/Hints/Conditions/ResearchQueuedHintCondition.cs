using System.Collections.Generic;
using EmpireAtWar.Battle.Economy;

namespace EmpireAtWar.Tutorial.Hints
{
    /// <summary>
    /// Met when the player buys research (of one group, or any when null): queued research grows. Research already
    /// in the queue when the condition starts does not count.
    /// </summary>
    public sealed class ResearchQueuedHintCondition : IHintCondition
    {
        private readonly IFactionResearchModelObserver _research;
        private readonly IProductionModelObserver _faction;
        private readonly bool? _isEconomy;
        private int _queued;

        public bool IsMet { get; private set; }

        public ResearchQueuedHintCondition(IFactionResearchModelObserver research, IProductionModelObserver faction,
            bool? isEconomy)
        {
            _research = research;
            _faction = faction;
            _isEconomy = isEconomy;
            _queued = CountResearch(_faction.GetProductionQueueSnapshots());
            _faction.OnProductionChanged += HandleProductionChanged;
        }

        private void HandleProductionChanged(IReadOnlyList<ProductionQueueSnapshot> queue)
        {
            int queued = CountResearch(queue);
            if (queued > _queued) IsMet = true;
            _queued = queued;
        }

        private int CountResearch(IReadOnlyList<ProductionQueueSnapshot> queue)
        {
            int count = 0;
            foreach (ProductionQueueSnapshot item in queue)
                if (item.UnitRequest is ResearchUnitRequest research &&
                    (!_isEconomy.HasValue || _research.GetDefinition(research.Key).IsEconomy == _isEconomy.Value))
                    count += item.Count;
            return count;
        }

        public void Dispose() => _faction.OnProductionChanged -= HandleProductionChanged;
    }
}
