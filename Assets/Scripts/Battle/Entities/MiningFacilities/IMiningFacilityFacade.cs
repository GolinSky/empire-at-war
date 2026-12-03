using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Entities.MiningFacilities
{
    public interface IMiningFacilityFacade : IEntityFacade
    {
        float GrossIncome { get; }
    }
}
