
namespace EmpireAtWar.Battle.Economy
{
    public class ResearchUnitRequest : UnitRequest<ResearchType>
    {
        public int Tier { get; }

        public ResearchUnitRequest(FactionData factionData, ResearchType key, int tier) : base(factionData, key, ResearchKeys.Get(key))
        {
            Tier = tier;
        }
    }
}
