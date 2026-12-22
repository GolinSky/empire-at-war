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
        IShipAvoidanceAgent, IShipPlanRequester, IShipMovementDiagnostics, IShipRouteReplicaFacade, IShipSpeedFacade, IInitializable, ITickable, ILateDisposable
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
        // A stop spot counts as taken when another hull, or a slot another ship flies to, overlaps this hull by more
        // than this share of its radius.
        private const float STOP_OVERLAP_TOLERANCE = 0.1f;
        // Degrees per second from which a standing hull counts as turning in place (neighbours clear the circle it
        // sweeps). Slower is a gun platform following its target: the hull barely moves within a climb.
        private const float TURN_IN_PLACE_RATE = 1f;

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
        private ShipHullBank _hullBank;
        private ShipEnginePlumes _enginePlumes;

        [SerializeField] private Ease hyperSpaceEase;
        private Vector3 _startPosition;
        private PlayerId _owner;
        private ShipType _shipType;
        private ShipSpawnPose _spawnPose;
        private long _entityId;

        [SerializeField] private bool logNavigationDecisions;
        private bool _isNavigationRegistered;
        private bool _isReleased;
        private bool _hasSolvedFacing;
        // Orders wait in the navigation service's per-frame plan budget; the newest destination is planned.
        private bool _hasQueuedPlan;
        private bool _isInPlanQueue;
        private bool _queuedPreserveCourse;
        // The queued plan is a T6 rebuild: it replaces the route only when it finds a way round the ship in the way.
        private bool _isReroutePlan;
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
        // Order group of the current order (0 = none): ships given one order share it (speed planning, T0).
        private int _orderGroup;
        // Where that order sent the group (T7 lanes); unset for single-ship orders.
        private ShipGroupFormation _orderFormation;
        private bool _isAnchored;
        private bool _isAnchorBraking;
        private bool _wasMoving;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private string _planEvent;
        private string _facingEvent;
