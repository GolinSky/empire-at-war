using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.Structures;

namespace EmpireAtWar.Battle.Economy
{
    public class DefendPlatformUnitRequest:UnitRequest<DefendPlatformType>
    {
        public DefendPlatformUnitRequest(FactionData factionData, DefendPlatformType key) : base(factionData, key, StructureKeys.Get(key))
        {
        }
    }
}