using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.Entities.MiningFacilities
{
    public class MiningFacilityModel : IModel, IMiningFacilityModelObserver
    {
        public float BaseIncome { get; }

        public MiningFacilityModel(float baseIncome)
        {
            BaseIncome = baseIncome;
        }
    }
}
