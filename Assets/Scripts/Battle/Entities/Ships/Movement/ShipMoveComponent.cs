using System;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Vision;
using DG.Tweening;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Unity.Profiling;
#endif
using UnityEngine;
using EmpireAtWar.Core;
using VContainer;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Platform.Camera.Cinematic;
using NumericsVector3 = System.Numerics.Vector3;

namespace EmpireAtWar.Battle.Entities.Ships
{
    public class ShipMoveComponent : MonoComponent<ShipMoveModel>, IShipMoveComponent,
        IShipSpacingAgent, IShipAvoidanceAgent, IShipPlanRequester, IShipMovementDiagnostics, IShipRouteReplicaFacade, IShipSpeedFacade, IInitializable, ITickable, ILateDisposable
    {
        public const float MINIMUM_NAVIGATION_RADIUS = 1f;
        private const float HEIGHT_TOLERANCE = 0.5f;
        // Solving the firing turn reads every hardpoint transform. A stationary ship keeps its solved facing
        // until the bearing to the target swings this far or the solve ages out (lost hardpoints change the arcs).
        private const float FACING_RESOLVE_ANGLE = 2f;
        private const float FACING_RESOLVE_INTERVAL = 1f;
        private const float FACING_RESOLVE_JITTER = 0.2f;
        // A solved facing more than this far off the target would show it the stern: the ship faces it bow-on instead.
        // Decided when the facing is solved and kept until the solve is this many degrees past the limit the other
        // way. Checked every frame without it, a broadside (~90° off) flipped to bow-on and back as the target drifted
        // (battle 2026-12-01: an MC50 swung +90° → -122° → +138° within 0.12 s).
        private const float STERN_FACING_DEGREES = 100f;
        private const float STERN_FACING_HYSTERESIS_DEGREES = 20f;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private static readonly ProfilerMarker<int, int, int> _facingTrigger =
            new ProfilerMarker<int, int, int>("Battle.Ship.FacingSolve.Trigger", "Ship type", "Target class", "Reason");
        // Telemetry only: a solve that moves the solved facing by at least this many degrees is logged.
        private const float FACING_EVENT_DEGREES = 10f;
        private const string NO_ANGLE = "none";
        // Index = solve reason: first solve, new target, solve aged out, bearing to the target moved.
        private static readonly string[] _facingReasons = { "first", "newTarget", "aged", "bearing" };
#endif
        // A ship chasing a moving target re-plans its course at most this often; new orders plan at once.
        private const float REPATH_INTERVAL = 0.5f;
        // An arrival correction whose route is this many times longer than the hop is a turning loop; the
        // ship stays where it arrived instead.
        private const float ARRIVAL_CORRECTION_MAX_ROUTE_FACTOR = 2f;
        // A settle hop whose planner moved the goal by more than this share of the hull radius is refused.
        private const float SETTLE_GOAL_TOLERANCE_FACTOR = 0.25f;
        // A moved settle goal is still taken when it stays this many hull radii from the asked spot, ahead of the beam
        // and in gun reach. Refusing every moved goal left packed AI siege lines stacked hull on hull: a refused hop is
        // never retried while nothing changes (battle 2026-12-01: 50/50 refusals had a moved goal; a pair overlapped
        // 165 s).
        private const float SETTLE_SUBSTITUTE_RADII = 2f;
        // Telemetry only: why a settle hop was refused (settle:refused reason=...). reach = the hop leaves gun reach
        // of the hold target; noRoute = the planner found no route; goalMoved = the planner moved the goal to a spot
        // the hop may not take; loop = the route is a turning loop around the spot.
        private const string SETTLE_REFUSED_REACH = "reach";
        private const string SETTLE_REFUSED_NO_ROUTE = "noRoute";
        private const string SETTLE_REFUSED_GOAL_MOVED = "goalMoved";
        private const string SETTLE_REFUSED_LOOP = "loop";

        private IMapModelObserver _mapModel;
        private ISpawnFacing _stationFacingService;
        private IShipNavigationService _shipNavigationService;
        private IShipSpawnClearance _shipSpawnClearance;
        private IVisionService _visionService;
        private IRadarModelObserver _radarModel;
        private IWeaponFacing _weaponFacing;
        private ShipFacingSolveScheduler _facingScheduler;
        private BattleClock _clock;
        private ICinematicCameraModelObserver _cinematic;

        [SerializeField] private LineRenderer lineRenderer;
        [SerializeField] private Transform bodyTransform;
        [SerializeField] private TrailRenderer[] enginePlumes = Array.Empty<TrailRenderer>();
        private CombatModifiers _modifiers;
        private ShipMovementTweenPlayer _motion;
        private ShipEnginePlumes _enginePlumes;

        [SerializeField] private Ease hyperSpaceEase;
        private Vector3 _startPosition;
        private PlayerId _owner;
        private ShipType _shipType;
        private ShipSpawnPose _spawnPose;

        [SerializeField] private bool logNavigationDecisions;
        private bool _isNavigationRegistered;
        private bool _isReleased;
        private bool _hasSolvedFacing;
        // Orders wait in the navigation service's per-frame plan budget; the newest destination is planned.
        private bool _hasQueuedPlan;
        private bool _isInPlanQueue;
        private bool _queuedPreserveCourse;
        private Vector3 _queuedDestination;
        private Vector3? _failedDestination;
        private bool _hasArrivalCorrection;
        // The queued plan only nudges an arrived ship off a blocked spot.
        private bool _isArrivalCorrectionPlan;
        private float _lastPlanTime = float.NegativeInfinity;
        private Vector3 _solvedFacing;
        private bool _isBowOnFacing;
        private Vector3 _solvedBearing;
        private long _solvedTargetId;
        private float _solvedFacingTime;
        private float _facingResolveInterval;
        private Action _refreshFacing;
        private IEntity _pendingFacingTarget;
        private int _facingRequestFrame = -1;
        private int _facingRefreshReason;
        private bool _facingQueued;
        private IEntity _combatHoldTarget;
        private Transform _combatHoldTransform;
        private bool _isSettling;
        // Frame of the last fresh move order (0 = none): one group order shares it (speed planning, R1).
        private int _orderStamp;
        private bool _isAnchored;
        private bool _isAnchorBraking;
        private int _spacingRevision;
        private bool _wasMoving;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private string _settleEvent;
        private string _planEvent;
        private string _facingEvent;
#endif

        public int SpacingRevision => _spacingRevision;
        public bool CanSettle => _combatHoldTarget != null && !_combatHoldTarget.Status.IsDestroyed &&
            !_isReleased && _isNavigationRegistered && !IgnoresMapObstacles &&
            !_modifiers.IsIonDisabled && !_modifiers.IsAnchored && NavigationSpeed > 0f && !IsMoving && !_motion.IsBraking;
        public Vector3 SpacingTargetPosition => _combatHoldTarget == null ? Vector3.zero : _combatHoldTransform.position;
        public Vector3 SpacingForward => transform.forward;
        public Vector3 Forward => transform.forward;

        public string MovementDiagnostics
        {
            get
            {
                // The order runner records its first sample before this component's Initialize builds the motion.
                if (_motion == null) return "uninitialized";
                Vector3 destination = Model.Destination.ToUnity();
                return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "{0};{1};{2};{3};{4};{5};{6:F1};{7:F1};{8:F1}", Model.Phase, _hasQueuedPlan ? 1 : 0,
                    _isInPlanQueue ? 1 : 0, _motion.IsBraking ? 1 : 0, _isSettling ? 1 : 0,
                    _failedDestination.HasValue ? 1 : 0, destination.x, destination.z, _motion.CurrentSpeed);
            }
        }

