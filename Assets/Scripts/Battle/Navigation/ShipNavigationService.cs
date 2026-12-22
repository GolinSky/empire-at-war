using static EmpireAtWar.Battle.Navigation.FormationConversion;
using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using System.Diagnostics;
using UnityEngine;
using EmpireAtWar.Core;
using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Battle.Navigation
{
    public interface IShipNavigationAgent
    {
        Vector3 NavigationPosition { get; }
        float NavigationHeight { get; }
        ShipHullSpan NavigationHullSpan { get; }
        ShipHullSpan NavigationBaseHullSpan { get; }
        float NavigationRadius { get; }
        float NavigationSpeed { get; }
        float NavigationCurrentSpeed { get; }
        float NavigationRotationSpeed { get; }
        bool IgnoresMapObstacles { get; }
    }

    public readonly struct ShipNavigationPlan
    {
        public Vector3 Destination { get; }
        public Vector3? Detour { get; }
        public ShipRoute Route { get; }
        public Vector3[] Trajectory => Route.Samples;
        public float TurnDuration { get; }
        public float MovementDuration { get; }
        public bool IsStationary { get; }
        public bool IsDeferred { get; }
        /// <summary>Another ship's hull is on the route and no way round it was accepted (T6 rebuilds keep the old
        /// route then).</summary>
        public bool IsShipBlocked { get; }

        public ShipNavigationPlan(
            ShipRoute route,
            Vector3 destination,
            Vector3? detour,
            float turnDuration,
            float movementDuration,
            bool isStationary = false,
            bool isDeferred = false,
            bool isShipBlocked = false)
        {
            IsShipBlocked = isShipBlocked;
            Destination = destination;
            Detour = detour;
            Route = route;
            TurnDuration = turnDuration;
            MovementDuration = movementDuration;
            IsStationary = isStationary;
            IsDeferred = isDeferred;
        }

        internal ShipNavigationPlan(
            ShipRoute route,
            Vector3 destination,
            Vector3? detour,
            float turnDuration,
            ShipRouteSpeedProfile speedProfile,
            bool isStationary = false,
            bool isDeferred = false,
            bool isShipBlocked = false)
            : this(route, destination, detour, turnDuration, speedProfile.Duration, isStationary, isDeferred,
                isShipBlocked)
        {
        }
    }

    public interface IShipNavigationService
    {
        void Register(IShipNavigationAgent agent, Vector3 initialFinalPosition);

        void Unregister(IShipNavigationAgent agent);

        void Stop(IShipNavigationAgent agent);

        void CancelPendingDestination(IShipNavigationAgent agent);

        bool IsPositionClear(Vector3 position, float navigationRadius, bool includeReservations = true);

        bool IsPositionClear(
            IShipNavigationAgent agent,
            Vector3 position,
            float navigationRadius);

        /// <summary>Whether the ship may stop on the position it flies over: clear of standing hulls and reserved
        /// slots, as hull boxes; <paramref name="navigationRadius"/> counts only for an agent without one. Of two ships
        /// flying side by side only one is refused.</summary>
        bool CanStopAt(
            IShipNavigationAgent agent,
            Vector3 position,
            float navigationRadius);

        /// <summary>The nearest spot ahead of the ship, within 45° of <paramref name="forward"/>, where it may stop
        /// (<see cref="CanStopAt"/>). False: none within reach on the map.</summary>
        bool TryFindStopSpot(IShipNavigationAgent agent, Vector3 forward, float navigationRadius, out Vector3 spot);

        /// <summary>Whether a ship of this clearance and hull span can fly from one point to the other
        /// past the map's asteroid fields and stations.</summary>
        bool IsReachable(Vector3 from, Vector3 to, float clearance, ShipHullSpan hullSpan, Vector2Range mapRange);

        /// <summary>Samples one prepared navigation graph for a batch of placement points.</summary>
        void FillReachability(Vector3 from, Vector3[] positions, bool[] reachable, float clearance,
            ShipHullSpan hullSpan, Vector2Range mapRange);

        /// <summary>Publishes a matching cached/completed mask, or starts/polls work without waiting.
        /// Positions must remain immutable for the lifetime of the grid.</summary>
        bool TryFillReachability(Vector3 from, Vector3[] positions, bool[] reachable, float clearance,
            ShipHullSpan hullSpan, Vector2Range mapRange, bool forceRefresh);

        /// <summary>Queues the requester for a route plan; the service runs a few queued plans per frame.</summary>
        void RequestPlan(IShipPlanRequester requester);

        /// <summary>The agent got a new order: until it is planned, its standing spot blocks no other ship's
        /// destination.</summary>
        void NoteQueuedOrder(IShipNavigationAgent agent);

        ShipNavigationPlan Plan(
            IShipNavigationAgent agent,
            Vector3 forward,
            Vector3 requestedDestination,
            IReadOnlyList<ObstacleContact> obstacleContacts,
            float heightTolerance,
            float clearance,
            Vector2Range mapRange,
            bool preserveCourse = false,
            bool reserveAsPending = false);
    }

    [LifecycleOrder(LateTick = LifecycleOrders.NAVIGATION_LATE_TICK)]
    public sealed class ShipNavigationService : IShipNavigationService, ILateTickable, IOrderedDisposable
    {
        // An order searches two rings around its point; past that the ship heads for the nearest reachable spot.
        private const int DESTINATION_CANDIDATE_RING_COUNT = 2;
        // The nearest reachable spot only needs room for the hull: one ring of fallbacks around it.
        private const int FALLBACK_CANDIDATE_RING_COUNT = 1;
        private const int DESTINATION_CANDIDATES_PER_RING = 8;
        // Ring slots 0..2 (facing the ship, then ±45°) count as toward the ship.
        private const int TOWARD_SLOTS = 2;
        // Ships that get orders together (a group retargeting) wait a few frames instead of all planning at once.
        private const int MAX_QUEUED_PLANS_PER_FRAME = 4;
        // Once one plan has run, further queued plans wait for the next frame past this much planning time.
        private const double PLAN_BUDGET_MILLISECONDS = 2.0;
        private static readonly long PLAN_BUDGET_TICKS = (long)(Stopwatch.Frequency * PLAN_BUDGET_MILLISECONDS / 1000.0);

        private readonly IMapObstacleContactProvider _mapObstacleContactProvider;
        private readonly IHazardService _hazards;
        private readonly IMatchSession _session;
        private readonly BattleClock _clock;

        private readonly List<ObstacleContact> _mapObstacleContacts =
            new List<ObstacleContact>();
        private readonly Dictionary<IShipNavigationAgent, int> _registrationIds =
            new Dictionary<IShipNavigationAgent, int>();
        private readonly ShipDestinationRegistry _destinationRegistry =
            new ShipDestinationRegistry();
        private readonly List<Vector3> _waypoints = new List<Vector3>();
        private readonly ShipNavigationCache _cache = new ShipNavigationCache();
        private readonly Queue<IShipPlanRequester> _planQueue = new Queue<IShipPlanRequester>();
        private readonly ShipAvoidanceCoordinator _avoidance;
        private readonly List<ShipRouteBlocker> _shipBlockers = new List<ShipRouteBlocker>();
        // Courses within 45° of opposite count as oncoming (head-on): those are passed keeping right (R3).
        private const float ONCOMING_COSINE = 0.7f;
        // A destination pulled back off another hull moves at least this far per try.
        private const float MIN_PULL_BACK_STEP = 1f;
        // A ship refused a stop looks for a free spot this many navigation radii ahead, at 5 bearings inside ±45° of
        // the bow (it never turns back for a stop).
        private const int STOP_SPOT_RINGS = 6;
        private const int STOP_SPOT_BEARINGS = 5;
        private const float STOP_SPOT_HALF_ARC = 45f;
        // About the longest capital gun range: a stop farther ahead flies the largest hulls past the enemy they stop for.
        private const float MAX_STOP_SPOT_REACH = 800f;
        // T7: a group's center path keeps the formation's radius clear on top of the ship's own clearance, rounded up to
        // this step: few extra graphs per clearance (the cache keeps every graph for the battle).
        private const float GROUP_CLEARANCE_STEP = 200f;
        // Wider formations search at the ship's own clearance; their outer lanes fall back where they meet the map.
        private const float MAX_GROUP_CLEARANCE_MARGIN = 800f;
        private readonly ShipGroupPaths _groupPaths = new ShipGroupPaths();
        private readonly List<Vector3> _groupWaypoints = new List<Vector3>();
        private Vector3[] _groupPath;
        // Set while the map loads, before any ship flies.
        private Vector2Range _mapRange;

        /// <summary>Dev toggle: off, flying ships keep their route steering (avoidance A/B battles).</summary>
        public bool IsAvoidanceEnabled
        {
            get => _avoidance.IsEnabled;
            set => _avoidance.IsEnabled = value;
        }
        /// <summary>Dev toggle: height separation trial (plan Ship_Height_Separation), off by default; host only.</summary>
        public bool IsHeightSeparationEnabled
        {
            get => _avoidance.IsHeightSeparationEnabled;
            set => _avoidance.IsHeightSeparationEnabled = value;
        }
        /// <summary>Debug cheat: draws every ship's avoidance circles while set (host only, like avoidance).</summary>
        public IShipAvoidanceDebugView AvoidanceDebugView
        {
            get => _avoidance.DebugView;
            set
            {
                if (_avoidance.DebugView != null && _avoidance.DebugView != value) _avoidance.DebugView.Hide();
                _avoidance.DebugView = value;
            }
        }
        public int AvoidancePlans => _avoidance.Plans;
        public int AvoidanceHolds => _avoidance.Holds;

        public void LateTick()
        {
            long start = Stopwatch.GetTimestamp();
            int plans = 0;
            for (; plans < MAX_QUEUED_PLANS_PER_FRAME && _planQueue.Count > 0; plans++)
            {
                if (plans > 0 && Stopwatch.GetTimestamp() - start > PLAN_BUDGET_TICKS) break;
                _planQueue.Dequeue().ExecuteQueuedPlan();
            }
            if (!_session.IsAuthority || Time.deltaTime <= 0f) return;
            TickAvoidance();
        }

        /// <summary>Speed planning at the battle clock's time (host only; the scenario tests step it themselves).</summary>
        internal void TickAvoidance() => _avoidance.Tick(_clock.Elapsed);

        public void RequestPlan(IShipPlanRequester requester) => _planQueue.Enqueue(requester);

        public void NoteQueuedOrder(IShipNavigationAgent agent) =>
            _destinationRegistry.NoteQueuedOrder(GetRegistrationId(agent));

        // Samples the hazard cost raster while the map loads instead of on the battle's first plan.
        internal void PrepareMap(Vector2Range mapRange, IReadOnlyList<IHazardSource> hazards)
        {
            _mapRange = mapRange;
            _cache.GetRaster(mapRange, hazards);
        }

        public void Dispose()
        {
            _avoidance.Dispose();
            _cache.Dispose();
        }

        public ShipNavigationService(
            IMapObstacleContactProvider mapObstacleContactProvider, IHazardService hazards, IMatchSession session,
            BattleClock clock)
        {
            _mapObstacleContactProvider = mapObstacleContactProvider;
            _hazards = hazards;
            _session = session;
            _clock = clock;
            _avoidance = new ShipAvoidanceCoordinator(mapObstacleContactProvider);
        }

        public ShipNavigationPlan Plan(
            IShipNavigationAgent agent,
            Vector3 forward,
            Vector3 requestedDestination,
            IReadOnlyList<ObstacleContact> obstacleContacts,
            float heightTolerance,
            float clearance,
            Vector2Range mapRange,
            bool preserveCourse = false,
            bool reserveAsPending = false)
        {
            if (agent == null)
            {
                throw new ArgumentNullException(nameof(agent));
            }

            if (obstacleContacts == null)
            {
                throw new ArgumentNullException(nameof(obstacleContacts));
            }

            using (BattleProfilerMarkers.NavigationPlan.Auto())
            {
                if (agent.IgnoresMapObstacles)
                    return PlanUnrestricted(agent, forward, requestedDestination, clearance, mapRange,
                        reserveAsPending);
                return PlanRoute(agent, forward, requestedDestination, obstacleContacts,
                    heightTolerance, clearance, mapRange, preserveCourse, reserveAsPending);
            }
        }

        private ShipNavigationPlan PlanUnrestricted(IShipNavigationAgent agent, Vector3 forward,
            Vector3 destination, float clearance, Vector2Range mapRange, bool reserveAsPending)
        {
            int registrationId = GetRegistrationId(agent);
            // Routes fly at base height; the live height carries the ship's height offset (plan Ship_Height_Separation).
            Vector3 origin = agent.NavigationPosition;
            origin.y = agent.NavigationHeight;
            destination.y = agent.NavigationHeight;
            destination = PullBackOffHulls(agent, origin, destination);
            var route = new ShipRoute(new[] { ShipRoutePiece.Line(origin, destination) });
            bool isStationary = route.Length <= Mathf.Epsilon;
            Vector3? detour = null;
            bool isShipBlocked = false;
            if (!isStationary)
                route = DetourShips(agent, forward, origin, destination, clearance, mapRange, route, out detour,
                    out isShipBlocked);
            float turnDuration = isStationary || Vector3.Angle(forward, route.InitialTangent) <= 1f
                ? 0f : ShipRotationKinematics.CalculateTurnDuration(Quaternion.LookRotation(forward, Vector3.up),
                    route.InitialTangent, agent.NavigationRotationSpeed);
            if (reserveAsPending)
                _destinationRegistry.ReservePendingFinalPosition(registrationId, ToPoint(destination), requireClearance: false);
            else
                _destinationRegistry.CommitActiveFinalPosition(registrationId, ToPoint(destination), requireClearance: false,
                    isStationary ? (Vector2?)null : ArrivalHeading(route));
            var speedProfile = new ShipRouteSpeedProfile(route, agent.NavigationSpeed,
                agent.NavigationRotationSpeed, turnDuration > 0f ? 0f : agent.NavigationCurrentSpeed);
            // Turning plans must reach the component's brake/replan branch even during pursuit.
            return new ShipNavigationPlan(route, destination, detour, turnDuration, speedProfile,
                isStationary, reserveAsPending, isShipBlocked);
        }

        /// <summary>
        /// A ship that ignores the map still goes round other ships' hulls (battle 2026-12-13 12:50: Home One and MC80
        /// Independence, both <see cref="IShipNavigationAgent.IgnoresMapObstacles"/>, flew straight through each other).
        /// The detour is built on a graph without map obstacles; nothing in the way → <paramref name="line"/> as before.
        /// </summary>
        private ShipRoute DetourShips(IShipNavigationAgent agent, Vector3 forward, Vector3 origin, Vector3 destination,
            float clearance, Vector2Range mapRange, ShipRoute line, out Vector3? detour, out bool isShipBlocked)
        {
            detour = null;
            isShipBlocked = false;
            CollectShipBlockers(agent, destination);
            if (_shipBlockers.Count == 0)
            {
                return line;
            }
            IShipPathGraph graph = _cache.GetGraph(Array.Empty<ObstacleContact>(), mapRange, origin, clearance,
                Array.Empty<IHazardSource>());
            float turnRadius = ShipRotationKinematics.CalculateMinimumTurnRadius(Mathf.Max(agent.NavigationSpeed, 0f),
                Mathf.Max(agent.NavigationRotationSpeed, Mathf.Epsilon));
            graph.SetHeading(forward, turnRadius);
            graph.ForgetRouteCorners();
            _waypoints.Clear();
            _waypoints.Add(origin);
            _waypoints.Add(destination);
            bool pivotStart = ShipRoutePlanner.IsPivotStart(forward, destination - origin, turnRadius);
            ShipRoute direct = ShipTangentRouteBuilder.Build(graph, _waypoints, forward, turnRadius, false, default,
                pivotStart);
            ShipRoute route = ShipHullDetours.Build(graph, _waypoints, forward, turnRadius, false, default, pivotStart,
                direct, _shipBlockers, ShipRoutePlanner.DetourHull(agent), out detour, out isShipBlocked);
            if (!ReferenceEquals(route, direct)) return route;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            line.ShipDetours = direct.ShipDetours;
#endif
            return line;
        }

        private ShipNavigationPlan PlanRoute(
            IShipNavigationAgent agent,
            Vector3 forward,
            Vector3 requestedDestination,
            IReadOnlyList<ObstacleContact> obstacleContacts,
            float heightTolerance,
            float clearance,
            Vector2Range mapRange,
            bool preserveCourse,
            bool reserveAsPending)
        {
            int registrationId = GetRegistrationId(agent);
            Vector3 origin = agent.NavigationPosition;
            origin.y = agent.NavigationHeight;
            // The route runs at base height: an offset never changes the contact set (or the cached nav graph).
            BuildNavigationContacts(obstacleContacts, agent.NavigationBaseHullSpan);
            CollectShipBlockers(agent, requestedDestination);

            bool canReuseStationary = preserveCourse && !reserveAsPending;
            ShipNavigationCache.Request request = new ShipNavigationCache.Request(agent, forward,
                requestedDestination, mapRange, heightTolerance, clearance, _destinationRegistry.Version);
            if (canReuseStationary && _cache.TryGetStationary(agent, request, _mapObstacleContacts,
                    out ShipNavigationPlan cachedPlan)) return cachedPlan;
            // Before the ship's own graph: the group search may move a shared graph's origin.
            _groupPath = GetGroupPath(agent, heightTolerance, clearance, mapRange);
            IShipPathGraph pathGraph = _cache.GetGraph(_mapObstacleContacts, mapRange, origin, clearance, _hazards.Sources);
            {
                // An unreachable order is not a failure: the ship heads for the
                // reachable spot closest to what was asked for.
                if (TryPlanNear(agent, registrationId, forward, requestedDestination, requestedDestination,
                        DESTINATION_CANDIDATE_RING_COUNT, pathGraph, heightTolerance, clearance, mapRange,
                        out ShipRoutePlan routePlan, out bool overlapsSlot) ||
                    pathGraph.TryGetNearestReachable(GetFallbackProbe(agent, requestedDestination),
                        agent.NavigationHeight, out Vector3 nearestReachable) &&
                    TryPlanNear(agent, registrationId, forward, nearestReachable, requestedDestination,
                        FALLBACK_CANDIDATE_RING_COUNT, pathGraph, heightTolerance, clearance, mapRange,
                        out routePlan, out overlapsSlot))
                {
                    bool isDeferred = reserveAsPending ||
                        (preserveCourse &&
                         routePlan.TurnDuration > Mathf.Epsilon);
                    if (isDeferred)
                    {
                        _destinationRegistry.ReservePendingFinalPosition(
                            registrationId,
                            ToPoint(routePlan.Destination), requireClearance: !overlapsSlot);
                    }
                    else
                    {
                        _destinationRegistry.CommitActiveFinalPosition(
                            registrationId,
                            ToPoint(routePlan.Destination), requireClearance: !overlapsSlot,
                            ArrivalHeading(routePlan.Route));
                    }

                    var speedProfile = new ShipRouteSpeedProfile(routePlan.Route,
                        agent.NavigationSpeed, agent.NavigationRotationSpeed,
                        routePlan.TurnDuration > 0f ? 0f : agent.NavigationCurrentSpeed);
                    _cache.RemoveStationary(agent);
                    return new ShipNavigationPlan(
                        destination: routePlan.Destination,
                        detour: routePlan.Detour,
                        route: routePlan.Route,
                        turnDuration: routePlan.TurnDuration,
                        speedProfile: speedProfile,
                        isStationary: false,
                        isDeferred: isDeferred,
                        isShipBlocked: routePlan.IsShipBlocked);
                }
            }

            if (!preserveCourse)
            {
                _destinationRegistry.Stop(registrationId);
            }

            ShipRoute stationaryRoute = new ShipRoute(new[]
            {
                new ShipRoutePiece(origin, Mathf.Atan2(forward.x, forward.z), 0f, 0f)
            });
            ShipNavigationPlan stationaryPlan = new ShipNavigationPlan(
                destination: origin,
                detour: null,
                route: stationaryRoute,
                turnDuration: 0f,
                movementDuration: 0f,
                isStationary: true,
                isDeferred: preserveCourse || reserveAsPending);
            if (canReuseStationary) _cache.StoreStationary(agent, request, _mapObstacleContacts, stationaryPlan);
            else _cache.RemoveStationary(agent);
            return stationaryPlan;
        }

        // Destination candidates ring out from the center; reachability of each is
        // answered by the cached graph regions, so failures cost no search.
        // Each ring is tried from the slot facing the ship outward and the first routable
        // slot wins, so a blocked order ends on the ship's side of the obstacle.
        // A substitute spot farther from the requested point than the ship already is gets skipped: with the ship
        // closer than the ring spacing, the slot "on the ship's side" lies behind it, and the ship turned around
        // and flew away from the point it was sent to (battle 2026-11-30: attack approach legs, 76 back for 129 ahead).
        private bool TryPlanNear(
            IShipNavigationAgent agent,
            int registrationId,
            Vector3 forward,
            Vector3 center,
            Vector3 requestedDestination,
            int ringCount,
            IShipPathGraph pathGraph,
            float heightTolerance,
            float clearance,
            Vector2Range mapRange,
            out ShipRoutePlan routePlan,
            out bool overlapsSlot)
        {
            using (BattleProfilerMarkers.NavigationCandidates.Auto())
            {
                // The point and the slots toward the ship first; then the same even onto another ship's slot; only then
                // the slots round the side. An attack approach point next to a mate's slot sent an ISD 390 units
                // sideways from the station (battle 2026-12-11 21:50); the slots round the side stay for map obstacles.
                overlapsSlot = false;
                if (TryPlanNearCandidates(agent, registrationId, forward, center, requestedDestination, ringCount,
                        pathGraph, heightTolerance, clearance, mapRange, CandidatePass.Toward, out routePlan))
                    return true;
                overlapsSlot = true;
                if (TryPlanNearCandidates(agent, registrationId, forward, center, requestedDestination, ringCount,
                        pathGraph, heightTolerance, clearance, mapRange, CandidatePass.TowardOverSlots, out routePlan))
                    return true;
                overlapsSlot = false;
                return TryPlanNearCandidates(agent, registrationId, forward, center, requestedDestination, ringCount,
                    pathGraph, heightTolerance, clearance, mapRange, CandidatePass.Side, out routePlan);
            }
        }

        // Which destination candidates one pass of TryPlanNear tries.
        private enum CandidatePass
        {
            // The point and the ring slots within 45° of the one facing the ship, clear of other ships' slots.
            Toward,
            // The same, onto another ship's slot if need be (never sideways for a slot).
            TowardOverSlots,
            // The other ring slots, clear of other ships' slots.
            Side
        }

        private bool TryPlanNearCandidates(
            IShipNavigationAgent agent,
            int registrationId,
            Vector3 forward,
            Vector3 center,
            Vector3 requestedDestination,
            int ringCount,
            IShipPathGraph pathGraph,
            float heightTolerance,
            float clearance,
            Vector2Range mapRange,
            CandidatePass pass,
            out ShipRoutePlan routePlan)
        {
            Vector3 origin = agent.NavigationPosition;
            float distanceToRequest = PlanarGeometry.DistanceSquared(origin, requestedDestination);
            bool isFallbackCenter = center != requestedDestination;
            float candidateSpacing = agent.NavigationRadius * 2f;
            float facingAngle = Mathf.Atan2(origin.z - center.z, origin.x - center.x);
            routePlan = default;
            for (int candidateIndex = 0;
                 candidateIndex <= ringCount * DESTINATION_CANDIDATES_PER_RING;
                 candidateIndex++)
            {
                // Slots 0, +1, -1 of a ring: within 45° of the one facing the ship.
                bool isToward = candidateIndex == 0 ||
                    (candidateIndex - 1) % DESTINATION_CANDIDATES_PER_RING <= TOWARD_SLOTS;
                if (isToward != (pass != CandidatePass.Side)) continue;
                Vector3 candidate = GetDestinationCandidate(
                    center,
                    candidateSpacing,
                    facingAngle,
                    candidateIndex);
                candidate = ShipAvoidancePlanner.ClampToMap(
                    candidate,
                    mapRange,
                    clearance);
                // Only the requested point snaps to the edge of the obstacle it lands in
                // (24 edge points, each checked against every contact). A ring slot inside
                // an obstacle is simply skipped: the rings already search outward for open
                // water, and snapping every slot made one plan cost several milliseconds.
                Vector3 destination = candidate;
                destination.y = agent.NavigationHeight;
                if (candidateIndex == 0)
                {
                    ShipAvoidancePlanner.TryResolveDestination(
                        candidate,
                        origin,
                        _mapObstacleContacts,
                        agent.NavigationHeight,
                        heightTolerance,
                        clearance,
                        mapRange,
                        out destination);
                }

                if ((candidateIndex > 0 || isFallbackCenter) &&
                    (PlanarGeometry.DistanceSquared(destination, requestedDestination) >= distanceToRequest ||
                     IsSwappedBehindTheBow(origin, forward, requestedDestination, destination)))
                {
                    continue;
                }

                // Over slots: only the candidates the first pass refused for another ship's slot.
                bool clearOfSlots = _destinationRegistry.HasClearance(registrationId, ToPoint(destination), clearance);
                if (!ShipAvoidancePlanner.IsPointClear(
                        destination,
                        _mapObstacleContacts,
                        agent.NavigationHeight,
                        heightTolerance,
                        clearance) ||
                    clearOfSlots == (pass == CandidatePass.TowardOverSlots) ||
                    pathGraph.IsKnownUnreachable(destination))
                {
                    continue;
                }

                // Over a slot's circle, never onto the hull itself: two ships sent to one blocked point got the same
                // destination and stood stacked for minutes (battle 2026-12-14 12:17, 12 % of the overlap time).
                if (pass == CandidatePass.TowardOverSlots && IsOnAnotherHull(agent, origin, destination)) continue;

                ShipRoutePlan candidatePlan;
                using (BattleProfilerMarkers.NavigationRouteBuild.Auto())
                {
                    candidatePlan = ShipRoutePlanner.Build(
                        agent,
                        forward,
                        destination,
                        _mapObstacleContacts,
                        pathGraph,
                        _waypoints,
                        heightTolerance,
                        clearance,
                        registrationId,
                        _shipBlockers,
                        _groupPath);
                }

                if (!candidatePlan.IsStationary)
                {
                    routePlan = candidatePlan;
                    return true;
                }
            }

            return false;
        }

        public void Register(
            IShipNavigationAgent agent,
            Vector3 initialFinalPosition)
        {
            if (agent == null)
            {
                throw new ArgumentNullException(nameof(agent));
            }

            if (_registrationIds.ContainsKey(agent))
            {
                throw new InvalidOperationException(
                    "The ship navigation agent is already registered.");
            }

            var ship = agent as IShipAvoidanceAgent;
            int registrationId = _destinationRegistry.Register(
                () => ToPoint(agent.NavigationPosition),
                agent.NavigationRadius,
                () => agent.NavigationHullSpan,
                agent.NavigationBaseHullSpan,
                ToPoint(initialFinalPosition),
                ship != null ? ship.HullHalfLength : 0f,
                ship != null ? ship.HullHalfWidth : 0f,
                () => CurrentHeading(ship));
            _registrationIds.Add(agent, registrationId);
            _avoidance.Register(registrationId, agent);
        }

        // Null: still in its hyperspace jump.
        private static Vector2? CurrentHeading(IShipAvoidanceAgent ship) =>
            ship.TryGetAvoidanceState(out ShipAvoidanceState state) ? Direction(Planar(state.Forward)) : (Vector2?)null;

        private static Vector2 ArrivalHeading(ShipRoute route) =>
            Direction(Planar(route.Pieces[route.Pieces.Count - 1].EndTangent));

        public void Unregister(IShipNavigationAgent agent)
        {
            _cache.RemoveStationary(agent);
            int registrationId = GetRegistrationId(agent);
            _avoidance.Unregister(registrationId);
            _destinationRegistry.Unregister(registrationId);
            _registrationIds.Remove(agent);
        }

        public void Stop(IShipNavigationAgent agent)
        {
            _cache.RemoveStationary(agent);
            _destinationRegistry.Stop(GetRegistrationId(agent));
        }

        public void CancelPendingDestination(IShipNavigationAgent agent)
        {
            _destinationRegistry.CancelPendingFinalPosition(
                GetRegistrationId(agent));
        }

        public bool IsPositionClear(Vector3 position, float navigationRadius, bool includeReservations = true)
        {
            BuildNavigationContacts(Array.Empty<ObstacleContact>(), ShipHullSpan.Unbounded);
            return ShipAvoidancePlanner.IsPointClear(position, _mapObstacleContacts,
                       position.y, 0f, navigationRadius) &&
                   (!includeReservations || _destinationRegistry.HasClearance(
                ToPoint(position),
                navigationRadius));
        }

        public bool IsReachable(Vector3 from, Vector3 to, float clearance, ShipHullSpan hullSpan,
            Vector2Range mapRange)
        {
            BuildNavigationContacts(Array.Empty<ObstacleContact>(), hullSpan);
            return _cache.GetGraph(_mapObstacleContacts, mapRange, from, clearance, _hazards.Sources).IsReachable(to);
        }

        public void FillReachability(Vector3 from, Vector3[] positions, bool[] reachable, float clearance,
            ShipHullSpan hullSpan, Vector2Range mapRange)
        {
            BuildNavigationContacts(Array.Empty<ObstacleContact>(), hullSpan);
            IShipPathGraph graph = _cache.GetGraph(_mapObstacleContacts, mapRange, from, clearance, _hazards.Sources);
            graph.FillReachability(positions, reachable);
        }

        public bool TryFillReachability(Vector3 from, Vector3[] positions, bool[] reachable, float clearance,
            ShipHullSpan hullSpan, Vector2Range mapRange, bool forceRefresh)
        {
            BuildNavigationContacts(Array.Empty<ObstacleContact>(), hullSpan);
            IShipPathGraph graph = _cache.GetGraph(_mapObstacleContacts, mapRange, from, clearance, _hazards.Sources);
            return graph.TryFillReachability(positions, reachable, forceRefresh);
        }

        public bool IsPositionClear(
            IShipNavigationAgent agent,
            Vector3 position,
            float navigationRadius)
        {
            if (agent.IgnoresMapObstacles) return true;
            return _destinationRegistry.HasClearance(
                GetRegistrationId(agent),
                ToPoint(position),
                navigationRadius);
        }

        public bool CanStopAt(
            IShipNavigationAgent agent,
            Vector3 position,
            float navigationRadius)
        {
            return _destinationRegistry.HasStopClearance(
                GetRegistrationId(agent),
                ToPoint(position),
                navigationRadius);
        }

        public bool TryFindStopSpot(IShipNavigationAgent agent, Vector3 forward, float navigationRadius,
            out Vector3 spot)
        {
            spot = default;
            int registrationId = GetRegistrationId(agent);
            Vector3 origin = agent.NavigationPosition;
            Vector3 bow = PlanarGeometry.NormalizeDirection(forward, Vector3.forward);
            float step = Mathf.Min(agent.NavigationRadius, MAX_STOP_SPOT_REACH / STOP_SPOT_RINGS);
            for (int ring = 1; ring <= STOP_SPOT_RINGS; ring++)
            {
                // Straight ahead first, then half the arc and the full arc to either side.
                for (int bearing = 0; bearing < STOP_SPOT_BEARINGS; bearing++)
                {
                    float angle = STOP_SPOT_HALF_ARC * 0.5f * ((bearing + 1) / 2) * (bearing % 2 == 1 ? 1f : -1f);
                    Vector3 candidate = origin + Quaternion.AngleAxis(angle, Vector3.up) * bow * (ring * step);
                    if (!_mapRange.IsInRange(Planar(candidate)) ||
                        !_destinationRegistry.HasStopClearance(registrationId, ToPoint(candidate), navigationRadius))
                    {
                        continue;
                    }
                    spot = candidate;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Route blockers (plan Ship_Speed_Planning_SIPP; with speed planning on): ships on the hull's layer a new route
        /// must not run through, as hull boxes (T1). Parked ships stay put; ships of other orders in flight are tested
        /// where they will be (T4: their speed plan, else their route at route speed) and then park on their slot;
        /// oncoming ones are passed keeping right. Ships of the same order count too; the route planner leaves them out
        /// only when both fly lanes of one group path (T7).
        /// </summary>
        /// <summary>
        /// T7 (plan Ship_Speed_Planning_SIPP): the center path of the agent's group order, searched by the group's first
        /// ship to plan and shared by its mates. Null: no group, or the center line is straight (own routes are the
        /// lanes then), or no path was found.
        /// </summary>
        private Vector3[] GetGroupPath(IShipNavigationAgent agent, float heightTolerance, float clearance,
            Vector2Range mapRange)
        {
            if (!(agent is IShipAvoidanceAgent ship) || ship.OrderGroup == 0 || !ship.OrderFormation.IsSet)
            {
                return null;
            }
            if (_groupPaths.TryGet(ship.OrderGroup, out Vector3[] path))
            {
                return path;
            }
            path = FindGroupPath(agent.NavigationHeight, ship.OrderFormation, heightTolerance, clearance, mapRange);
            _groupPaths.Store(ship.OrderGroup, path);
            return path;
        }

        private Vector3[] FindGroupPath(float height, ShipGroupFormation formation, float heightTolerance,
            float clearance, Vector2Range mapRange)
        {
            var from = new Vector3(formation.From.x, height, formation.From.z);
            var to = new Vector3(formation.To.x, height, formation.To.z);
            float margin = Mathf.Ceil(formation.Radius / GROUP_CLEARANCE_STEP) * GROUP_CLEARANCE_STEP;
            float wide = margin <= MAX_GROUP_CLEARANCE_MARGIN ? clearance + margin : clearance;
            if (ShipAvoidancePlanner.IsSegmentClear(from, to, _mapObstacleContacts, height, heightTolerance, wide,
                    allowEscape: true))
            {
                return null;
            }
            if (!TryFindGroupPath(from, to, height, wide, mapRange) &&
                (wide <= clearance || !TryFindGroupPath(from, to, height, clearance, mapRange)))
            {
                return null;
            }
            return _groupWaypoints.Count >= 3 ? _groupWaypoints.ToArray() : null;
        }

        private bool TryFindGroupPath(Vector3 from, Vector3 to, float height, float clearance, Vector2Range mapRange)
        {
            IShipPathGraph graph = _cache.GetGraph(_mapObstacleContacts, mapRange, from, clearance, _hazards.Sources);
            graph.SetHeading(to - from, 0f);
            return graph.TryFindPath(to, height, _groupWaypoints);
        }

        // Base spans on both sides: routes run and ships park at base height; a passing height shift must not make
        // routes flicker.
        private void CollectShipBlockers(IShipNavigationAgent agent, Vector3 destination)
        {
            _shipBlockers.Clear();
            if (!_avoidance.IsEnabled) return;
            ShipHullSpan span = agent.NavigationBaseHullSpan;
            Vector2 origin = Planar(agent.NavigationPosition);
            Vector2 heading = Planar(destination) - origin;
            heading = heading.sqrMagnitude > Mathf.Epsilon ? heading.normalized : Vector2.zero;
            int order = agent is IShipAvoidanceAgent self ? self.OrderGroup : 0;
            float now = _clock.Elapsed;
            foreach (KeyValuePair<IShipNavigationAgent, int> registration in _registrationIds)
            {
                IShipNavigationAgent other = registration.Key;
                if (ReferenceEquals(other, agent) || !span.Overlaps(other.NavigationBaseHullSpan)) continue;
                Vector2 at = Planar(other.NavigationPosition);
                if (!(other is IShipAvoidanceAgent ship))
                {
                    // A navigation agent outside speed planning: a square of its navigation radius.
                    float radius = other.NavigationRadius;
                    _shipBlockers.Add(new ShipRouteBlocker(new ShipHullBox(at, Vector2.up, radius, radius), false));
                    continue;
                }
                if (!ship.TryGetAvoidanceState(out ShipAvoidanceState state)) continue;
                // T0: a group mate still waiting for its queued plan is about to leave and is no obstacle; its own plan
                // comes later and sees this ship's route. A mate that stands (stopped to fire, arrived) is a parked hull
                // like any other: mates behind it flew into it (battle 2026-12-14 12:17, 15 % of the overlap time).
                bool isMate = order != 0 && ship.OrderGroup == order;
                if (isMate && state.HasQueuedPlan) continue;
                var hull = new ShipHullBox(at, Direction(Planar(state.Forward)), ship.HullHalfLength, ship.HullHalfWidth);
                if (state.Route == null || !state.IsFlying && !isMate)
                {
                    _shipBlockers.Add(new ShipRouteBlocker(hull, false));
                    continue;
                }
                // T4: a flying ship where it will be when this ship gets there; it then parks on its slot (route end).
                ShipRoute route = state.Route;
                Vector2 course = Planar(route.Pieces[route.Pieces.Count - 1].End) - at;
                bool oncoming = course.sqrMagnitude > Mathf.Epsilon &&
                    Vector2.Dot(heading, course.normalized) < -ONCOMING_COSINE;
                // A mate with a route is on its way even while it turns onto it. Routes that ignored flying mates ran
                // round the same map corners and merged for good (battle 2026-12-19 15:28, 3,148 pair-seconds).
                if (isMate)
                {
                    _shipBlockers.Add(ShipRouteBlocker.Mate(hull, route, state.RouteDistance, state.RouteSpeed,
                        oncoming));
                    continue;
                }
                _shipBlockers.Add(_avoidance.TryGetPlan(registration.Value, route, out ShipSpeedProfile plan,
                        out float plannedAt)
                    ? ShipRouteBlocker.Planned(hull, plan, now - plannedAt, state.RouteSpeed, oncoming)
                    : ShipRouteBlocker.Flying(hull, route, state.RouteDistance, state.RouteSpeed, oncoming));
            }
        }

        /// <summary>
        /// Whether the own hull parked on <paramref name="destination"/> touches another ship's hull: where that ship
        /// stands, or where it parks at the end of its route. The own heading is the line from
        /// <paramref name="origin"/>; a route that bends arrives on another one. A ship about to leave its spot (its
        /// plan waits in the queue) does not count. Only with speed planning on. Base spans on both sides: ships park at
        /// base height.
        /// </summary>
        private bool IsOnAnotherHull(IShipNavigationAgent agent, Vector3 origin, Vector3 destination)
        {
            if (!_avoidance.IsEnabled) return false;
            ShipHullSpan span = agent.NavigationBaseHullSpan;
            Vector2 point = Planar(destination);
            Vector2 heading = Direction(point - Planar(origin));
            ShipHullBox own = agent is IShipAvoidanceAgent self
                ? new ShipHullBox(point, heading, self.HullHalfLength, self.HullHalfWidth)
                : new ShipHullBox(point, heading, agent.NavigationRadius, agent.NavigationRadius);
            foreach (KeyValuePair<IShipNavigationAgent, int> registration in _registrationIds)
            {
                IShipNavigationAgent other = registration.Key;
                if (ReferenceEquals(other, agent) || !span.Overlaps(other.NavigationBaseHullSpan)) continue;
                if (!(other is IShipAvoidanceAgent ship) || !ship.TryGetAvoidanceState(out ShipAvoidanceState state))
                    continue;
                Vector2 center = Planar(other.NavigationPosition);
                Vector2 forward = Direction(Planar(state.Forward));
                if (state.Route != null)
                {
                    ShipRoutePiece last = state.Route.Pieces[state.Route.Pieces.Count - 1];
                    center = Planar(last.End);
                    forward = Direction(Planar(last.EndTangent));
                }
                else if (state.HasQueuedPlan)
                {
                    continue;
                }
                var parked = new ShipHullBox(center, forward, ship.HullHalfLength, ship.HullHalfWidth);
                if (ShipHullBox.Overlaps(own, parked)) return true;
            }
            return false;
        }

        /// <summary>
        /// A ship that ignores the map takes the point it is sent to without a slot search. A point on another ship's
        /// hull is moved back along the line to the ship, to the first spot off every hull (Home One was sent onto
        /// the Viscount's slot, battle 2026-12-14 12:17). No spot on the line: the ship stays where it is.
        /// </summary>
        private Vector3 PullBackOffHulls(IShipNavigationAgent agent, Vector3 origin, Vector3 destination)
        {
            if (!IsOnAnotherHull(agent, origin, destination)) return destination;
            Vector3 back = origin - destination;
            float length = back.magnitude;
            float step = Mathf.Max(agent is IShipAvoidanceAgent ship ? ship.HullHalfWidth : agent.NavigationRadius,
                MIN_PULL_BACK_STEP);
            for (float distance = step; distance < length; distance += step)
            {
                Vector3 candidate = destination + back * (distance / length);
                if (!IsOnAnotherHull(agent, origin, candidate)) return candidate;
            }
            return origin;
        }

        private static Vector2 Direction(Vector2 vector) =>
            vector.sqrMagnitude > Mathf.Epsilon ? vector.normalized : Vector2.up;

        private static Vector2 Planar(Vector3 point) => new Vector2(point.x, point.z);

        // Obstacles whose vertical extent misses the hull are dropped: a ship flying
        // wholly below (or above) an asteroid field or station passes it.
        private void BuildNavigationContacts(
            IReadOnlyList<ObstacleContact> radarContacts,
            ShipHullSpan hullSpan)
        {
            _mapObstacleContactProvider.CopyContacts(_mapObstacleContacts);
            int retained = 0;
            for (int i = 0; i < _mapObstacleContacts.Count; i++)
            {
                ObstacleContact contact = _mapObstacleContacts[i];
                if (!contact.IsShip && IsAtHullHeight(contact, hullSpan))
                    _mapObstacleContacts[retained++] = contact;
            }
            _mapObstacleContacts.RemoveRange(retained, _mapObstacleContacts.Count - retained);
            for (int i = 0; i < radarContacts.Count; i++)
            {
                ObstacleContact contact = radarContacts[i];
                if (!contact.IsShip && IsAtHullHeight(contact, hullSpan))
                {
                    AddContactIfUnique(contact);
                }
            }
        }

        private static bool IsAtHullHeight(ObstacleContact contact, ShipHullSpan hullSpan)
        {
            return hullSpan.Overlaps(new ShipHullSpan(contact.Bottom, contact.Top));
        }

        private void AddContactIfUnique(ObstacleContact contact)
        {
            if (!ContainsEquivalentContact(contact))
            {
                _mapObstacleContacts.Add(contact);
            }
        }

        private bool ContainsEquivalentContact(ObstacleContact contact)
        {
            for (int i = 0; i < _mapObstacleContacts.Count; i++)
            {
                ObstacleContact existing = _mapObstacleContacts[i];
                if (existing.Position == contact.Position &&
                    Mathf.Approximately(existing.Radius, contact.Radius) &&
                    existing.IsShip == contact.IsShip)
                {
                    return true;
                }
            }

            return false;
        }

        private int GetRegistrationId(IShipNavigationAgent agent)
        {
            if (agent == null)
            {
                throw new ArgumentNullException(nameof(agent));
            }

            if (!_registrationIds.TryGetValue(agent, out int registrationId))
            {
                throw new InvalidOperationException(
                    "The ship navigation agent is not registered.");
            }

            return registrationId;
        }

        // The searched rings ran out; the nearest reachable spot is looked up from the outer slot facing the
        // ship, so a blocked order still ends on the ship's side instead of wherever the grid is open.
        private static Vector3 GetFallbackProbe(IShipNavigationAgent agent, Vector3 requestedDestination)
        {
            Vector3 towardShip = agent.NavigationPosition - requestedDestination;
            towardShip.y = 0f;
            if (towardShip.sqrMagnitude <= Mathf.Epsilon) return requestedDestination;
            return requestedDestination + towardShip.normalized *
                (agent.NavigationRadius * 2f * DESTINATION_CANDIDATE_RING_COUNT);
        }

        // S3 (battle 2026-11-30 17:32: 15 swaps): a substitute closer to the requested point can still lie behind the
        // bow while the point lies ahead of it; the ship pivoted its stern toward the fight for a short hop.
        internal static bool IsSwappedBehindTheBow(Vector3 origin, Vector3 forward, Vector3 requestedDestination,
            Vector3 substitute) =>
            forward.x * (requestedDestination.x - origin.x) + forward.z * (requestedDestination.z - origin.z) >= 0f &&
            forward.x * (substitute.x - origin.x) + forward.z * (substitute.z - origin.z) < 0f;

        // Slots alternate outward from the one facing the ship: 0, +1, -1, +2, -2, ...
        private static Vector3 GetDestinationCandidate(
            Vector3 requestedDestination,
            float spacing,
            float facingAngle,
            int candidateIndex)
        {
            if (candidateIndex == 0)
            {
                return requestedDestination;
            }

            int ring = (candidateIndex - 1) / DESTINATION_CANDIDATES_PER_RING + 1;
            int slot = (candidateIndex - 1) % DESTINATION_CANDIDATES_PER_RING;
            int offset = (slot + 1) / 2 * (slot % 2 == 1 ? 1 : -1);
            float angle = facingAngle + offset * Mathf.PI * 2f / DESTINATION_CANDIDATES_PER_RING;
            return requestedDestination + new Vector3(
                Mathf.Cos(angle) * spacing * ring,
                0f,
                Mathf.Sin(angle) * spacing * ring);
        }
    }
}
