using EmpireAtWar.Battle.Entities;
using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.Orders
{
    public interface IWaypointMoveFacade : IEntityFacade
    {
        Vector3 WorldPosition { get; }
        float NavigationRadius { get; }

        void MoveAlong(IReadOnlyList<Vector3> waypoints);
    }
}