        public string TakeSettleEvent()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            string pending = _settleEvent;
            _settleEvent = null;
            return pending;
#else
            return null;
#endif
        }

        public string TakePlanEvent()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            string pending = _planEvent;
            _planEvent = null;
            return pending;
#else
            return null;
#endif
        }

        public string TakeTurnEvent() => _motion?.TakeTurnEvent();

        public string TakeAvoidanceEvent() => _motion?.TakeAvoidanceEvent();

        public bool TryGetAvoidanceState(out ShipAvoidanceState state)
        {
            if (!_isNavigationRegistered || Model.Phase == MovementPhase.Arriving)
            {
                state = default;
                return false;
            }
            bool hasRoute = _motion.HasRoute;
            bool isStill = _modifiers.IsIonDisabled;
            float speed = isStill ? 0f : _motion.CurrentSpeed;
            // Standing, anchored, disabled, pivoting or braking ships do not plan: others plan around their pose. A ship
            // its plan holds at speed 0 still flies: it keeps planning (plan Ship_Speed_Planning_SIPP, rule 5).
            bool isFlying = hasRoute && !isStill && !_motion.IsBraking && !_motion.IsTurningToRoute &&
                !_modifiers.IsAnchored;
            state = new ShipAvoidanceState(_motion.AvoidanceRevision, isFlying, transform.forward, speed,
                _motion.RouteSpeed, _motion.RouteAcceleration, _motion.ActiveRoute, hasRoute ? _motion.RouteDistance : 0f);
            return true;
        }

        public void SetSpeedPlan(int revision, ShipSpeedProfile profile) => _motion.SetSpeedPlan(revision, profile);

        public int FlySideLane(int revision, ShipRoute lane) => _motion.FlyLane(revision, lane);

        public float HullHalfLength => Model.HullHalfLength;
        public float HullHalfWidth => Model.HullHalfWidth;

        public string TakeFacingEvent()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            string pending = _facingEvent;
            _facingEvent = null;
            return pending;
#else
            return null;
