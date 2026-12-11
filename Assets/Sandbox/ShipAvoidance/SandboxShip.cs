using Nebukam.ORCA;
using UnityEngine;

namespace EmpireAtWar.Sandbox.ShipAvoidance
{
    /// <summary>
    /// One ship in the sandbox: it can only fly forward and turn at its real rate, like a ship in battle.
    /// Positions are planar (x = world X, y = world Z); heading 0 = +Z, clockwise in degrees.
    /// </summary>
    public sealed class SandboxShip
    {
        // Same as the battle follower's SNAP_DISTANCE: closer than this the ship counts as arrived.
        private const float ARRIVAL_DISTANCE = 2f;
        private const float MIN_DESIRED_SPEED = 0.01f;

        private float _yawRate;

        public SandboxShip(SandboxShipClass shipClass, Agent agent, Vector2 position, float heading,
            Vector2 destination)
        {
            Class = shipClass;
            Agent = agent;
            Position = position;
            Heading = heading;
            Destination = destination;
        }

        public SandboxShipClass Class { get; }
        public Agent Agent { get; }
        public Vector2 Position { get; private set; }
        public float Heading { get; private set; }
        public float Speed { get; private set; }
        public Vector2 Destination { get; }
        public bool HasArrived { get; private set; }
        public bool Steers { get; set; }
        public bool IsOverlapping { get; set; }

        public Vector2 Forward =>
            new Vector2(Mathf.Sin(Heading * Mathf.Deg2Rad), Mathf.Cos(Heading * Mathf.Deg2Rad));

        public Vector2 Velocity => Forward * Speed;

        /// <summary>Straight to the destination, braking so the hull stops on it.</summary>
        public Vector2 PreferredVelocity()
        {
            Vector2 toDestination = Destination - Position;
            float distance = toDestination.magnitude;
            HasArrived |= distance <= ARRIVAL_DISTANCE;
            if (HasArrived)
            {
                return Vector2.zero;
            }

            float brakingSpeed = Mathf.Sqrt(2f * Class.Acceleration * distance);
            return toDestination / distance * Mathf.Min(Class.Speed, brakingSpeed);
        }

        /// <summary>Turns toward the wanted velocity at the hull's turn rate and flies forward only.</summary>
        public void Step(Vector2 desiredVelocity, float deltaTime)
        {
            float desiredSpeed = desiredVelocity.magnitude;
            float targetSpeed = 0f;
            float remaining = 0f;
            if (desiredSpeed > MIN_DESIRED_SPEED)
            {
                float desiredHeading = Mathf.Atan2(desiredVelocity.x, desiredVelocity.y) * Mathf.Rad2Deg;
                remaining = Mathf.DeltaAngle(Heading, desiredHeading);
                // Off the bow the hull slows; past the beam it stops and turns in place.
                targetSpeed = desiredSpeed * Mathf.Max(0f, Mathf.Cos(remaining * Mathf.Deg2Rad));
            }

            Heading += StepYaw(remaining, deltaTime);
            Speed = Mathf.MoveTowards(Speed, targetSpeed, Class.Acceleration * deltaTime);
            Position += Forward * (Speed * deltaTime);
        }

        // Same rule as the battle's ShipRotationKinematics.StepYawDegrees: speed the turn up to the rate that
        // still stops on the heading.
        private float StepYaw(float remaining, float deltaTime)
        {
            float brakingRate = Mathf.Sqrt(2f * Class.TurnAcceleration * Mathf.Abs(remaining));
            float wantedRate = Mathf.Sign(remaining) * Mathf.Min(Class.RotationSpeed, brakingRate);
            _yawRate = Mathf.MoveTowards(_yawRate, wantedRate, Class.TurnAcceleration * deltaTime);
            float yawStep = _yawRate * deltaTime;
            if (remaining != 0f && Mathf.Abs(yawStep) >= Mathf.Abs(remaining) &&
                Mathf.Sign(yawStep) == Mathf.Sign(remaining))
            {
                _yawRate = 0f;
                return remaining;
            }

            return yawStep;
        }
    }
}
