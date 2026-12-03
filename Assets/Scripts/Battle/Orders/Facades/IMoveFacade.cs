using EmpireAtWar.Battle.Entities;
﻿using UnityEngine;
using EmpireAtWar.Battle.Orders;

namespace EmpireAtWar.Battle.Orders
{
    public interface IMoveFacade: IEntityFacade
    {
        Vector3 WorldPosition { get; }
        float NavigationRadius { get; }
        float PaceSpeed { get; }

        void MoveTo(Vector3 worldPosition, PaceCluster pace = null);
    }
}
