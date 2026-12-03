using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    public interface IReplenishWingmenFacade : IEntityFacade
    {
        bool CanReplenishWingmen { get; }
        void ReplenishWingmen();
    }
}
