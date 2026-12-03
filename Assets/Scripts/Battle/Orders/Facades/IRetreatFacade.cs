using EmpireAtWar.Battle.Entities;
using UnityEngine;

namespace EmpireAtWar.Battle.Orders
{
    public interface IRetreatFacade : IEntityFacade
    {
        Vector3 WorldPosition { get; }
        float NavigationRadius { get; }

        void Retreat(Vector3 destination);
    }
}
