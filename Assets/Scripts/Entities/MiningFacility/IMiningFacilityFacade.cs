using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Entities.MiningFacility
{
    public interface IMiningFacilityFacade : IEntityFacade
    {
        float GrossIncome { get; }
    }
}