#endif
        }

        public event Action<Vector3> DestinationChanged;

        public event Action<Vector3> LookingAt;

        public event Action HyperSpaceCompleted;

        public event Action<bool> MovingChanged;

        public event Action<Vector3[]> RouteChanged;

        public Vector3[] Route => _motion.DisplayedRoute;

        public Vector3 NavigationPosition => transform.position;
        public float NavigationHeight => Model.Height;
        public ShipHullSpan NavigationHullSpan =>
            new ShipHullSpan(Model.Height + Model.HullBottom, Model.Height + Model.HullTop);
        public float NavigationRadius => Mathf.Max(Model.NavigationRadius, MINIMUM_NAVIGATION_RADIUS);
        public float NavigationSpeed => Model.Speed;
        // Arriving, ion-disabled or anchored ships are not moving and must not stop the group.
        public float PaceSpeed => Model.Phase == MovementPhase.Arriving || _modifiers.IsIonDisabled ||
            _modifiers.IsAnchored ? float.PositiveInfinity : Model.BaseSpeed;
        public float UndamagedPaceSpeed => Model.UndamagedSpeed;
        public bool IsAnchored => _modifiers.IsAnchored;
        public bool IsArriving => Model.Phase == MovementPhase.Arriving;
        public float CurrentSpeed => _motion.CurrentSpeed;
        public float NavigationCurrentSpeed => _motion.CurrentSpeed;
        public float NavigationRotationSpeed => Model.RotationSpeed;
        public bool IgnoresMapObstacles => Model.IgnoresMapObstacles;
        public Vector3 CurrentPosition => transform.position;
        public ShipSpeedSample SpeedSample => new ShipSpeedSample(Model.DataSpeed, Model.EngineCoefficient,
            _modifiers.SpeedMultiplier, Model.SpeedCap, _motion.CurrentSpeed,
            Model.Phase == MovementPhase.Moving, _motion.IsTurningToRoute, _modifiers.IsIonDisabled, _modifiers.IsAnchored);
        // A ship waiting for its plan counts as moving, so a move order does not complete before it starts.
        public bool IsMoving => (_isNavigationRegistered && Model.Phase == MovementPhase.Arriving) ||
                                Model.IsMoving || _hasQueuedPlan;

        [Inject]
        private void Construct(IMapModelObserver mapModel,
            ISpawnFacing stationFacingService, IShipNavigationService shipNavigationService,
            IShipSpawnClearance shipSpawnClearance, IVisionService visionService,
            IRadarModelObserver radarModel,
            IWeaponFacing weaponFacing,
            ShipMoveModel model, CombatModifiers modifiers, ShipType shipType, Vector3 startPosition,
            PlayerId owner, ShipSpawnPose spawnPose, long entityId, ShipFacingSolveScheduler facingScheduler,
            BattleClock clock, ICinematicCameraModelObserver cinematic)
        {
            _spawnPose = spawnPose;
            _clock = clock;
            _cinematic = cinematic;
            _weaponFacing = weaponFacing;
            _facingScheduler = facingScheduler;
            _refreshFacing = RefreshFacing;
            SetModel(model);
            _modifiers = modifiers;
            startPosition.y = Model.Height;
            _startPosition = startPosition;
            _owner = owner;
            _shipType = shipType;
            uint phase = unchecked((uint)entityId * 2654435761u) >> 8;
            _facingResolveInterval = FACING_RESOLVE_INTERVAL +
                ((phase / 16777215f) * 2f - 1f) * FACING_RESOLVE_JITTER;
            _mapModel = mapModel;
            _stationFacingService = stationFacingService;
            _shipNavigationService = shipNavigationService;
            _shipSpawnClearance = shipSpawnClearance;
            _visionService = visionService;
            _radarModel = radarModel;
        }

        public void Initialize()
        {
            _isReleased = false;
            if (bodyTransform == null || lineRenderer == null)
                throw new InvalidOperationException($"{name} has missing ship movement references.");
            _motion = new ShipMovementTweenPlayer(transform, bodyTransform,
                lineRenderer, hyperSpaceEase);
            _motion.RouteDisplayChanged += HandleRouteDisplayChanged;
            _motion.SetLineHidden(_cinematic.IsActive, IsMoving);
            _cinematic.ActiveChanged += HandleCinematicChanged;
            _modifiers.Changed += HandleModifiersChanged;
            _enginePlumes = new ShipEnginePlumes(enginePlumes, Model.UndamagedSpeed);
            // Off until the jump lands: the jump moves the hull hundreds of units in seconds.
            _enginePlumes.Stop();
            // The spawner already validated this point; the ship lands exactly where it was placed.
            Quaternion rotation = _spawnPose.HasRotation ? _spawnPose.Rotation : _stationFacingService.GetRotation(_owner);
            Model.ConfigureSpawnPose(_startPosition.ToNumerics(), rotation.ToNumerics());
            if (_spawnPose.IsRestored)
            {
                // A loaded ship is already in place: no jump, no landing reservation, no arrival sound.
                transform.SetPositionAndRotation(Model.HyperSpacePosition.ToUnity(), Model.StartRotation.ToUnity());
                _shipNavigationService.Register(this, Model.HyperSpacePosition.ToUnity());
                _isNavigationRegistered = true;
                Model.Arrive(Model.HyperSpacePosition);
                _enginePlumes.Start();
            }
            else
            {
                transform.SetPositionAndRotation(Model.JumpPosition.ToUnity(),
                    Model.StartRotation.ToUnity());
                _shipNavigationService.Register(this, Model.HyperSpacePosition.ToUnity());
                _isNavigationRegistered = true;
                // Holds the landing spot against other spawns until the hull physically arrives.
                _shipSpawnClearance.ReserveLanding(this, _shipType, _startPosition, rotation);
                _motion.PlayHyperSpace(Model.HyperSpacePosition.ToUnity(),
                    Model.HyperSpaceDuration, FinishHyperSpaceJump);
            }
            _visionService.Register(_owner, transform, _radarModel.Range);
        }

        public void LateDispose() => Release();

        public void Tick()
        {
            if (!_modifiers.IsIonDisabled) _motion.Tick(Time.deltaTime);
            if (_isAnchorBraking && !_motion.IsBraking)
            {
                _isAnchorBraking = false;
                Stop();
            }
            if (_hasQueuedPlan && !_isInPlanQueue && !_motion.IsBraking && IsRepathDue()) EnqueuePlan();
            bool isMoving = IsMoving;
            if (isMoving == _wasMoving) return;
            _wasMoving = isMoving;
            MovingChanged?.Invoke(isMoving);
        }

        public override void Release()
        {
            if (_isReleased) return;
            CancelCombatHold();
            _isReleased = true;
            _pendingFacingTarget = null;
            _hasQueuedPlan = false;
            // A ship destroyed mid-brake still ticks; Stop would reach the unregistered navigation agent.
            _isAnchorBraking = false;
            _modifiers.Changed -= HandleModifiersChanged;
            _cinematic.ActiveChanged -= HandleCinematicChanged;
            _shipSpawnClearance.ReleaseLanding(this);
            if (_isNavigationRegistered)
            {
                _shipNavigationService.Unregister(this);
                _isNavigationRegistered = false;
            }
            _visionService.Unregister(transform);
            _enginePlumes.Stop();
            _motion.Release();
            _motion.RouteDisplayChanged -= HandleRouteDisplayChanged;
        }

        public void MoveToPosition(Vector3 position, bool preserveCourse = false)
        {
            if (_modifiers.IsAnchored) return;
            // Finish a checked settling leg even if it briefly leaves firing range.
            if (preserveCourse && _isSettling && IsMoving) return;
            CancelCombatHold();
            // A fresh order: ships ordered in the same frame (one group order) share the stamp (speed planning, R1).
            if (!preserveCourse) _orderStamp = Time.frameCount;
            SetTargetPosition(position, preserveCourse);
        }

        public int OrderStamp => _orderStamp;

        public void HoldPosition(IEntity target)
        {
            if (_combatHoldTarget == target) return;
            Stop();
            _hasSolvedFacing = false;
            _pendingFacingTarget = null;
            _combatHoldTarget = target;
            _combatHoldTransform = target.GetFacade<IEntityTransformFacade>().Transform;
        }

        public void CancelCombatHold()
        {
            _spacingRevision++;
            _combatHoldTarget = null;
            _combatHoldTransform = null;
            if (_isSettling)
            {
                _isSettling = false;
                Stop();
            }
        }


        // The spot counts as taken when another hull, or a slot another ship flies to, is closer than hull spacing
        // tolerates (ShipSpacingJob.MIN_PENETRATION_FRACTION). Read by stop telemetry only (clear=0|1): the check
        // reads every registered hull.
        public bool CanStopHere() =>
            !_isNavigationRegistered || _shipNavigationService.CanStopAt(this, transform.position,
                NavigationRadius * (1f - ShipSpacingJob.MIN_PENETRATION_FRACTION));

        public bool TrySettle(Vector3 destination, int revision)
        {
            if (revision != _spacingRevision || !CanSettle) return false;
            if (!KeepsHoldTargetInReach(destination))
            {
                NoteSettle(destination, destination, SETTLE_REFUSED_REACH);
                return false;
            }

            _isSettling = true;
            _hasArrivalCorrection = false;
            _isArrivalCorrectionPlan = false;
            _failedDestination = null;
            Model.Request(destination.ToNumerics());
            _lastPlanTime = _clock.Elapsed;
            Plan(destination);
            DestinationChanged?.Invoke(Model.Destination.ToUnity());
            return IsMoving;
        }

        // Hull spacing never moves a held ship out of its guns' reach of the target. A ship already holding beyond
        // that reach (artillery or siege standoff) may still settle, but not farther out.
        private bool KeepsHoldTargetInReach(Vector3 destination)
        {
            Vector3 target = _combatHoldTransform.position;
            // Same contact as ShipEngagement.ContactDistance: a station blocks with its hull, not its keep-out ring.
            float contact = NavigationRadius + (_combatHoldTarget.TryGetFacade(out IStationHullFacade hull)
                ? hull.GetHullRadius(target)
                : _combatHoldTarget.TryGetFacade(out INavigationFootprintFacade footprint)
                    ? footprint.NavigationRadius
                    : 0f);
            ShipClass targetClass = _combatHoldTarget.Status.ShipClass;
            float goalDistance = PlanarGeometry.Distance(destination, target);
            if (_weaponFacing.IsWithinReach(goalDistance, contact, targetClass)) return true;
            float currentDistance = PlanarGeometry.Distance(transform.position, target);
            return !_weaponFacing.IsWithinReach(currentDistance, contact, targetClass) && goalDistance <= currentDistance;
        }

        // The planner's free slot near the asked spot, not behind the beam (no stern at the target) and in gun reach.
        private bool IsUsableSettleSubstitute(Vector3 requested, Vector3 substitute)
        {
            if (_combatHoldTransform == null ||
                PlanarGeometry.Distance(requested, substitute) > NavigationRadius * SETTLE_SUBSTITUTE_RADII) return false;
            Vector3 hop = PlanarGeometry.Flatten(substitute - transform.position);
            return Vector3.Dot(PlanarGeometry.Flatten(transform.forward), hop) >= 0f &&
                   KeepsHoldTargetInReach(substitute);
        }

        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private void NoteSettle(Vector3 requested, Vector3 planned, string refusal)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (_combatHoldTransform == null) return;
            Vector3 hop = PlanarGeometry.Flatten(planned - transform.position);
            Vector3 toTarget = PlanarGeometry.Flatten(_combatHoldTransform.position - transform.position);
            float angle = hop.sqrMagnitude > Mathf.Epsilon && toTarget.sqrMagnitude > Mathf.Epsilon
                ? Vector3.Angle(hop, toTarget)
                : float.NaN;
            _settleEvent = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "settle:{0} requested=({1:F0},{2:F0}) planned=({3:F0},{4:F0}) hopToTarget={5:F0}{6}",
                refusal == null ? "planned" : "refused", requested.x, requested.z, planned.x, planned.z, angle,
                refusal == null ? "" : " reason=" + refusal);
