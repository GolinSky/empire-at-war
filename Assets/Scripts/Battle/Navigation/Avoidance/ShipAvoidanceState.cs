using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>One ship's flight state for a speed-planning tick. Directions are planar (y = 0).</summary>
    public readonly struct ShipAvoidanceState
    {
        /// <summary>Changes on every new route, stop or brake: plans read with an older one are dropped.</summary>
        public int Revision { get; }
        /// <summary>On a route: not standing, anchored, disabled, pivoting or braking. Only flying ships plan.</summary>
        public bool IsFlying { get; }
        public Vector3 Forward { get; }
        public float Speed { get; }
        /// <summary>Speed the route is flown at (group pace and speed cap applied); 0 = paused.</summary>
        public float RouteSpeed { get; }
        /// <summary>Units per second squared, both ways.</summary>
        public float Acceleration { get; }
        /// <summary>The route flown; null without one.</summary>
        public ShipRoute Route { get; }
        /// <summary>Route distance covered now.</summary>
        public float RouteDistance { get; }
        /// <summary>A plan for a new destination waits in the plan queue: a ship standing with one is about to leave.</summary>
        public bool HasQueuedPlan { get; }
        /// <summary>Turning on the spot, toward a target or onto its route: the hull sweeps the circle around it.</summary>
        public bool IsTurningInPlace { get; }

        public ShipAvoidanceState(int revision, bool isFlying, Vector3 forward, float speed, float routeSpeed,
            float acceleration, ShipRoute route, float routeDistance, bool hasQueuedPlan = false,
            bool isTurningInPlace = false)
        {
            Revision = revision;
            IsFlying = isFlying;
            Forward = forward;
            Speed = speed;
            RouteSpeed = routeSpeed;
            Acceleration = acceleration;
            Route = route;
            RouteDistance = routeDistance;
            HasQueuedPlan = hasQueuedPlan;
            IsTurningInPlace = isTurningInPlace;
        }
    }
}
