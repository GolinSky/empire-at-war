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

        private readonly Transform _rootTransform;
        private readonly Transform _bodyTransform;
        private readonly LineRenderer _lineRenderer;
        private Sequence _translationSequence;
        private ShipRoute _route;
        private Action _pathCompleted;

        private readonly Ease _hyperSpaceEase;
        // Routes are followed by pure pursuit (user accepted 2026-12-04; the exact arc tracking with stop-and-pivot
        // was removed in W8-k).
        private readonly ShipPursuitFollower _follower = new ShipPursuitFollower();
        private readonly Quaternion _bodyRestRotation;
        private Vector3 _lookDirection;
        private Vector3? _currentPathTangent;

        private float _routeSpeed;
        private float _pauseRampSpeed;
        private float _currentSpeed;
        private float _rotationSpeed;
        private float _turnAcceleration;
        private float _maximumBankAngle;
        private float _angularVelocity;
        private float _bankVelocity;

        private bool _isSelected;
        private bool _isLineHidden;
        private bool _hasLookDirection;
        private bool _isTurningToRoute;
        private bool _isBraking;
        private bool _isReplicaRoute;
        private int _avoidanceRevision;
        // Speed plan along the current route (plan Ship_Speed_Planning_SIPP) and seconds flown since it arrived; null =
        // none. Dropped with every revision.
        private ShipSpeedProfile _speedPlan;
        private float _speedPlanTime;
        private Vector3[] _displayedRoute = Array.Empty<Vector3>();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // Telemetry only: a turn of at least this many degrees is logged when it starts.
        private const float TURN_EVENT_DEGREES = 45f;
        // A side change with less than this left is steering noise, not a reversal (the pursuit follower corrects by
        // a few degrees every step: 89 of 134 logged route reversals in battle 2026-12-01 18:04 were under 5°).
        private const float REVERSAL_EVENT_DEGREES = 5f;
        private int _turnSide;
        private string _turnEvent;
        private string _avoidanceEvent;
#endif

        /// <summary>Telemetry only: the last speed-plan slow-down or release since the previous call, or null.</summary>
        public string TakeAvoidanceEvent()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            string pending = _avoidanceEvent;
            _avoidanceEvent = null;
            return pending;
#else
            return null;
#endif
        }

        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private void NoteAvoidance(string avoidanceEvent)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _avoidanceEvent = avoidanceEvent;
