using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>One ship's flight state for an avoidance snapshot. Directions are planar (y = 0).</summary>
    public readonly struct ShipAvoidanceState
    {
        /// <summary>Changes on every new route, stop or brake: results read with an older one are dropped.</summary>
        public int Revision { get; }
        /// <summary>On a route: not standing, anchored, disabled, pivoting or braking. Only flying ships yield.</summary>
        public bool IsFlying { get; }
        /// <summary>Flying and its course may be steered now (no settle hop, arrival correction or last lookahead).</summary>
        public bool CanBend { get; }
        public Vector3 Forward { get; }
        public float Speed { get; }
        /// <summary>Speed the route is flown at (group pace and speed cap applied); 0 = paused.</summary>
        public float RouteSpeed { get; }
        /// <summary>Degrees per second squared.</summary>
        public float TurnAcceleration { get; }
        /// <summary>The route point the follower steers at.</summary>
        public Vector3 AimPoint { get; }
        /// <summary>Where the route ends; the ship's position when it has none.</summary>
        public Vector3 Destination { get; }

        public ShipAvoidanceState(int revision, bool isFlying, bool canBend, Vector3 forward, float speed,
            float routeSpeed, float turnAcceleration, Vector3 aimPoint, Vector3 destination)
        {
            Revision = revision;
            IsFlying = isFlying;
            CanBend = canBend;
            Forward = forward;
            Speed = speed;
            RouteSpeed = routeSpeed;
            TurnAcceleration = turnAcceleration;
            AimPoint = aimPoint;
            Destination = destination;
        }
    }
}
