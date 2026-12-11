using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Core;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.Ships
{
    /// <summary>
    /// Pure pursuit route follower (Reynolds path following + arrival): each step the hull turns toward a carrot a
    /// little ahead on the route and sets its speed from the turn it needs and the distance left. A new route keeps
    /// the current speed and yaw rate, so a re-order mid-turn never brakes the ship or reverses its turn. A ship at rest
    /// facing away from its route turns in place first; a ship under way turns forward through a U-turn instead.
    /// Plain C#: the same inputs and time steps give the same poses (tests, replays).
    /// </summary>
    internal sealed class ShipPursuitFollower
    {
        // Carrot distance: ShipRotationKinematics.PursuitLookahead (shared with the avoidance rollout).
        // A ship this slow with its route this far off the bow turns in place before it moves.
        internal const float PIVOT_SPEED = 0.5f;
        internal const float PIVOT_START_DEGREES = 60f;
        // A pivot ends once the carrot is this close to the bow.
        internal const float PIVOT_END_DEGREES = 2f;
        // Within this distance of the route's end with no speed left, the hull settles exactly on it.
        internal const float SNAP_DISTANCE = 2f;
        // Progress search: the projection looks this far past the current progress, in steps of the given count.
        private const int PROGRESS_SAMPLES = 24;

        private ShipRoute _route;
        private int _pieceIndex;
        private int _carrotPieceIndex;
        private float _routeDistance;
        private bool _isPivoting;
        // Braking to turn back in place: kept until the hull is slow enough to pivot, or the turn back half-made
        // re-accelerated it into a loop around the goal.
        private bool _isBrakingToTurnBack;
        // Past the end: kept until the route finishes, so the hull stops there instead of flickering between stopping
        // and turning back as its speed (and with it the "near the end" radius) drops (battle 2026-12-05 13:24: 716
        // 180° turn-backs within 300 of the goal).
        private bool _isStoppingPastEnd;
        private bool _isBraking;
        // Avoidance bend (plan Ship_Height_Avoidance, A1): a planar heading flown instead of the carrot until it is
        // dropped (new route, brake, pivot, last lookahead or the next avoidance result).
        private Vector3 _bendHeading;

        public Vector3 Position { get; private set; }
        public Quaternion Rotation { get; private set; }
        public float Speed { get; private set; }
        /// <summary>Degrees per second, + right.</summary>
        public float YawRate { get; private set; }
        public float RouteDistance => _routeDistance;
        public bool HasRoute => _route != null;
        public bool IsComplete { get; private set; }
        public bool IsPivoting => _isPivoting;
        public bool IsBraking => _isBraking;
        public Vector3 RouteTangent { get; private set; }
        /// <summary>Where the hull steered on the last step (telemetry).</summary>
        public Vector3 LastAim { get; private set; }
        /// <summary>The route point the route steering aims at (the end on the last stretch).</summary>
        public Vector3 Carrot { get; private set; }
        public Vector3 RouteEnd
        {
            get
            {
                int piece = _route.Pieces.Count - 1;
                return _route.EvaluateDistance(_route.Length, ref piece, out _, out _);
            }
        }
        public float RemainingDistance => _route.Length - _routeDistance;
        /// <summary>Within one lookahead of the route's end: arrival, never bent.</summary>
        public bool IsOnLastStretch { get; private set; }
        public bool HasBend { get; private set; }

        /// <summary>Flies the planar <paramref name="heading"/> instead of the route steering until it is dropped.</summary>
        /// <summary>
        /// Under way on a route: a hull slow enough to turn in place never bends, or the bend turned it in place and
        /// the next result turned it back (ships spun on the spot, battle 2026-12-11 16:15).
        /// </summary>
        public bool CanBend => _route != null && !IsComplete && !_isPivoting && !_isBraking && Speed > PIVOT_SPEED;

        public void SetBend(Vector3 heading)
        {
            if (!CanBend) return;
            _bendHeading = PlanarGeometry.Flatten(heading).normalized;
            HasBend = true;
        }

        public void ClearBend() => HasBend = false;

        public void SetPose(Vector3 position, Quaternion rotation, float speed, float yawRate)
        {
            Position = position;
            Rotation = rotation;
            Speed = Mathf.Max(0f, speed);
            YawRate = yawRate;
        }

        /// <summary>Starts a route from the current pose, keeping speed and yaw rate.</summary>
        public void Follow(ShipRoute route)
        {
            _route = route;
            _pieceIndex = 0;
            _carrotPieceIndex = 0;
            _routeDistance = 0f;
            _isBraking = false;
            _isBrakingToTurnBack = false;
            _isStoppingPastEnd = false;
            IsComplete = false;
            HasBend = false;
            IsOnLastStretch = false;
            _route.EvaluateDistance(0f, ref _pieceIndex, out Vector3 tangent, out _);
            RouteTangent = tangent;
            // Until the first step knows the turn rate: the lookahead without its turning-radius floor.
            float lookahead = Mathf.Max(ShipRotationKinematics.MIN_LOOKAHEAD,
                Speed * ShipRotationKinematics.LOOKAHEAD_SECONDS);
            int carrotPiece = 0;
            Carrot = _route.EvaluateDistance(lookahead, ref carrotPiece, out _, out _);
            _isPivoting = Speed <= PIVOT_SPEED &&
                Vector3.Angle(Forward, PlanarGeometry.Flatten(tangent)) > PIVOT_START_DEGREES;
        }

        /// <summary>Slows to a stop on the current heading; the route then counts as finished.</summary>
        public void Brake()
        {
            _isBraking = true;
            HasBend = false;
        }

        public void Clear()
        {
            _route = null;
            _isBraking = false;
            HasBend = false;
            _isPivoting = false;
            _isStoppingPastEnd = false;
            IsComplete = false;
        }

        private Vector3 Forward => PlanarGeometry.Flatten(Rotation * Vector3.forward).normalized;

        /// <param name="maxSpeed">Route speed (group pace and speed cap applied).</param>
        /// <param name="acceleration">Units per second squared, both ways.</param>
        /// <param name="rotationSpeed">Degrees per second.</param>
        /// <param name="turnAcceleration">Degrees per second squared.</param>
        public void Step(float deltaTime, float maxSpeed, float acceleration, float rotationSpeed,
            float turnAcceleration)
        {
            if (_route == null || IsComplete || deltaTime <= 0f) return;
            float yawRate = YawRate;
            if (_isBraking)
            {
                LastAim = Forward;
                Speed = Mathf.MoveTowards(Speed, 0f, acceleration * deltaTime);
                Rotation = ShipRotationKinematics.StepYaw(Rotation, Forward, ref yawRate, rotationSpeed,
                    turnAcceleration, deltaTime);
                YawRate = yawRate;
                Advance(deltaTime);
                if (Speed <= 0f) IsComplete = true;
                return;
            }

            float turnRadius = Speed / Mathf.Max(rotationSpeed * Mathf.Deg2Rad, Mathf.Epsilon);
            float lookahead = ShipRotationKinematics.PursuitLookahead(Speed, rotationSpeed);
            UpdateProgress(lookahead);
            Vector3 end = _route.EvaluateDistance(_route.Length, ref _carrotPieceIndex, out _, out _);
            Vector3 carrot = _route.EvaluateDistance(_routeDistance + lookahead, ref _carrotPieceIndex,
                out _, out float carrotCurvature);
            Vector3 toEnd = PlanarGeometry.Flatten(end - Position);
            float endDistance = toEnd.magnitude;
            bool isLastStretch = _route.Length - _routeDistance <= lookahead;
            Carrot = isLastStretch ? end : carrot;
            IsOnLastStretch = isLastStretch;
            // The arrival is never bent (avoidance rule 6), nor a hull slow enough to turn in place.
            HasBend &= !isLastStretch && Speed > PIVOT_SPEED;
            Vector3 aim = HasBend
                ? _bendHeading * lookahead
                : PlanarGeometry.Flatten(isLastStretch ? toEnd : carrot - Position);
            // Past the end with the end behind the bow: stop here rather than loop back to it. Only once progress reached
            // the end: a route that starts with its end behind the ship has not been passed (battle 2026-12-01 20:00:
            // an Acclamator flickered between stopping and turning on a goal 47 behind it).
            // Only near the end: a hull that overshot wide (slow yaw) turns back to it instead of stopping 70 short.
            // "Near" uses the turning radius at route speed, not the braking speed, and holds once reached.
            float routeTurnRadius = Mathf.Max(maxSpeed, Speed) / Mathf.Max(rotationSpeed * Mathf.Deg2Rad, Mathf.Epsilon);
            _isStoppingPastEnd |= isLastStretch && Vector3.Dot(aim, Forward) < 0f &&
                _routeDistance >= _route.Length - SNAP_DISTANCE &&
                endDistance <= 2f * routeTurnRadius + SNAP_DISTANCE;
            bool isPastEnd = _isStoppingPastEnd;
            if (isPastEnd)
            {
                aim = Forward;
                _isBrakingToTurnBack = false;
            }
            LastAim = aim;
            float bearing = aim.sqrMagnitude > Mathf.Epsilon
                ? Mathf.Abs(ShipRotationKinematics.GetRemainingYaw(Forward, aim, yawRate))
                : 0f;

            if (_isPivoting)
            {
                Speed = Mathf.MoveTowards(Speed, 0f, acceleration * deltaTime);
                Rotation = ShipRotationKinematics.StepYaw(Rotation, aim, ref yawRate, rotationSpeed,
                    turnAcceleration, deltaTime);
                YawRate = yawRate;
                _isPivoting = bearing > PIVOT_END_DEGREES || Mathf.Abs(YawRate) > turnAcceleration * deltaTime;
                Advance(deltaTime);
                return;
            }

            // Nearly stopped with the route far off the bow: turn in place rather than crawl around a circle.
            if (Speed <= PIVOT_SPEED && (bearing > PIVOT_START_DEGREES || _isBrakingToTurnBack) && !isPastEnd)
            {
                _isBrakingToTurnBack = false;
                _isPivoting = bearing > PIVOT_END_DEGREES;
                // A pivoting ship never yields (avoidance rule 1).
                HasBend &= !_isPivoting;
                if (_isPivoting) return;
            }
            Rotation = ShipRotationKinematics.StepYaw(Rotation, aim, ref yawRate, rotationSpeed, turnAcceleration,
                deltaTime);
            YawRate = yawRate;
            // The end lies behind and inside the turning circle: a forward U-turn would loop around it. Brake and turn in
            // place instead (the pivot starts once the speed is down).
            _isBrakingToTurnBack |= bearing > 90f && endDistance < 2f * turnRadius;
            float targetSpeed = isPastEnd || _isBrakingToTurnBack ? 0f : TargetSpeed(maxSpeed, acceleration, rotationSpeed,
                Mathf.Max(aim.magnitude, Mathf.Epsilon), bearing, carrotCurvature, endDistance);
            Speed = Mathf.MoveTowards(Speed, targetSpeed, acceleration * deltaTime);
            Advance(deltaTime);

            Vector3 left = PlanarGeometry.Flatten(end - Position);
            // Done only at the end or once past it: a speed cap of 0 pauses the order mid-route, it does not finish it.
            if (Speed > 0f || _isBrakingToTurnBack || (!isPastEnd && left.magnitude > SNAP_DISTANCE))
            {
                return;
            }
            if (left.magnitude <= SNAP_DISTANCE) Position = end;
            YawRate = 0f;
            IsComplete = true;
        }

        // Fastest speed that still makes the turn to the aim point and the route's bend there, and stops at the end.
        // No crawl floor: a slow-turning hull must be slow enough for its turn, or it overshoots and circles.
        private static float TargetSpeed(float maxSpeed, float acceleration, float rotationSpeed, float aimDistance,
            float bearing, float routeCurvature, float endDistance)
        {
            float turnLimit = ShipRotationKinematics.TurnSpeedLimit(maxSpeed, rotationSpeed, aimDistance, bearing,
                routeCurvature);
            float arrivalLimit = Mathf.Sqrt(2f * acceleration * Mathf.Max(0f, endDistance - SNAP_DISTANCE * 0.5f));
            return Mathf.Min(maxSpeed, arrivalLimit, turnLimit);
        }

        private void Advance(float deltaTime)
        {
            Vector3 step = Forward * (Speed * deltaTime);
            Position += step;
        }

        // Progress is the nearest route point ahead of the last one, within one lookahead: monotonic, so a hull that
        // drifts off a loop never skips back to an earlier lap.
        private void UpdateProgress(float lookahead)
        {
            float bestDistance = _routeDistance;
            int piece = _pieceIndex;
            float best = PlanarGeometry.DistanceSquared(Position,
                _route.EvaluateDistance(_routeDistance, ref piece, out _, out _));
            float window = lookahead + Speed;
            for (int i = 1; i <= PROGRESS_SAMPLES; i++)
            {
                float candidate = Mathf.Min(_route.Length, _routeDistance + window * i / PROGRESS_SAMPLES);
                float squared = PlanarGeometry.DistanceSquared(Position,
                    _route.EvaluateDistance(candidate, ref piece, out _, out _));
                if (squared >= best) continue;
                best = squared;
                bestDistance = candidate;
            }
            _routeDistance = bestDistance;
            Vector3 point = _route.EvaluateDistance(_routeDistance, ref _pieceIndex, out Vector3 tangent, out _);
            RouteTangent = tangent;
            // The route carries the navigation height; the follower only steers in the plane.
            Position = new Vector3(Position.x, point.y, Position.z);
        }
    }
}