#endif
        }

        // Telemetry only: how the route leaves the hull. goalAngle = goal bearing off the bow (+ right, - left);
        // pivot = in-place turn before the first piece; side/sweep/radius = the first arc (side "line" when none).
        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private void NotePlan(ShipNavigationPlan plan, bool preserveCourse)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Vector3 forward = PlanarGeometry.Flatten(transform.forward);
            Vector3 hop = PlanarGeometry.Flatten(plan.Destination - transform.position);
            float goalAngle = hop.sqrMagnitude > Mathf.Epsilon ? Vector3.SignedAngle(forward, hop, Vector3.up) : 0f;
            float pivot = Vector3.SignedAngle(forward, plan.Route.InitialTangent, Vector3.up);
            string side = "line";
            float sweep = 0f;
            float radius = 0f;
            for (int i = 0; i < plan.Route.Pieces.Count; i++)
            {
                ShipRoutePiece piece = plan.Route.Pieces[i];
                if (piece.Curvature == 0f)
                {
                    if (piece.Length > 1f) break;
                    continue;
                }
                side = piece.Curvature > 0f ? "right" : "left";
                sweep = Mathf.Abs(piece.Length * piece.Curvature) * Mathf.Rad2Deg;
                radius = 1f / Mathf.Abs(piece.Curvature);
                break;
            }
            _planEvent = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "plan dest=({0:F0},{1:F0}) hop={2:F0} route={3:F0} goalAngle={4:F0} pivot={5:F0} side={6} sweep={7:F0} " +
                "radius={8:F0} speed={9:F1} preserve={10} settling={11} start={12} detour={13}",
                plan.Destination.x, plan.Destination.z, hop.magnitude, plan.Route.Length, goalAngle, pivot, side, sweep,
                radius, _motion.CurrentSpeed, preserveCourse ? 1 : 0, _isSettling ? 1 : 0,
                plan.Route.StartCandidates ?? "none",
                // First path corner around an obstacle; group-split analysis compares its side across a pace group.
                plan.Detour.HasValue
                    ? string.Format(System.Globalization.CultureInfo.InvariantCulture, "({0:F0},{1:F0})",
                        plan.Detour.Value.x, plan.Detour.Value.z)
                    : "none");
