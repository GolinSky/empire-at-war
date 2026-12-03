using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.Entities.MiningFacilities
{
    public interface IMiningFacilityModelObserver : IModelObserver
    {
        float BaseIncome { get; }
    }
}
