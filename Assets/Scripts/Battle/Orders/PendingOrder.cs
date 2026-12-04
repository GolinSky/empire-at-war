using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Navigation;

namespace EmpireAtWar.Battle.Orders
{
    public sealed class PendingOrder
    {
        private readonly List<FormationPoint> _waypoints = new List<FormationPoint>();

        public event Action Changed;

        public UnitOrderAction? Pending { get; private set; }
        public bool IsAltPlacement { get; private set; }
        public IReadOnlyList<FormationPoint> Waypoints => _waypoints;

        public void Start(UnitOrderAction action, bool altPlacement = false)
        {
            Pending = action;
            IsAltPlacement = altPlacement;
            _waypoints.Clear();
            Changed?.Invoke();
        }

        public void AddWaypoint(FormationPoint point)
        {
            _waypoints.Add(point);
            Changed?.Invoke();
        }

        public void Cancel()
        {
            Pending = null;
            IsAltPlacement = false;
            _waypoints.Clear();
            Changed?.Invoke();
        }
    }
}
