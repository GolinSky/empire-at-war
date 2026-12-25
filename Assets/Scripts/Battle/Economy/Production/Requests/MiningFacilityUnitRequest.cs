using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Structures;

namespace EmpireAtWar.Battle.Economy
{
    public class MiningFacilityUnitRequest : UnitRequest<MiningFacilityType>
    {
        public MiningFacilityUnitRequest(FactionData factionData, MiningFacilityType key) : base(factionData, key, StructureKeys.Get(key))
        {
        }
    }
}