using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.Orders
{
    public readonly struct UnitOrder
    {
        public UnitOrderAction Action { get; }
        public PlayerId Issuer { get; }
        public Vector3 Point { get; }
        public IEntity Target { get; }
        public IReadOnlyList<Vector3> Waypoints { get; }
        public int TargetHardPointId { get; }
        public bool IsLoose { get; }

        public UnitOrder(UnitOrderAction action, PlayerId issuer, Vector3 point,
            IEntity target = null, IReadOnlyList<Vector3> waypoints = null,
            int targetHardPointId = UnitOrderModel.NO_HARD_POINT, bool isLoose = false)
        {
            Action = action;
            Issuer = issuer;
            Point = point;
            Target = target;
            Waypoints = waypoints;
            TargetHardPointId = targetHardPointId;
            IsLoose = isLoose;
        }
    }
}
