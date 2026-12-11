using Unity.Mathematics;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// One rolled-forward motion of a ship, by the route follower's own rules: yaw steps with turn acceleration, speed
    /// limited by the turn and by the distance left, stop at the route's end. Burst-safe. Planar: x, z → x, y.
    /// </summary>
    internal struct ShipAvoidanceRollout
    {
        public float2 Position;
        public float2 Forward;
        public float Speed;
        public float YawRate;
        public float TravelLeft;
        private float2 _lineStart;
        private float2 _lineDirection;
        private float2 _heading;
        private bool _followsRoute;

        /// <summary>Rolls the route steering: a straight route from the ship through its aim point.</summary>
        public static ShipAvoidanceRollout FollowRoute(in ShipAvoidanceInput own)
        {
            ShipAvoidanceRollout rollout = Start(own);
            rollout._followsRoute = true;
            rollout._lineStart = own.Position;
            rollout._lineDirection = Direction(own.AimPoint - own.Position, own.Forward);
            return rollout;
        }

        /// <summary>Rolls a bend: steers to a fixed planar heading.</summary>
        public static ShipAvoidanceRollout Bend(in ShipAvoidanceInput own, float2 heading)
        {
            ShipAvoidanceRollout rollout = Start(own);
            rollout._heading = heading;
            return rollout;
        }

        public void Step(in ShipAvoidanceInput own, float deltaTime)
        {
            float lookahead = ShipRotationKinematics.PursuitLookahead(Speed, own.RotationSpeed);
            float2 aim;
            if (_followsRoute)
            {
                // Pure pursuit on a straight route: the aim slides one lookahead past the hull's projection.
                float along = math.dot(Position - _lineStart, _lineDirection);
                aim = _lineStart + _lineDirection * (along + lookahead) - Position;
            }
            else
            {
                aim = _heading * lookahead;
            }
            float aimDistance = math.max(math.length(aim), float.Epsilon);
            float remaining = ShipRotationKinematics.CommitTurn(SignedYaw(Forward, aim), YawRate);
            float bearing = math.abs(remaining);
            float yawRate = YawRate;
            float yawStep = ShipRotationKinematics.StepYawDegrees(remaining, ref yawRate, own.RotationSpeed,
                own.TurnAcceleration, deltaTime, out bool reachesTarget);
            YawRate = yawRate;
            Forward = reachesTarget ? aim / aimDistance : Rotate(Forward, yawStep);
            float arrivalLimit = math.sqrt(2f * own.Acceleration * math.max(0f, TravelLeft));
            float targetSpeed = math.min(math.min(own.RouteSpeed, arrivalLimit),
                ShipRotationKinematics.TurnSpeedLimit(own.RouteSpeed, own.RotationSpeed, aimDistance, bearing, 0f));
            Speed = ShipRotationKinematics.MoveTowards(Speed, targetSpeed, own.Acceleration * deltaTime);
            float travel = math.min(Speed * deltaTime, math.max(0f, TravelLeft));
            Position += Forward * travel;
            TravelLeft -= travel;
            if (TravelLeft <= 0f) Speed = 0f;
        }

        /// <summary>Signed yaw from <paramref name="forward"/> to <paramref name="target"/> in degrees, + right.</summary>
        public static float SignedYaw(float2 forward, float2 target) =>
            math.degrees(math.atan2(forward.y * target.x - forward.x * target.y, math.dot(forward, target)));

        /// <summary>Turns a planar direction by <paramref name="degrees"/>, + right (as Quaternion.AngleAxis on up).</summary>
        public static float2 Rotate(float2 direction, float degrees)
        {
            math.sincos(math.radians(degrees), out float sine, out float cosine);
            return new float2(direction.x * cosine + direction.y * sine, -direction.x * sine + direction.y * cosine);
        }

        public static float2 Direction(float2 vector, float2 fallback)
        {
            float length = math.length(vector);
            return length > float.Epsilon ? vector / length : fallback;
        }

        // Rule 7: route speed, not current speed. A hull slowed by its own bend read its route as free, dropped the
        // bend, sped up and bent again every snapshot (battle 2026-12-11 16:15).
        private static ShipAvoidanceRollout Start(in ShipAvoidanceInput own) => new ShipAvoidanceRollout
        {
            Position = own.Position, Forward = own.Forward, Speed = math.max(own.Speed, own.RouteSpeed),
            YawRate = own.YawRate, TravelLeft = own.TravelLeft
        };
    }
}