#endif
        }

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

        private bool IsLineShown => _isSelected && !_isLineHidden;

        public Vector3? CurrentPathTangent => _currentPathTangent;
        public bool IsBraking => _isBraking;
        public bool HasMomentum => _route != null && _currentSpeed > Mathf.Epsilon;
        public float CurrentSpeed => _currentSpeed;
        /// <summary>Holding speed 0 while turning onto the route (stop-and-rotate).</summary>
        public bool IsTurningToRoute => _isTurningToRoute;
        public bool HasRoute => _route != null;
        public float RouteSpeed => _routeSpeed;
        public float AngularVelocity => _angularVelocity;
        /// <summary>
        /// Units per second squared: speed changes ramp over SPEED_RAMP_TIME of the route speed; a speed cap of 0
        /// (paused order) brakes at the rate of the speed the ship had when the cap dropped.
        /// </summary>
        public float RouteAcceleration =>
            Mathf.Max(_routeSpeed > 0f ? _routeSpeed : _pauseRampSpeed, Mathf.Epsilon) /
            ShipRouteSpeedProfile.SPEED_RAMP_TIME;
        /// <summary>Changes on every new route, stop and brake: an avoidance result read before is dropped.</summary>
        public int AvoidanceRevision => _avoidanceRevision;
        public Vector3 RouteAim => _follower.Carrot;
        public Vector3 RouteEnd => _follower.RouteEnd;
        public bool IsOnLastStretch => _follower.IsOnLastStretch;
        /// <summary>The route flown now; null without one.</summary>
        public ShipRoute ActiveRoute => _route;
        /// <summary>Route distance covered.</summary>
        public float RouteDistance => _follower.RouteDistance;

        /// <summary>
        /// Rule 5: the planned speed now, plus closing the gap to the planned distance over one speed ramp; +infinity
        /// without a plan. Heading is never touched: the ship keeps its route.
        /// </summary>
        private float PlannedSpeedCap
        {
            get
            {
                if (_speedPlan == null) return float.PositiveInfinity;
                _speedPlan.Evaluate(_speedPlanTime, out float distance, out float speed);
                float gap = distance - _follower.RouteDistance;
                return Mathf.Max(0f, speed + gap / ShipRouteSpeedProfile.SPEED_RAMP_TIME);
            }
        }

        /// <summary>
        /// Speed-planning result (plan Ship_Speed_Planning_SIPP): flies <paramref name="plan"/> (times from now) along the
        /// current route; null drops it. Ignored for an older <paramref name="revision"/> or without a route.
        /// </summary>
        public void SetSpeedPlan(int revision, ShipSpeedProfile plan)
        {
            if (revision != _avoidanceRevision || _route == null) return;
            string before = PlanEvent(_speedPlan);
            _speedPlan = plan;
            _speedPlanTime = 0f;
            string after = PlanEvent(plan);
            if (after != before) NoteAvoidance(after);
        }

        private static string PlanEvent(ShipSpeedProfile plan) =>
            plan == null ? "avoid:clear" : plan.IsHold ? "avoid:hold" : "avoid:planned";

        /// <summary>
        /// Side lane (plan Ship_Speed_Planning_SIPP, P4): flies <paramref name="lane"/> instead of the current route,
        /// keeping the order, its speed and its completion. Returns the new revision; -1 when refused (older revision,
        /// no route, braking or pivoting).
        /// </summary>
        public int FlyLane(int revision, ShipRoute lane)
        {
            if (revision != _avoidanceRevision || _route == null || _isBraking || _follower.IsPivoting) return -1;
            _route = lane;
            _avoidanceRevision++;
            _speedPlan = null;
            _follower.SetPose(_rootTransform.position, _rootTransform.rotation, _currentSpeed, _angularVelocity);
            _follower.Follow(_route);
            _isTurningToRoute = _follower.IsPivoting;
            _currentPathTangent = null;
            DisplayRoute(lane.Samples);
            NoteAvoidance("avoid:lane");
            return _avoidanceRevision;
        }

        public ShipMovementTweenPlayer(
            Transform rootTransform,
            Transform bodyTransform,
            LineRenderer lineRenderer,
            Ease hyperSpaceEase)
        {
            _rootTransform = rootTransform;
            _bodyTransform = bodyTransform;
            _lineRenderer = lineRenderer;
            _hyperSpaceEase = hyperSpaceEase;
            _bodyRestRotation = _bodyTransform.localRotation;
            ClearRoute();
        }

        public void SetRouteSpeed(float speed)
        {
            if (speed <= 0f && _routeSpeed > 0f)
            {
                _pauseRampSpeed = _currentSpeed;
            }
            _routeSpeed = speed;
        }

        public void BrakeForReplan()
        {
            _isBraking = true;
            _avoidanceRevision++;
            _speedPlan = null;
            if (_route != null)
            {
                _follower.Brake();
            }
        }

        /// <summary>
        /// Pursuit mode: a new route keeps the hull's speed and turn, so there is no brake before it (the old player
        /// stopped and pivoted whenever a new route did not leave along the bow).
        /// </summary>
        public void SetSelected(bool isSelected, bool isMoving)
        {
            _isSelected = isSelected;
            _lineRenderer.enabled =
                IsLineShown && (isMoving || _isReplicaRoute) && _lineRenderer.positionCount > 1;
        }

        /// <summary>Hides the route line whatever the selection, e.g. while the cinema camera runs.</summary>
        public void SetLineHidden(bool isHidden, bool isMoving)
        {
            _isLineHidden = isHidden;
            SetSelected(_isSelected, isMoving);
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
            _routeSpeed = speed;
            _rotationSpeed = rotationSpeed;
            _turnAcceleration = turnAcceleration;
            _maximumBankAngle = maximumBankAngle;
            _isBraking = false;
            _avoidanceRevision++;
            _speedPlan = null;
            // A new route keeps the hull's speed and turn: no brake and pivot before it.
            _follower.SetPose(_rootTransform.position, _rootTransform.rotation, _currentSpeed, _angularVelocity);
            _follower.Follow(_route);
            _isTurningToRoute = _follower.IsPivoting;
            _currentPathTangent = null;
            DisplayRoute(plan.Trajectory);
        }

        public void StopPath()
        {
            _route = null;
            _avoidanceRevision++;
            _speedPlan = null;
            _currentSpeed = 0f;
            _pathCompleted = null;
            _currentPathTangent = null;
            _isTurningToRoute = false;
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

        private void TickRoute(float deltaTime)
        {
            // Speed changes ramp over SPEED_RAMP_TIME of the route speed; a speed cap of 0 (paused order) brakes at the
            // rate of the speed the ship had when the cap dropped.
            float acceleration = RouteAcceleration;
            // Long frames are split so the follower never jumps past a turn or the route's end in one step.
            for (float left = deltaTime; left > 0f && !_follower.IsComplete; left -= MAX_FOLLOW_STEP)
            {
                float step = Mathf.Min(left, MAX_FOLLOW_STEP);
                // Speed plan (rule 5): the planned speed caps the route speed; the heading stays the route's.
                float maxSpeed = Mathf.Min(_routeSpeed, PlannedSpeedCap);
                _follower.Step(step, maxSpeed, acceleration, _rotationSpeed, _turnAcceleration);
                _speedPlanTime += step;
            }
            NoteTurn(_follower.LastAim);
            _rootTransform.SetPositionAndRotation(_follower.Position, _follower.Rotation);
            _currentSpeed = _follower.Speed;
            _angularVelocity = _follower.YawRate;
            _currentPathTangent = _follower.RouteTangent;
            _isTurningToRoute = _follower.IsPivoting;
            SmoothBank(deltaTime);
            if (!_follower.IsComplete)
            {
                return;
            }
            if (_isBraking)
            {
                StopPath();
                return;
            }
            Action completed = _pathCompleted;
            StopPath();
            completed?.Invoke();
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

            _lineRenderer.enabled = IsLineShown && waypoints.Length > 1;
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