#endif

        public Vector3 Forward => transform.forward;

        public string MovementDiagnostics
        {
            get
            {
                // The order runner records its first sample before this component's Initialize builds the motion.
                if (_motion == null) return "uninitialized";
                Vector3 destination = Model.Destination.ToUnity();
                return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "{0};{1};{2};{3};{4};{5:F1};{6:F1};{7:F1}", Model.Phase, _hasQueuedPlan ? 1 : 0,
                    _isInPlanQueue ? 1 : 0, _motion.IsBraking ? 1 : 0,
                    _failedDestination.HasValue ? 1 : 0, destination.x, destination.z, _motion.CurrentSpeed);
            }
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
            // About to leave: a plan waits in the queue, or a deferred one waits for the hull to brake and turn.
            bool hasQueuedPlan = _hasQueuedPlan || _isInPlanQueue || Model.PendingDestination.HasValue;
            bool isTurningInPlace = !isStill && (_motion.IsTurningToRoute ||
                !hasRoute && Mathf.Abs(_motion.AngularVelocity) >= TURN_IN_PLACE_RATE);
            state = new ShipAvoidanceState(_motion.AvoidanceRevision, isFlying, transform.forward, speed,
                _motion.RouteSpeed, _motion.RouteAcceleration, _motion.ActiveRoute, hasRoute ? _motion.RouteDistance : 0f,
                hasQueuedPlan, isTurningInPlace);
            return true;
        }

        public void SetSpeedPlan(int revision, ShipSpeedProfile profile) => _motion.SetSpeedPlan(revision, profile);

        // T6 (plan Ship_Speed_Planning_SIPP): the same destination planned again, round what parked on the route since.
        public void Reroute(int revision)
        {
            if (revision != _motion.AvoidanceRevision || !_motion.HasRoute || _modifiers.IsAnchored) return;
            QueuePlan(Model.Destination.ToUnity(), preserveCourse: true);
            _isReroutePlan = true;
        }

        public float HullHalfLength => Model.HullHalfLength;
        public float HullHalfWidth => Model.HullHalfWidth;
        public long EntityId => _entityId;
        public float ClimbRate => CanClimb ? Model.DiveRate : 0f;
        public float HeightOffsetTarget => Model.HeightOffsetTarget;
        // A stunned or anchored ship keeps its height.
        private bool CanClimb => !_modifiers.IsIonDisabled && !_modifiers.IsAnchored;

        public void SetHeightOffsetTarget(float target) => Model.SetHeightOffsetTarget(target);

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
        // Base height: routes and destinations. The hull span is live (base + offset, plan Ship_Height_Separation).
        public float NavigationHeight => Model.Height;
        public ShipHullSpan NavigationHullSpan =>
            new ShipHullSpan(Model.CurrentHeight + Model.HullBottom, Model.CurrentHeight + Model.HullTop);
        public ShipHullSpan NavigationBaseHullSpan =>
            new ShipHullSpan(Model.Height + Model.HullBottom, Model.Height + Model.HullTop);
        // Base, current and target height: every place the hull can be in while it climbs or returns.
        public ShipHullSpan SweptHullSpan
        {
            get
            {
                float target = Model.Height + Model.HeightOffsetTarget;
                float low = Mathf.Min(Model.Height, Mathf.Min(Model.CurrentHeight, target));
                float high = Mathf.Max(Model.Height, Mathf.Max(Model.CurrentHeight, target));
                return new ShipHullSpan(low + Model.HullBottom, high + Model.HullTop);
            }
        }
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
        public Transform HullTransform => bodyTransform;
        public bool IgnoresMapObstacles => Model.IgnoresMapObstacles;
        public Vector3 CurrentPosition => transform.position;
        // Where the ship stands, at base height: stored destinations never carry the height offset.
        private NumericsVector3 BasePosition
        {
            get
            {
                Vector3 position = transform.position;
                return new NumericsVector3(position.x, Model.Height, position.z);
            }
        }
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
            if (spawnPose.IsRestored) Model.RestoreHeight(startPosition.y);
            startPosition.y = Model.Height;
            _startPosition = startPosition;
            _owner = owner;
            _shipType = shipType;
            _entityId = entityId;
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
            _motion = new ShipMovementTweenPlayer(transform, lineRenderer, hyperSpaceEase);
            // Larger hulls carry a smaller BodyRotationMaxAngle in their ShipData, so they bank less. Made once, while
            // the body is still level: a dead ship keeps its roll for the wreck, and a reused view levels here.
            _hullBank ??= new ShipHullBank(transform, bodyTransform, Model.BodyRotationMaxAngle,
                Model.RotationSpeed);
            _hullBank.Level();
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
                // A loaded ship is already in place, at the height it was saved at: no jump, no landing reservation, no
                // arrival sound.
                Vector3 position = Model.HyperSpacePosition.ToUnity();
                position.y = Model.CurrentHeight;
                transform.SetPositionAndRotation(position, Model.StartRotation.ToUnity());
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
            float deltaTime = Time.deltaTime;
            // Read before the step: the route's last step writes base height too, then drops the route.
            bool isOnRoute = _motion.HasRoute;
            if (!_modifiers.IsIonDisabled) _motion.Tick(deltaTime);
            // Online clients get here too: their roots follow host keyframes, which the bank measures.
            if (!_isReleased)
            {
                // A stunned hull keeps its roll: it neither levels during the stun nor swings back after it.
                if (_modifiers.IsIonDisabled) _hullBank.Hold();
                else _hullBank.Tick(deltaTime);
                // The hyperspace jump flies at offset 0 and owns the hull's height until it lands.
                if (Model.Phase != MovementPhase.Arriving) ApplyHeight(deltaTime, isOnRoute);
            }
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

        // Height = base + offset while the ship is shifted (only the host's coordinator sets a target), with or without a
        // route; it also writes the last step back onto base height. A stunned or anchored ship keeps its offset, and so
        // does a standing one: the height changes only with forward speed (a dive, never a lift on the spot).
        private void ApplyHeight(float deltaTime, bool isOnRoute)
        {
            float before = Model.HeightOffset;
            if (CanClimb) Model.StepHeightOffset(deltaTime, _motion.CurrentSpeed);
            // Not shifted: the route follower (host) or the keyframes (online client) own the height. A held offset is
            // written again only over a route step: an online client flies no routes, and a ship that joined shifted
            // must not hold the keyframes at the height it joined at.
            if (before == Model.HeightOffset && (before == 0f || !isOnRoute)) return;
            Vector3 position = transform.position;
            float height = Model.CurrentHeight;
            if (position.y == height) return;
            position.y = height;
            transform.position = position;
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
            CancelCombatHold();
            SetTargetPosition(position, preserveCourse);
        }

        public int OrderGroup => _orderGroup;

        public ShipGroupFormation OrderFormation => _orderFormation;

        public void JoinOrderGroup(int group, ShipGroupFormation formation)
        {
            _orderGroup = group;
            _orderFormation = formation;
        }

        public void HoldPosition(IEntity target)
        {
            if (_combatHoldTarget == target) return;
            Stop();
            _hasSolvedFacing = false;
            _pendingFacingTarget = null;
            _combatHoldTarget = target;
        }

        public void CancelCombatHold() => _combatHoldTarget = null;

        // Reads every registered hull: callers ask on their search tick, not every frame.
        public bool CanStopHere() =>
            !_isNavigationRegistered || _shipNavigationService.CanStopAt(this, transform.position,
                NavigationRadius * (1f - STOP_OVERLAP_TOLERANCE));

        public bool TryFindStopSpot(out Vector3 spot)
        {
            spot = default;
            return _isNavigationRegistered && _shipNavigationService.TryFindStopSpot(this, transform.forward,
                NavigationRadius * (1f - STOP_OVERLAP_TOLERANCE), out spot);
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
                "radius={8:F0} speed={9:F1} preserve={10} start={11} detour={12} ships={13}",
                plan.Destination.x, plan.Destination.z, hop.magnitude, plan.Route.Length, goalAngle, pivot, side, sweep,
                radius, _motion.CurrentSpeed, preserveCourse ? 1 : 0,
                plan.Route.StartCandidates ?? "none",
                // First path corner around an obstacle; group-split analysis compares its side across a pace group.
                plan.Detour.HasValue
                    ? string.Format(System.Globalization.CultureInfo.InvariantCulture, "({0:F0},{1:F0})",
                        plan.Detour.Value.x, plan.Detour.Value.z)
                    : "none",
                // Why the route goes round a ship or not (ShipHullDetours): hull met, ways round tried and dropped.
                plan.Route.ShipDetours ?? "none");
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
            // Ships ordered on one frame are planned in turn: the spot this one leaves is free for those planned first.
            if (!preserveCourse && _isNavigationRegistered && Model.Phase != MovementPhase.Arriving &&
                !_modifiers.IsAnchored)
                _shipNavigationService.NoteQueuedOrder(this);
            QueuePlan(destination, preserveCourse);
        }

        private void QueuePlan(Vector3 destination, bool preserveCourse)
        {
            _isReroutePlan = false;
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
                    Model.TurnAcceleration);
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
                    Model.TurnAcceleration);
        }

        public void Stop()
        {
            CancelCombatHold();
            _hasQueuedPlan = false;
            _failedDestination = null;
            _hasArrivalCorrection = false;
            _isArrivalCorrectionPlan = false;
            bool ready = Model.Phase != MovementPhase.Arriving;
            Model.StopAt(BasePosition);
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
            else Model.Arrive(BasePosition);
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
            destination.y = Model.Height;
            bool isReroute = _isReroutePlan;
            _isReroutePlan = false;
            ShipNavigationPlan plan = _shipNavigationService.Plan(this,
                transform.forward,
                destination, Array.Empty<ObstacleContact>(), HEIGHT_TOLERANCE,
                NavigationRadius, _mapModel.SizeRange,
                preserveCourse && _motion.CurrentPathTangent.HasValue);
            // A rebuild asked by speed planning (T6) that finds no way round the ship in the way keeps the route it
            // flies: a detour round an idle ship was replaced by a straight line through it once that ship got an order
            // and came head-on (battle 2026-12-11 21:50).
            if (isReroute && plan.IsShipBlocked && _motion.HasRoute && !plan.IsStationary) return;
            if (logNavigationDecisions)
                Debug.Log($"[ShipNavigation] Ship={name}, Detour={plan.Detour.HasValue}, " +
                    $"Turn={plan.TurnDuration:F2}s, Move={plan.MovementDuration:F2}s, " +
                    $"Radius={NavigationRadius:F1}, Speed={NavigationSpeed:F1}, " +
                    $"TurnSpeed={NavigationRotationSpeed:F1}, Stationary={plan.IsStationary}");
            if (plan.IsStationary)
            {
                // Autonomous pursuit waits for a changed destination or a fresh order.
                _failedDestination = destination;
                _motion.StopPath();
                _shipNavigationService.Stop(this);
                Model.TakePending();
                Model.Arrive(BasePosition);
                return;
            }
            if (plan.IsDeferred)
            {
                Model.Defer(destination.ToNumerics());
                return;
            }
            bool isArrivalCorrection = _isArrivalCorrectionPlan;
            _isArrivalCorrectionPlan = false;
            bool isLoop = isArrivalCorrection &&
                plan.Route.Length > ARRIVAL_CORRECTION_MAX_ROUTE_FACTOR *
                    PlanarGeometry.Distance(transform.position, plan.Destination);
            if (isLoop)
            {
                // A hop shorter than the turning circle flies a loop around the spot (seen on attack-move
                // arrivals): keep the arrived position instead.
                _failedDestination = destination;
                _motion.StopPath();
                _shipNavigationService.Stop(this);
                Model.Arrive(BasePosition);
                return;
            }
            Vector3 plannedDestination = plan.Destination;
            NotePlan(plan, preserveCourse);
            Model.Accept(plannedDestination.ToNumerics());
            _motion.PlayPath(plan, Model.Speed, Model.RotationSpeed,
                Model.TurnAcceleration, () =>
                {
                    if (_isReleased) return;
                    if (_hasQueuedPlan)
                    {
                        Model.Arrive(BasePosition);
                        return;
                    }
                    NumericsVector3? deferred = Model.TakePending();
                    if (deferred.HasValue)
                    {
                        QueuePlan(deferred.Value.ToUnity(), false);
                        return;
                    }
                    Model.Arrive(BasePosition);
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
