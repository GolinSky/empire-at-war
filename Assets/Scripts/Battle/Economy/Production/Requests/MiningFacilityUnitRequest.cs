using EmpireAtWar.Battle.Entities.MiningFacilities;

namespace EmpireAtWar.Battle.Economy
{
    public class MiningFacilityUnitRequest : UnitRequest<MiningFacilityType>
    {
        public MiningFacilityUnitRequest(FactionData factionData, MiningFacilityType key) : base(factionData, key)
        {
        }
    }
}