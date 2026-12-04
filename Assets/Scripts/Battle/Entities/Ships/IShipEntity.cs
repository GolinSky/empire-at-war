using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.Ships
{
    public interface IShipEntity
    {
        PlayerId Owner { get; }
        Vector3 WorldPosition { get; }
        float NavigationRadius { get; }
        float NavigationSpeed { get; }
        long EntityId { get; }
        UnitOrderType CurrentOrder { get; }
    }
}