#endif
        }

        private void SetTargetPosition(Vector3 requestedPosition, bool preserveCourse = false)
        {
            requestedPosition.y = Model.Height;
            Vector3 requested = IgnoresMapObstacles ? requestedPosition :
                ShipAvoidancePlanner.ClampToMap(requestedPosition, _mapModel.SizeRange, NavigationRadius);
            if (preserveCourse && _failedDestination.HasValue &&
                (requested - _failedDestination.Value).sqrMagnitude < NavigationRadius * NavigationRadius)
                return;
            bool retryFailed = _failedDestination.HasValue;
            _failedDestination = null;
            Vector3 destination = requested;
            if (!retryFailed && Model.IsSameRequest(requested.ToNumerics()) &&
                _shipNavigationService.IsPositionClear(this,
                    Model.Destination.ToUnity(), NavigationRadius))
                destination = Model.Destination.ToUnity();
            if (!retryFailed && Model.HasDestination(destination.ToNumerics()))
            {
                // Already heading there: a plan still waiting for another point is dropped.
                _hasQueuedPlan = false;
                if (Model.Phase == MovementPhase.Arriving &&
                    Model.PendingDestination.HasValue)
                    return;
                _shipNavigationService.CancelPendingDestination(this);
                if (!Model.PendingDestination.HasValue)
                    return;
            }
            _shipNavigationService.CancelPendingDestination(this);
            Model.Request(requested.ToNumerics());
            Model.TakePending();
            _hasArrivalCorrection = false;
            _isArrivalCorrectionPlan = false;
            QueuePlan(destination, preserveCourse);
        }

        private void QueuePlan(Vector3 destination, bool preserveCourse)
        {
            if (_modifiers.IsAnchored) return;
            _queuedDestination = destination;
            _queuedPreserveCourse = preserveCourse;
            _hasQueuedPlan = true;
            // A course correction while under way waits out the interval; Tick queues it once due.
            if (preserveCourse && Model.IsMoving && !IsRepathDue()) return;
            EnqueuePlan();
        }

        private bool IsRepathDue() => _clock.Elapsed - _lastPlanTime >= REPATH_INTERVAL;

        private void EnqueuePlan()
        {
            if (_isInPlanQueue || _motion.IsBraking) return;
            _isInPlanQueue = true;
            _shipNavigationService.RequestPlan(this);
        }

        public void ExecuteQueuedPlan()
        {
            _isInPlanQueue = false;
            if (!_hasQueuedPlan || _isReleased || _motion.IsBraking) return;
            _hasQueuedPlan = false;
            _lastPlanTime = _clock.Elapsed;
            Plan(_queuedDestination, _queuedPreserveCourse);
            DestinationChanged?.Invoke(Model.Destination.ToUnity());
        }

        public void LookAtTarget(IEntity target)
        {
            if (_modifiers.IsIonDisabled || Model.Phase == MovementPhase.Arriving) return;
            Vector3 targetPosition = target.GetFacade<IEntityTransformFacade>().Transform.position;
            if (!IsMoving)
            {
                Vector3 bearing = targetPosition - transform.position;
                bearing.y = 0f;
                bool first = !_hasSolvedFacing;
                bool changedTarget = !first && _solvedTargetId != target.Id;
                bool expired = !first && !changedTarget && _clock.Elapsed - _solvedFacingTime > _facingResolveInterval;
                if (first || changedTarget)
                {
                    _pendingFacingTarget = null;
                    SolveFacing(target, bearing, first ? 0 : 1);
                }
                else if (expired || Vector3.Angle(bearing, _solvedBearing) > FACING_RESOLVE_ANGLE)
                {
                    _pendingFacingTarget = target;
                    _facingRequestFrame = Time.frameCount;
                    _facingRefreshReason = expired ? 2 : 3;
                    if (!_facingQueued)
                    {
                        _facingQueued = true;
                        _facingScheduler.Request(_refreshFacing);
                    }
                }

                Vector3 facing = _isBowOnFacing ? bearing : _solvedFacing;
                _motion.PlayLookAt(facing, Model.RotationSpeed,
                    Model.TurnAcceleration, Model.BodyRotationMaxAngle);
            }
            else _hasSolvedFacing = false;
            LookingAt?.Invoke(targetPosition);
        }

        private void RefreshFacing()
        {
            _facingQueued = false;
            IEntity target = _pendingFacingTarget;
            _pendingFacingTarget = null;
            if (target == null || _isReleased || _facingRequestFrame != Time.frameCount ||
                IsMoving || _modifiers.IsIonDisabled || target.Status.IsDestroyed)
                return;
            Vector3 bearing = target.GetFacade<IEntityTransformFacade>().Transform.position - transform.position;
            bearing.y = 0f;
            SolveFacing(target, bearing, _facingRefreshReason);
        }

        private void SolveFacing(IEntity target, Vector3 bearing, int reason)
        {
            // Reasons 2 (aged out) and 3 (bearing moved) re-solve the same target: the solver keeps the last solved
            // facing unless another fires clearly more, so a big hull at the reach edge stops swinging side to side.
            float? preferredTurn = reason >= 2 && _hasSolvedFacing && !_isBowOnFacing && _solvedTargetId == target.Id
                ? Vector3.SignedAngle(transform.forward, _solvedFacing, Vector3.up)
                : (float?)null;
            float? targetBearing = bearing.sqrMagnitude > Mathf.Epsilon
                ? Vector3.SignedAngle(transform.forward, bearing, Vector3.up) : (float?)null;
            bool isResolve = reason >= 2 && _hasSolvedFacing;
            Vector3 previousFacing = _solvedFacing;
            float turn;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (BattleProfilerMarkers.ShipFacingSolve.Auto())
            using (_facingTrigger.Auto((int)_shipType, (int)target.Status.ShipClass, reason))
#endif
                turn = _weaponFacing.GetFiringTurnAngle(target, transform.position, targetBearing, preferredTurn);
            _solvedFacing = Quaternion.AngleAxis(turn, Vector3.up) * transform.forward;
            // Reasons 2 (aged out) and 3 (bearing moved) re-solve the same target: its bow-on choice is sticky.
            bool wasBowOn = reason >= 2 && _isBowOnFacing;
            float offBearing = bearing.sqrMagnitude > Mathf.Epsilon
                ? Vector3.Angle(PlanarGeometry.Flatten(_solvedFacing), bearing) : 0f;
            _isBowOnFacing = offBearing > (wasBowOn
                ? STERN_FACING_DEGREES - STERN_FACING_HYSTERESIS_DEGREES
                : STERN_FACING_DEGREES);
            _solvedBearing = bearing;
            _solvedTargetId = target.Id;
            _solvedFacingTime = _clock.Elapsed;
            _hasSolvedFacing = true;
            NoteFacing(reason, turn, targetBearing, preferredTurn,
                isResolve ? Vector3.Angle(previousFacing, _solvedFacing) : Mathf.Abs(turn));
        }

        // Telemetry only: a solve that moved the solved facing (or asked a new target for a turn) by at least
        // FACING_EVENT_DEGREES, with the weapon solver's pass, pick and scores.
        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private void NoteFacing(int reason, float turn, float? targetBearing, float? preferredTurn, float change)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (change < FACING_EVENT_DEGREES)
            {
                return;
            }
            System.Globalization.CultureInfo culture = System.Globalization.CultureInfo.InvariantCulture;
            _facingEvent = string.Format(culture,
                "facing:{0} turn={1:F0} change={2:F0} bearing={3} preferred={4} bowOn={5} {6}",
                _facingReasons[reason], turn, change,
                targetBearing.HasValue ? targetBearing.Value.ToString("F0", culture) : NO_ANGLE,
                preferredTurn.HasValue ? preferredTurn.Value.ToString("F0", culture) : NO_ANGLE,
                _isBowOnFacing ? 1 : 0, _weaponFacing.DescribeLastFacingSolve());
