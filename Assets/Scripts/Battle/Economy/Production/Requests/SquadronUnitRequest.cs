using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Economy
{
    public class SquadronUnitRequest : UnitRequest<SquadronType>
    {
        public SquadronUnitRequest(FactionData factionData, SquadronType key) : base(factionData, key, UnitKeys.Get(key))
        {
        }
    }
}
