using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>One ship's flight state for an avoidance snapshot. Directions are planar (y = 0).</summary>
    public readonly struct ShipAvoidanceState
    {
        /// <summary>Changes on every new route, stop, brake or pivot: results read with an older one are dropped.</summary>
        public int Revision { get; }
        /// <summary>Flying on a route: not standing, anchored, pivoting or braking. Only flying ships yield.</summary>
        public bool IsFlying { get; }
        /// <summary>Flying and its course may be bent now (no settle hop, arrival correction or last lookahead).</summary>
        public bool CanBend { get; }
        public Vector3 Forward { get; }
        public float Speed { get; }
        /// <summary>Degrees per second, + right.</summary>
        public float YawRate { get; }
        /// <summary>Speed the route is flown at (group pace and speed cap applied); 0 = paused.</summary>
        public float RouteSpeed { get; }
        /// <summary>Units per second squared, both ways.</summary>
        public float Acceleration { get; }
        /// <summary>Degrees per second squared.</summary>
        public float TurnAcceleration { get; }
        /// <summary>The route point the follower steers at.</summary>
        public Vector3 AimPoint { get; }
        /// <summary>Where the route ends; the ship's position when it has none.</summary>
        public Vector3 Destination { get; }
        /// <summary>Distance the ship still travels: route left, or its braking distance.</summary>
        public float TravelLeft { get; }
        /// <summary>The side of the last bend, -1 left, +1 right, 0 none yet on this route.</summary>
        public int LastSide { get; }

        public ShipAvoidanceState(int revision, bool isFlying, bool canBend, Vector3 forward, float speed,
            float yawRate, float routeSpeed, float acceleration, float turnAcceleration, Vector3 aimPoint,
            Vector3 destination, float travelLeft, int lastSide)
        {
            Revision = revision;
            IsFlying = isFlying;
            CanBend = canBend;
            Forward = forward;
            Speed = speed;
            YawRate = yawRate;
            RouteSpeed = routeSpeed;
            Acceleration = acceleration;
            TurnAcceleration = turnAcceleration;
            AimPoint = aimPoint;
            Destination = destination;
            TravelLeft = travelLeft;
            LastSide = lastSide;
        }
    }
}