#endif
        }

        public float GetRange(Vector3 targetPosition) =>
            PlanarGeometry.Distance(transform.position, targetPosition);

        public void LookInDirection(Vector3 direction)
        {
            if (!IsMoving && !_modifiers.IsIonDisabled)
                _motion.PlayLookAt(direction, Model.RotationSpeed,
                    Model.TurnAcceleration, Model.BodyRotationMaxAngle);
        }

        public void Stop()
        {
            _isSettling = false;
            CancelCombatHold();
            _hasQueuedPlan = false;
            _failedDestination = null;
            _hasArrivalCorrection = false;
            _isArrivalCorrectionPlan = false;
            bool ready = Model.Phase != MovementPhase.Arriving;
            Model.StopAt(transform.position.ToNumerics());
            if (ready)
            {
                _motion.StopPath();
                _shipNavigationService.Stop(this);
            }
            else _shipNavigationService.CancelPendingDestination(this);
        }

        // Engine damage only changes speed; the current route stays valid.
        public void ApplyMoveCoefficient(float coefficient)
        {
            Model.ApplyMoveCoefficient(coefficient);
            _motion.SetRouteSpeed(Model.Speed);
        }

        // Like engine damage, a pace change only changes speed; the current route stays valid.
        public void SetSpeedCap(float cap)
        {
            if (Model.SpeedCap == cap) return;
            Model.SetSpeedCap(cap);
            _motion.SetRouteSpeed(Model.Speed);
        }

        public void HandleSelection(bool isSelected) =>
            _motion.SetSelected(isSelected, IsMoving);

        public void ShowReplicaRoute(Vector3[] route) => _motion.ShowReplicaRoute(route);

        private void HandleRouteDisplayChanged() => RouteChanged?.Invoke(_motion.DisplayedRoute);

        // The cinema camera keeps the selection, so the route line is hidden explicitly.
        private void HandleCinematicChanged(bool isActive) => _motion.SetLineHidden(isActive, IsMoving);

        private void FinishHyperSpaceJump()
        {
            _shipSpawnClearance.ReleaseLanding(this);
            _enginePlumes.Start();
            HyperSpaceCompleted?.Invoke();
            NumericsVector3? queued = Model.FinishArrival();
            if (queued.HasValue && !_modifiers.IsAnchored) QueuePlan(queued.Value.ToUnity(), false);
            else Model.Arrive(transform.position.ToNumerics());
        }

        private void Plan(Vector3 destination, bool preserveCourse = false)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using var scope = (Model.Phase == MovementPhase.Arriving
                ? BattleProfilerMarkers.NavigationArrival
                : preserveCourse ? BattleProfilerMarkers.NavigationPreserveCourse
                : BattleProfilerMarkers.NavigationNewCourse).Auto();
