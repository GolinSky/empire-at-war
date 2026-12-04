using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;

namespace EmpireAtWar.Battle.Entities.Ships
{
    public interface IShipData
    {
        ShipClass ShipClass { get; }
        UnitRole Roles { get; }
        float MinMoveCoefficient { get; }
        float DestroyDelay { get; }
        UnitWreckData Wreck { get; }
    }
}
