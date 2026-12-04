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

        public ShipRoutePlan(
            ShipRoute route,
            Vector3 destination,
            Vector3? detour,
            float turnDuration,
            bool isStationary = false)
        {
            Destination = destination;
            Detour = detour;
            Route = route;
            TurnDuration = turnDuration;
            IsStationary = isStationary;
        }
    }
}
