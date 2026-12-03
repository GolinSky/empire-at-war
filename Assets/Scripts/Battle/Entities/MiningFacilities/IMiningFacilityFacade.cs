using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Entities.MiningFacilities
{
    public interface IMiningFacilityFacade : IEntityFacade
    {
        float GrossIncome { get; }

        /// <summary>Income per payment before research and construction.</summary>
        float BaseIncome { get; }
    }
}
