using EmpireAtWar.Controllers.Factions;
using EmpireAtWar.Models.Factions;

namespace EmpireAtWar.Services.Tutorial
{
    public sealed class UnitCompletedHintCondition : IHintCondition
    {
        private readonly IProductionModelObserver _faction;

        public bool IsMet { get; private set; }

        public UnitCompletedHintCondition(IProductionModelObserver faction)
        {
            _faction = faction;
            _faction.OnUnitCompleted += HandleUnitCompleted;
        }

        private void HandleUnitCompleted(UnitRequest request) => IsMet = true;

        public void Dispose() => _faction.OnUnitCompleted -= HandleUnitCompleted;
    }
}
