using System;
using DG.Tweening;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Core;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.Ships
{
    internal sealed class ShipMovementTweenPlayer
    {
        private const float BANK_SMOOTH_TIME = 0.6f;
        // Longest single route step, in seconds: a long frame is followed in steps of at most this length.
        private const float MAX_FOLLOW_STEP = 0.05f;
        private const float ROUTE_HEADING_TOLERANCE = 1f;

        private readonly Transform _rootTransform;
        private readonly Transform _bodyTransform;
        private readonly LineRenderer _lineRenderer;
        private Sequence _translationSequence;
        private ShipRoute _route;
        private ShipRouteSpeedProfile _speedProfile;
        private Action _pathCompleted;

        private readonly Ease _hyperSpaceEase;
        // Step 5 experiment (2026-12-01): pure pursuit instead of exact arc tracking with stop-and-pivot.
        private readonly bool _usePursuit;
        private readonly ShipPursuitFollower _follower = new ShipPursuitFollower();
        private readonly Quaternion _bodyRestRotation;
        private Vector3 _lookDirection;
        private Vector3? _currentPathTangent;

        private float _routeDistance;
        private float _profileTime;
        private int _pieceIndex;
        private int _profilePhaseIndex;
        private int _nextTurnPiece;
        private float _routeSpeed;
        private float _pauseRampSpeed;
        private float _currentSpeed;
        private float _rotationSpeed;
        private float _turnAcceleration;
        private float _maximumBankAngle;
        private float _angularVelocity;
        private float _bankVelocity;

        private bool _isSelected;
        private bool _hasLookDirection;
        private bool _isTurningToRoute;
        private bool _isRecoveringHeading;
        private bool _isBraking;
        private bool _isReplicaRoute;
        private Vector3[] _displayedRoute = Array.Empty<Vector3>();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // Telemetry only: a turn of at least this many degrees is logged when it starts.
        private const float TURN_EVENT_DEGREES = 45f;
        // A side change with less than this left is steering noise, not a reversal (the pursuit follower corrects by
        // a few degrees every step: 89 of 134 logged route reversals in battle 2026-12-01 18:04 were under 5°).
        private const float REVERSAL_EVENT_DEGREES = 5f;
        private int _turnSide;
        private string _turnEvent;
#endif

        /// <summary>Telemetry only: the last in-place turn start or mid-turn reversal since the previous call, or null.</summary>
        public string TakeTurnEvent()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            string pending = _turnEvent;
            _turnEvent = null;
            return pending;
#else
            return null;
#endif
        }

        /// <summary>The route the line shows; empty when there is none.</summary>
        public Vector3[] DisplayedRoute => _displayedRoute;
        public event Action RouteDisplayChanged;

        public Vector3? CurrentPathTangent => _currentPathTangent;
        public bool IsBraking => _isBraking;
        public bool HasMomentum => _route != null && _currentSpeed > Mathf.Epsilon;
        public float CurrentSpeed => _currentSpeed;
        /// <summary>Holding speed 0 while turning onto the route (stop-and-rotate).</summary>
        public bool IsTurningToRoute => _isTurningToRoute;

        public ShipMovementTweenPlayer(
            Transform rootTransform,
            Transform bodyTransform,
            LineRenderer lineRenderer,
            Ease hyperSpaceEase,
            bool usePursuit = false)
        {
            _usePursuit = usePursuit;
            _rootTransform = rootTransform;
            _bodyTransform = bodyTransform;
            _lineRenderer = lineRenderer;
            _hyperSpaceEase = hyperSpaceEase;
            _bodyRestRotation = _bodyTransform.localRotation;
            ClearRoute();
        }

        public void SetRouteSpeed(float speed)
        {
            if (_routeSpeed == speed) return;
            if (speed <= 0f && _routeSpeed > 0f)
            {
                _pauseRampSpeed = _currentSpeed;
            }
            _routeSpeed = speed;
            if (_route != null && !_usePursuit) RebuildSpeedProfile();
        }

        public void BrakeForReplan()
        {
            _isBraking = true;
            if (_usePursuit && _route != null) _follower.Brake();
        }

        /// <summary>
        /// Pursuit mode: a new route keeps the hull's speed and turn, so there is no brake before it (the old player
        /// stopped and pivoted whenever a new route did not leave along the bow).
        /// </summary>
        public bool UsesPursuit => _usePursuit;

        public void SetSelected(bool isSelected, bool isMoving)
        {
            _isSelected = isSelected;
            _lineRenderer.enabled =
                isSelected && (isMoving || _isReplicaRoute) && _lineRenderer.positionCount > 1;
        }

        /// <summary>Online client: shows the host's route without moving the hull, which follows replication.</summary>
        public void ShowReplicaRoute(Vector3[] waypoints)
        {
            _isReplicaRoute = waypoints.Length > 1;
            if (_isReplicaRoute) DisplayRoute(waypoints);
            else ClearRoute();
        }

        public void PlayLookAt(
            Vector3 targetDirection,
            float rotationSpeed,
            float turnAcceleration,
            float maximumBankAngle)
        {
            targetDirection.y = 0f;
            if (targetDirection.sqrMagnitude <= Mathf.Epsilon)
            {
                return;
            }

            _lookDirection = targetDirection.normalized;
            _hasLookDirection = true;
            _rotationSpeed = rotationSpeed;
            _turnAcceleration = turnAcceleration;
            _maximumBankAngle = maximumBankAngle;
        }

        public void PlayHyperSpace(
            Vector3 destination,
            float duration,
            Action completed)
        {
            Vector3 lookDirection = destination - _rootTransform.position;
            if (lookDirection.sqrMagnitude > Mathf.Epsilon)
            {
                _rootTransform.rotation = Quaternion.LookRotation(
                    lookDirection,
                    Vector3.up);
            }

            StopPath();
            _hasLookDirection = false;
            _angularVelocity = 0f;
            _currentSpeed = 0f;
            _translationSequence.KillExt();
            _translationSequence = DOTween.Sequence();
            _translationSequence.Append(_rootTransform
                .DOMove(destination, duration)
                .SetEase(_hyperSpaceEase));
            if (completed != null)
            {
                _translationSequence.OnComplete(completed.Invoke);
            }
        }

        public void PlayPath(
            ShipNavigationPlan plan,
            float speed,
            float rotationSpeed,
            float turnAcceleration,
            float maximumBankAngle,
            Action completed)
        {
            _translationSequence.KillExt();
            _hasLookDirection = false;
            _route = plan.Route;
            _pathCompleted = completed;
            _routeDistance = 0f;
            _pieceIndex = 0;
            _routeSpeed = speed;
            _rotationSpeed = rotationSpeed;
            _turnAcceleration = turnAcceleration;
            _maximumBankAngle = maximumBankAngle;
            _isBraking = false;
            _isRecoveringHeading = false;
            if (_usePursuit)
            {
                _follower.SetPose(_rootTransform.position, _rootTransform.rotation, _currentSpeed, _angularVelocity);
                _follower.Follow(_route);
                _isTurningToRoute = _follower.IsPivoting;
                _currentPathTangent = null;
                DisplayRoute(plan.Trajectory);
                return;
            }
            _isTurningToRoute = Vector3.Angle(_rootTransform.forward,
                _route.InitialTangent) > ROUTE_HEADING_TOLERANCE;
            if (_isTurningToRoute)
            {
                // The hull turns in place before it moves, so it starts the route from rest.
                _currentSpeed = 0f;
            }
            RebuildSpeedProfile(plan.SpeedProfile);
            FindNextTurn();
            _currentPathTangent = null;
            DisplayRoute(plan.Trajectory);
        }

        public void StopPath()
        {
            _route = null;
            _speedProfile = null;
            _currentSpeed = 0f;
            _pathCompleted = null;
            _currentPathTangent = null;
            _isTurningToRoute = false;
            _isRecoveringHeading = false;
            _isBraking = false;
            _follower.Clear();
            ClearRoute();
        }

        public void Release()
        {
            StopPath();
            _hasLookDirection = false;
            _translationSequence.KillExt();
        }

        public void Tick(float deltaTime)
        {
            if (_route != null)
            {
                TickRoute(deltaTime);
            }
            else if (_hasLookDirection)
            {
                StepRotation(_lookDirection, deltaTime);
            }
            else
            {
                _angularVelocity = Mathf.MoveTowards(
                    _angularVelocity,
                    0f,
                    _turnAcceleration * deltaTime);
                SmoothBank(deltaTime);
            }
        }

        private void TickPursuit(float deltaTime)
        {
            // Speed changes ramp over SPEED_RAMP_TIME of the route speed; a speed cap of 0 (paused order) brakes at the
            // rate of the speed the ship had when the cap dropped.
            float rampSpeed = _routeSpeed > 0f ? _routeSpeed : _pauseRampSpeed;
            float acceleration = Mathf.Max(rampSpeed, Mathf.Epsilon) / ShipRouteSpeedProfile.SPEED_RAMP_TIME;
            // Long frames are split so the follower never jumps past a turn or the route's end in one step.
            for (float left = deltaTime; left > 0f && !_follower.IsComplete; left -= MAX_FOLLOW_STEP)
            {
                _follower.Step(Mathf.Min(left, MAX_FOLLOW_STEP), _routeSpeed, acceleration, _rotationSpeed,
                    _turnAcceleration);
            }
            NoteTurn(_follower.LastAim);
            _rootTransform.SetPositionAndRotation(_follower.Position, _follower.Rotation);
            _currentSpeed = _follower.Speed;
            _angularVelocity = _follower.YawRate;
            _currentPathTangent = _follower.RouteTangent;
            _isTurningToRoute = _follower.IsPivoting;
            SmoothBank(deltaTime);
            if (!_follower.IsComplete) return;
            if (_isBraking)
            {
                StopPath();
                return;
            }
            Action completed = _pathCompleted;
            StopPath();
            completed?.Invoke();
        }

        private void TickRoute(float deltaTime)
        {
            if (_usePursuit)
            {
                TickPursuit(deltaTime);
                return;
            }
            if (_isBraking && _currentSpeed <= Mathf.Epsilon)
            {
                StopPath();
                return;
            }
            if (_isTurningToRoute)
            {
                _route.EvaluateDistance(_routeDistance, ref _pieceIndex,
                    out Vector3 turnTangent, out _);
                StepRotation(turnTangent, deltaTime);
                if (Vector3.Angle(_rootTransform.forward, turnTangent) > 0.01f)
                    return;
                _isTurningToRoute = false;
                return;
            }

            bool recoveringHeading = _isRecoveringHeading;
            if (_isBraking || recoveringHeading)
            {
                float previousSpeed = _currentSpeed;
                _currentSpeed = Mathf.MoveTowards(_currentSpeed, 0f,
                    _speedProfile.Acceleration * deltaTime);
                _routeDistance = Mathf.Min(_route.Length,
                    _routeDistance + (previousSpeed + _currentSpeed) * 0.5f * deltaTime);
                if (_nextTurnPiece < _route.Pieces.Count &&
                    _routeDistance >= _route.GetPieceStartDistance(_nextTurnPiece))
                {
                    // If there is not enough stopping distance, stop at the checked corner.
                    // Never integrate onto its outgoing leg with residual speed or yaw.
                    _routeDistance = _route.GetPieceStartDistance(_nextTurnPiece);
                    _rootTransform.position = _route.Pieces[_nextTurnPiece].Start;
                    if (_isBraking)
                    {
                        StopPath();
                        return;
                    }
                    _currentSpeed = 0f;
                    _pieceIndex = _nextTurnPiece;
                    _isRecoveringHeading = false;
                    _isTurningToRoute = true;
                    RebuildSpeedProfile();
                    FindNextTurn();
                    return;
                }
            }
            else
            {
                _profileTime = Mathf.Min(_profileTime + deltaTime, _speedProfile.Duration);
                if (_nextTurnPiece < _route.Pieces.Count &&
                    _profileTime >= _speedProfile.GetPieceStartTime(_nextTurnPiece))
                {
                    _profileTime = _speedProfile.GetPieceStartTime(_nextTurnPiece);
                    _routeDistance = _route.GetPieceStartDistance(_nextTurnPiece);
                    _pieceIndex = _nextTurnPiece;
                    _currentSpeed = 0f;
                    _isTurningToRoute = true;
                    FindNextTurn();
                }
                else
                {
                    _speedProfile.EvaluateTime(_profileTime, ref _profilePhaseIndex,
                        out _routeDistance, out _currentSpeed);
                }
            }

            _rootTransform.position = _route.EvaluateDistance(_routeDistance,
                ref _pieceIndex, out Vector3 routeTangent, out float curvature);
            _currentPathTangent = routeTangent;
            if (!_isTurningToRoute)
            {
                // Only the turn rate decides whether the hull can stay on the curve. A lower
                // route speed cap brakes the ship through the profile while it stays locked on.
                if (recoveringHeading ||
                    _currentSpeed > _speedProfile.GetTurnSpeedLimit(_pieceIndex) + Mathf.Epsilon)
                {
                    // Keep recovery after crossing the turn limit; slowing down does not
                    // establish heading alignment. Brake to rest so even a tight arc can align.
                    StepRotation(routeTangent, deltaTime);
                    _isRecoveringHeading = Vector3.Angle(_rootTransform.forward,
                        routeTangent) > 0.01f;
                }
                else
                {
                    _rootTransform.rotation = Quaternion.LookRotation(routeTangent, Vector3.up);
                    _angularVelocity = _currentSpeed * curvature * Mathf.Rad2Deg;
                    SmoothBank(deltaTime);
                }
            }

            if (_isBraking)
            {
                if (_currentSpeed <= Mathf.Epsilon || _routeDistance >= _route.Length)
                    StopPath();
                return;
            }
            if (recoveringHeading)
            {
                if (!_isRecoveringHeading || _currentSpeed <= Mathf.Epsilon ||
                    _routeDistance >= _route.Length)
                {
                    if (_isRecoveringHeading)
                    {
                        _currentSpeed = 0f;
                        _isTurningToRoute = true;
                        _isRecoveringHeading = false;
                    }
                    RebuildSpeedProfile();
                }
                return;
            }
            if (_profileTime < _speedProfile.Duration) return;

            // A replan shorter than the stopping distance must stop at its validated endpoint;
            // carrying residual speed beyond it would leave the clearance-checked route.
            Action completed = _pathCompleted;
            StopPath();
            completed?.Invoke();
        }

        private void RebuildSpeedProfile(ShipRouteSpeedProfile planned = null)
        {
            _speedProfile = planned != null && planned.Matches(_route, _routeSpeed, _rotationSpeed,
                _currentSpeed, _routeDistance)
                ? planned
                : new ShipRouteSpeedProfile(_route, _routeSpeed, _rotationSpeed,
                    _currentSpeed, startDistance: _routeDistance);
            _profileTime = 0f;
            _profilePhaseIndex = 0;
        }

        private void FindNextTurn()
        {
            _nextTurnPiece = _pieceIndex + 1;
            while (_nextTurnPiece < _route.Pieces.Count &&
                   !_route.RequiresTurnAtPiece(_nextTurnPiece))
                _nextTurnPiece++;
        }

        // Telemetry only: which way the hull turns in place (+ right, - left) and every change of side mid-turn.
        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private void NoteTurn(Vector3 direction)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            float remaining = ShipRotationKinematics.GetRemainingYaw(_rootTransform.forward,
                PlanarGeometry.Flatten(direction), _angularVelocity);
            if (Mathf.Abs(remaining) < 1f)
            {
                _turnSide = 0;
                return;
            }
            int side = remaining > 0f ? 1 : -1;
            if (side == _turnSide) return;
            bool started = _turnSide == 0;
            _turnSide = side;
            if (started && Mathf.Abs(remaining) < TURN_EVENT_DEGREES) return;
            if (!started && Mathf.Abs(remaining) < REVERSAL_EVENT_DEGREES) return;
            _turnEvent = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "turn:{0} remaining={1:F0} yawRate={2:F1} mode={3}", started ? "start" : "reverse", remaining,
                _angularVelocity, _route != null ? "route" : "look");