#endif
            if (Model.Phase == MovementPhase.Arriving)
            {
                ShipNavigationPlan pendingPlan = _shipNavigationService.Plan(this,
                    transform.forward, destination, Array.Empty<ObstacleContact>(), HEIGHT_TOLERANCE,
                    NavigationRadius, _mapModel.SizeRange,
                    preserveCourse: true, reserveAsPending: true);
                // Nothing is reachable from the jump point yet; plan again once the jump lands.
                Model.Queue((pendingPlan.IsStationary ? destination : pendingPlan.Destination)
                    .ToNumerics());
                return;
            }
            destination.y = transform.position.y;
            ShipNavigationPlan plan = _shipNavigationService.Plan(this,
                transform.forward,
                destination, Array.Empty<ObstacleContact>(), HEIGHT_TOLERANCE,
                NavigationRadius, _mapModel.SizeRange,
                preserveCourse && _motion.CurrentPathTangent.HasValue);
            if (logNavigationDecisions)
                Debug.Log($"[ShipNavigation] Ship={name}, Detour={plan.Detour.HasValue}, " +
                    $"Turn={plan.TurnDuration:F2}s, Move={plan.MovementDuration:F2}s, " +
                    $"Radius={NavigationRadius:F1}, Speed={NavigationSpeed:F1}, " +
                    $"TurnSpeed={NavigationRotationSpeed:F1}, Stationary={plan.IsStationary}");
            if (plan.IsStationary)
            {
                if (_isSettling)
                {
                    NoteSettle(destination, plan.Destination, SETTLE_REFUSED_NO_ROUTE);
                }

                _isSettling = false;
                // Autonomous pursuit waits for a changed destination or a fresh order.
                _failedDestination = destination;
                _motion.StopPath();
                _shipNavigationService.Stop(this);
                Model.TakePending();
                Model.Arrive(transform.position.ToNumerics());
                return;
            }
            if (plan.IsDeferred)
            {
                Model.Defer(destination.ToNumerics());
                return;
            }
            bool isArrivalCorrection = _isArrivalCorrectionPlan;
            _isArrivalCorrectionPlan = false;
            // The planner moves an occupied goal to a free ring slot, in a packed firing line often behind the ship:
            // a spacing nudge must reach the sideways spot it asked for, or it flies the stern at the target.
            float settleTolerance = NavigationRadius * SETTLE_GOAL_TOLERANCE_FACTOR;
            bool settleGoalMoved = _isSettling &&
                PlanarGeometry.DistanceSquared(plan.Destination, destination) > settleTolerance * settleTolerance &&
                !IsUsableSettleSubstitute(destination, plan.Destination);
            bool isLoop = (isArrivalCorrection || _isSettling) &&
                plan.Route.Length > ARRIVAL_CORRECTION_MAX_ROUTE_FACTOR *
                    PlanarGeometry.Distance(transform.position, plan.Destination);
            if (_isSettling)
            {
                NoteSettle(destination, plan.Destination,
                    settleGoalMoved ? SETTLE_REFUSED_GOAL_MOVED : isLoop ? SETTLE_REFUSED_LOOP : null);
            }

            if (settleGoalMoved || isLoop)
            {
                // A hop shorter than the turning circle flies a loop around the spot (seen on attack-move
                // arrivals and spacing nudges): keep the arrived position instead.
                _isSettling = false;
                _failedDestination = destination;
                _motion.StopPath();
                _shipNavigationService.Stop(this);
                Model.Arrive(transform.position.ToNumerics());
                return;
            }
            Vector3 plannedDestination = plan.Destination;
            NotePlan(plan, preserveCourse);
            Model.Accept(plannedDestination.ToNumerics());
            _motion.PlayPath(plan, Model.Speed, Model.RotationSpeed,
                Model.TurnAcceleration, Model.BodyRotationMaxAngle, () =>
                {
                    if (_isReleased) return;
                    if (_hasQueuedPlan)
                    {
                        Model.Arrive(transform.position.ToNumerics());
                        return;
                    }
                    NumericsVector3? deferred = Model.TakePending();
                    if (deferred.HasValue)
                    {
                        QueuePlan(deferred.Value.ToUnity(), false);
                        return;
                    }
                    Model.Arrive(transform.position.ToNumerics());
                    // The shared spacing batch owns subsequent corrections and their cooldown.
                    if (_isSettling)
                    {
                        _isSettling = false;
                        return;
                    }
                    if (!_shipNavigationService.IsPositionClear(this,
                            plannedDestination, NavigationRadius))
                    {
                        if (_hasArrivalCorrection)
                        {
                            _failedDestination = Model.LastRequest.Value.ToUnity();
                            return;
                        }
                        _hasArrivalCorrection = true;
                        _isArrivalCorrectionPlan = true;
                        QueuePlan(plannedDestination, false);
                    }
                });
        }

        private void HandleModifiersChanged()
        {
            UpdateRouteSpeed();
            SyncAnchor();
        }

        // Anchoring brakes on the checked route, then Tick clears the leftover movement state.
        private void SyncAnchor()
        {
            bool anchored = _modifiers.IsAnchored;
            if (anchored == _isAnchored) return;
            _isAnchored = anchored;
            if (!anchored)
            {
                // A well that ends mid-brake must not stop an order issued after it ended (e.g. Retreat).
                _isAnchorBraking = false;
                return;
            }
            _hasQueuedPlan = false;
            if (_motion.HasMomentum || _motion.IsBraking)
            {
                _motion.BrakeForReplan();
                _isAnchorBraking = true;
            }
            else Stop();
        }

        private void UpdateRouteSpeed()
        {
            _motion.SetRouteSpeed(Model.Speed);
            _visionService.Register(_owner, transform, _radarModel.Range);
        }
    }
}
