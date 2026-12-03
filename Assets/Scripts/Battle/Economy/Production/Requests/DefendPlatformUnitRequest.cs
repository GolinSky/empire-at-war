using EmpireAtWar.Battle.Entities.DefendPlatforms;

namespace EmpireAtWar.Battle.Economy
{
    public class DefendPlatformUnitRequest:UnitRequest<DefendPlatformType>
    {
        public DefendPlatformUnitRequest(FactionData factionData, DefendPlatformType key) : base(factionData, key)
        {
        }
    }
}