#endif
        }

        private void StepRotation(Vector3 direction, float deltaTime)
        {
            NoteTurn(direction);
            _rootTransform.rotation = ShipRotationKinematics.StepYaw(
                _rootTransform.rotation,
                direction,
                ref _angularVelocity,
                _rotationSpeed,
                _turnAcceleration,
                deltaTime);
            SmoothBank(deltaTime);
        }

        private void SmoothBank(float deltaTime)
        {
            float bank = ShipRotationKinematics.CalculateBankFromYawRate(
                _angularVelocity,
                Mathf.Max(_rotationSpeed, Mathf.Epsilon),
                _maximumBankAngle);
            float currentBank = Mathf.DeltaAngle(
                _bodyRestRotation.eulerAngles.z,
                _bodyTransform.localEulerAngles.z);
            float smoothedBank = Mathf.SmoothDampAngle(
                currentBank,
                bank,
                ref _bankVelocity,
                BANK_SMOOTH_TIME,
                Mathf.Infinity,
                deltaTime);
            _bodyTransform.localRotation =
                _bodyRestRotation * Quaternion.Euler(0f, 0f, smoothedBank);
        }

        private void DisplayRoute(Vector3[] waypoints)
        {
            _lineRenderer.positionCount = waypoints.Length;
            for (int i = 0; i < waypoints.Length; i++)
            {
                _lineRenderer.SetPosition(i, waypoints[i]);
            }

            _lineRenderer.enabled = _isSelected && waypoints.Length > 1;
            _displayedRoute = waypoints;
            RouteDisplayChanged?.Invoke();
        }

        private void ClearRoute()
        {
            _currentPathTangent = null;
            _lineRenderer.positionCount = 0;
            _lineRenderer.enabled = false;
            _displayedRoute = Array.Empty<Vector3>();
            RouteDisplayChanged?.Invoke();
        }
    }
}
