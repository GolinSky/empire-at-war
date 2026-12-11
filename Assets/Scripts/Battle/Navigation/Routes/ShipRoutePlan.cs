using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    internal readonly struct ShipRoutePlan
    {
        public Vector3 Destination { get; }
        public Vector3? Detour { get; }
        public ShipRoute Route { get; }
        public float TurnDuration { get; }
        public bool IsStationary { get; }
        /// <summary>Another ship's hull is on the route and no way round it was accepted.</summary>
        public bool IsShipBlocked { get; }

        public ShipRoutePlan(
            ShipRoute route,
            Vector3 destination,
            Vector3? detour,
            float turnDuration,
            bool isStationary = false,
            bool isShipBlocked = false)
        {
            IsShipBlocked = isShipBlocked;
            Destination = destination;
            Detour = detour;
            Route = route;
            TurnDuration = turnDuration;
            IsStationary = isStationary;
        }
    }
}
