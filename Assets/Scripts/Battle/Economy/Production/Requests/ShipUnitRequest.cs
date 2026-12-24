using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Economy
{
    public class ShipUnitRequest: UnitRequest<ShipType>
    {
        public ShipUnitRequest(FactionData factionData, ShipType key) : base(factionData, key, UnitKeys.Get(key))
        {
        }
    }
}