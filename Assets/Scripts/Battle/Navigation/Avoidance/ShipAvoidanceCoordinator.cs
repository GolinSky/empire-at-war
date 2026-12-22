using System;
using System.Collections.Generic;
using System.Diagnostics;
using Unity.Profiling;
using UnityEngine;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Globalization;
using EmpireAtWar.Platform.Diagnostics;
#endif

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// Speed planning around moving ships (plan Ship_Speed_Planning_SIPP): every <see cref="SNAPSHOT_INTERVAL"/> each
    /// flying ship keeps its route and gets a speed profile along it from <see cref="ShipSpeedPlanner"/> (SIPP-IP),
    /// planned in priority order (larger hulls first) around the hulls of every ship that planned before it and of every
    /// ship that does not plan. Ships never turn for avoidance. Host only, synchronous, deterministic.
    /// </summary>
    internal sealed class ShipAvoidanceCoordinator : IDisposable
    {
        // The spacing snapshot interval, reused: plans are redone this often.
        internal const float SNAPSHOT_INTERVAL = 0.2f;
        private const float QUARTER_TURN_DEGREES = 90f;
        // O1: ships within this many own window distances count as "around" a held ship (an oncoming ship of equal speed
        // closes the gap twice as fast).
        private const float NEARBY_WINDOWS = 2f;
        // O3: a ship is due on one planning tick in this many (every 0.6 s), at once on a new route or a stop near it.
        internal const int STAGGER_SLICES = 3;
        // M6: searches per planning tick at most; the other due ships fly on and search on a later tick. A count, not a
        // time budget, so the same inputs give the same plans. Trade-off (Editor, battle 2026-12-19 15:28): a search costs
        // ~0.35 ms and 80 planning ships had ~27 due per tick (~10 ms); 10 keeps a tick near 3.5 ms, but each of 80 ships
        // then re-plans only every ~1.6 s. Tune on a player build (columns searches, searchesOwed of _avoidance.csv).
        internal const int MAX_SEARCHES_PER_TICK = 10;
        // Entry.OwedSince of a ship that is owed no search (planning ticks count from 1).
        private const int NOT_OWED = 0;
        // O4 band bounds: a reserved hull is stretched by at most this many plan ticks of flight (half a sample of
        // ShipReservationTable.SAMPLE_TICKS either way), and route bounds by this share of their size for the arcs
        // between route samples.
        private const float SAMPLE_SWEEP_TICKS = 0.5f * ShipReservationTable.SAMPLE_TICKS;
        private const float ROUTE_BOUNDS_SLACK = 0.01f;
        // Route ends this close are one destination: a rebuild to it was asked already.
        private const float SAME_END_DISTANCE = 1f;
        // Entity id of a navigation agent that is not an avoidance agent (telemetry and the height tie-break).
        private const long NO_ENTITY_ID = -1L;
        private static readonly ProfilerMarker _planMarker = new ProfilerMarker("Battle.Avoidance.Plan");
        private static readonly ShipHeightSeparationResult _released =
            new ShipHeightSeparationResult(0f, ShipHeightOutcome.Released, -1, 0f);
        // Cached: a method group would allocate a delegate per sort.
        private static readonly Comparison<Entry> _longestOwedFirst = CompareOwed;
        private readonly Dictionary<int, Entry> _entries = new Dictionary<int, Entry>();
        private readonly List<Entry> _order = new List<Entry>();
        private readonly List<ShipAvoidanceDebugShip> _debugShips = new List<ShipAvoidanceDebugShip>();
        private readonly ShipReservationTable _table = new ShipReservationTable();
        private readonly ShipRerouteWatch _reroutes = new ShipRerouteWatch();
        private readonly ShipPlanningGrid _grid = new ShipPlanningGrid();
        private readonly List<Entry> _stops = new List<Entry>();
        private readonly ShipSpeedPlanBatch _batch = new ShipSpeedPlanBatch();
        private readonly ShipPlanningBand _band = new ShipPlanningBand();
        private readonly List<Member> _members = new List<Member>();
        private int _tick;
        // The managed planner: JOB-11 fallback for non-finite input (O4 plans in Burst).
        private readonly ShipSpeedPlanner _planner;
        // O4: the longest planning tick of any ship this tick (band bounds of sample sweeps).
        private float _maxTickSeconds;
        private int _holds;
        private int _traffic;
        // M6, this tick: ships competing for a search, searches run, and searches nobody competed for.
        private readonly List<Entry> _due = new List<Entry>();
        private int _searches;
        private int _spareSearches;
        private float _nextPlan;
        private float _planTime;
        // Plan Ship_Height_Separation: the assignment, its inputs (placed ships, same order as their entries), the raw
        // map contacts, and whether any ship still holds a target.
        private readonly IMapObstacleContactProvider _mapObstacles;
        private readonly ShipHeightSeparation _heightSeparation = new ShipHeightSeparation();
        private readonly List<ShipHeightSeparationShip> _heightShips = new List<ShipHeightSeparationShip>();
        private readonly List<Entry> _heightEntries = new List<Entry>();
        private readonly List<ObstacleContact> _mapContacts = new List<ObstacleContact>();
        private bool _hasHeightTargets;

        public ShipAvoidanceCoordinator(IMapObstacleContactProvider mapObstacles)
        {
            _mapObstacles = mapObstacles;
            _planner = new ShipSpeedPlanner(_table);
        }

        // On by default (user, 2026-12-11 after battle 22:15); the cheat can turn it off for A/B battles.
        public bool IsEnabled { get; set; } = true;
        /// <summary>Height separation (plan Ship_Height_Separation), on by default (user, 2026-12-22 after the scripted
        /// scenario runs); the cheat can turn it off for A/B battles. Off: shifted ships get target 0 once, then
        /// nothing of it runs.</summary>
        public bool IsHeightSeparationEnabled { get; set; } = true;
        /// <summary>Debug cheat: when set, every tick draws every registered ship's hull box (live pose).</summary>
        public IShipAvoidanceDebugView DebugView { get; set; }
        /// <summary>Running counts: plans made, and searches without a safe timing (the ship flew on; the log file keeps
        /// its old name, <c>_avoidance_holds.csv</c>).</summary>
        public int Plans { get; private set; }
        public int Holds { get; private set; }
        /// <summary>Running count of route rebuilds asked for (T6).</summary>
        public int Reroutes { get; private set; }
        /// <summary>Running count of failed searches not repeated (O1).</summary>
        public int Repeats { get; private set; }
        /// <summary>Running count of plans kept on a tick the ship was not due (O3) or had to wait (M6).</summary>
        public int Kept { get; private set; }
        /// <summary>Running count of searches run (M6: at most <see cref="MAX_SEARCHES_PER_TICK"/> per planning tick).</summary>
        public int Searches { get; private set; }
        /// <summary>Ships due on the last planning tick that still wait for their search (M6).</summary>
        public int SearchesOwed { get; private set; }

        public void Register(int id, IShipNavigationAgent agent)
        {
            var entry = new Entry(id, agent);
            _entries.Add(id, entry);
            // Loaded while shifted: the saved offset is its target until the next assignment (or the toggle-off release).
            if (entry.Avoidance != null && entry.Avoidance.HeightOffsetTarget != 0f)
            {
                entry.HeightTarget = entry.Avoidance.HeightOffsetTarget;
                entry.HeightShiftStart = _planTime;
                _hasHeightTargets = true;
            }
            RecordShip(entry);
        }

        /// <summary>
        /// T4: ship <paramref name="id"/>'s plan from the last planning tick when it still flies
        /// <paramref name="route"/>, and the tick's time (route building tests it where the plan puts it).
        /// </summary>
        public bool TryGetPlan(int id, ShipRoute route, out ShipSpeedProfile profile, out float plannedAt)
        {
            profile = null;
            plannedAt = 0f;
            if (!_entries.TryGetValue(id, out Entry entry) || entry.Profile == null || entry.Profile.Route != route)
                return false;
            profile = entry.Profile;
            plannedAt = entry.PlannedAt;
            return true;
        }
        public void Unregister(int id)
        {
            _entries.Remove(id);
            _reroutes.Forget(id);
        }

        public void Tick(float now)
        {
            if (now >= _nextPlan && _entries.Count > 0)
            {
                _nextPlan = now + SNAPSHOT_INTERVAL;
                _planTime = now;
                using (_planMarker.Auto()) Replan();
                // Telemetry only, outside the plan marker and the planMs window.
                Record();
            }
            if (DebugView != null) DrawDebug();
        }

        public void Dispose()
        {
            DebugView?.Hide();
            _batch.Dispose();
        }

        private void Replan()
        {
            long start = Stopwatch.GetTimestamp();
            _order.Clear();
            _stops.Clear();
            _table.Clear();
            _batch.Clear();
            _reroutes.Begin();
            _tick++;
            foreach (Entry entry in _entries.Values)
            {
                Read(entry);
                if (!entry.IsPlaced) continue;
                WatchRoutes(entry);
                if (entry.Plans) _order.Add(entry);
                // O3: stopped since last tick: ships around it plan again now.
                else if (entry.WasPlanning) _stops.Add(entry);
                // Not planning: every ship, larger ones too, plans around its pose.
                if (!entry.Plans) _table.ReserveStanding(entry.Id, entry.Box, entry.Span);
            }
            _reroutes.Commit();
            // Rule 3: larger hulls plan first and keep their speed; smaller ones time around them.
            _maxTickSeconds = 0f;
            foreach (Entry entry in _order)
            {
                entry.Window = Window(entry.Agent.NavigationRotationSpeed, entry.State.Acceleration,
                    entry.State.RouteSpeed);
                _maxTickSeconds = Mathf.Max(_maxTickSeconds,
                    ShipSpeedPlanner.TickSeconds(entry.State.RouteSpeed, entry.State.Acceleration));
            }
            // O2: every placed ship's reach this tick (window distance for planning ships, the hull for standing ones).
            _grid.Clear();
            foreach (Entry entry in _entries.Values)
            {
                if (!entry.IsPlaced) continue;
                float reach = entry.Box.BoundingRadius;
                if (entry.Plans) reach += entry.State.RouteSpeed * entry.Window;
                entry.GridIndex = _grid.Add(entry.Box.Center, reach, entry.Span);
            }
            _order.Sort(ComparePriority);
            _holds = 0;
            _traffic = 0;
            _searches = 0;
            SearchesOwed = 0;
            _band.Clear();
            _members.Clear();
            SelectSearches();
            foreach (Entry entry in _order) Classify(entry);
            Flush();
            Holds += _holds;
            Searches += _searches;
            if (IsHeightSeparationEnabled) SeparateHeights();
            else if (_hasHeightTargets) ClearHeightTargets();
            MeasurePlan(start);
        }

        // Plan Ship_Height_Separation: every placed ship's height target from who meets whom this tick.
        private void SeparateHeights()
        {
            _heightShips.Clear();
            _heightEntries.Clear();
            _hasHeightTargets = false;
            foreach (Entry entry in _entries.Values)
            {
                if (!entry.IsPlaced)
                {
                    if (entry.HeightTarget != 0f) ApplyHeight(entry, _released, null);
                    continue;
                }
                _heightEntries.Add(entry);
                _heightShips.Add(HeightShip(entry));
            }
            _mapObstacles.CopyContacts(_mapContacts);
            _heightSeparation.Assign(_heightShips, _mapContacts, _mapObstacles.FloorHeight);
            IReadOnlyList<ShipHeightSeparationResult> results = _heightSeparation.Results;
            for (int i = 0; i < results.Count; i++)
            {
                ShipHeightSeparationResult result = results[i];
                Entry partner = result.PartnerIndex >= 0 ? _heightEntries[result.PartnerIndex] : null;
                ApplyHeight(_heightEntries[i], result, partner);
            }
        }

        // Toggle turned off: every shifted ship glides back to base height, once.
        private void ClearHeightTargets()
        {
            foreach (Entry entry in _entries.Values)
            {
                if (entry.HeightTarget != 0f) ApplyHeight(entry, _released, null);
            }
            _hasHeightTargets = false;
        }

        private void ApplyHeight(Entry entry, in ShipHeightSeparationResult result, Entry partner)
        {
            if (result.Target != entry.HeightTarget)
            {
                entry.HeightTarget = result.Target;
                entry.Avoidance.SetHeightOffsetTarget(result.Target);
            }
            RecordHeight(entry, partner, result);
            if (entry.HeightTarget != 0f) _hasHeightTargets = true;
        }

        private ShipHeightSeparationShip HeightShip(Entry entry)
        {
            IShipNavigationAgent agent = entry.Agent;
            bool isAvoidanceAgent = entry.Avoidance != null;
            float climbRate = isAvoidanceAgent ? entry.Avoidance.ClimbRate : 0f;
            return new ShipHeightSeparationShip
            {
                Id = entry.Id,
                EntityId = isAvoidanceAgent ? entry.Avoidance.EntityId : NO_ENTITY_ID,
                Box = entry.Box,
                HalfLength = entry.HalfLength,
                HalfWidth = entry.HalfWidth,
                BaseSpan = agent.NavigationBaseHullSpan,
                LiveSpan = entry.LiveSpan,
                // Only a flying ship yields: it dives along its path. A standing ship keeps the height it has.
                CanYield = climbRate > 0f && entry.State.IsFlying,
                IsTurning = isAvoidanceAgent && entry.State.IsTurningInPlace,
                Profile = entry.Profile,
                Age = _planTime - entry.PlannedAt,
                ClimbRate = climbRate,
                Target = entry.HeightTarget,
                IgnoresMapObstacles = agent.IgnoresMapObstacles,
                Route = isAvoidanceAgent ? entry.State.Route : null,
                RouteDistance = isAvoidanceAgent ? entry.State.RouteDistance : 0f
            };
        }

        // O4: what the ship does this tick. A search joins the band unless a member's reservation can reach what it
        // reads; then the band is planned first (ShipPlanningBand).
        private void Classify(Entry entry)
        {
            var member = new Member(entry);
            int group = entry.PlanGroup;
            // O2: no other hull can come within reach in its window: it flies free, no search.
            if (entry.IsAlone)
            {
                member.Kind = MemberKind.Free;
            }
            // O3: a ship not due this tick keeps its last plan, reserved where that plan puts it now.
            else if (entry.OwedSince == NOT_OWED)
            {
                member.Kind = MemberKind.Keep;
            }
            else if (!entry.MaySearch && !FailedOnThisRoute(entry))
            {
                member.Kind = Wait(entry);
            }
            else
            {
                ShipAvoidanceState state = entry.State;
                float nearbyRadius = NEARBY_WINDOWS * state.RouteSpeed * entry.Window + entry.Box.BoundingRadius;
                ReadRegion(entry, nearbyRadius, out Vector2 readMin, out Vector2 readMax);
                if (_band.Conflicts(readMin, readMax, entry.Span, group)) Flush();
                member.Nearby = _table.NearbyKey(entry.Id, group, entry.Box.Center, nearbyRadius, entry.Span);
                // O1: no safe timing last tick on this route, same ships around: the search finds none again.
                if (FailedOnThisRoute(entry) && entry.FailedNearby == member.Nearby)
                {
                    member.Kind = MemberKind.Repeat;
                    entry.OwedSince = NOT_OWED;
                }
                else if (!entry.MaySearch && _spareSearches == 0)
                {
                    member.Kind = Wait(entry);
                }
                else
                {
                    if (!entry.MaySearch) _spareSearches--;
                    _searches++;
                    entry.OwedSince = NOT_OWED;
                    member.Request = new ShipSpeedRequest(entry.Id, entry.Box, state.Route, state.RouteDistance,
                        state.Speed, state.RouteSpeed, state.Acceleration, entry.HalfLength, entry.HalfWidth, entry.Span,
                        entry.Window, state.RouteSpeed * SNAPSHOT_INTERVAL, group);
                    if (!IsFinite(member.Request))
                    {
                        // JOB-11: bad numbers stay out of Burst; the managed planner answers now, against the same table.
                        member.Kind = MemberKind.Managed;
                        member.Profile = _planner.Plan(member.Request);
                        member.SawTraffic = _planner.LastSawTraffic;
                        member.Note = member.Profile == null ? DescribeFailure(_planner.LastFailure, _table.LastBlockers) : "";
                    }
                }
            }
            ReserveRegion(entry, out Vector2 reserveMin, out Vector2 reserveMax);
            _band.Add(reserveMin, reserveMax, entry.Span, group);
            _members.Add(member);
        }

        // M6: who may search this tick: of the ships due now or still owed a search, the longest owed first, at most
        // MAX_SEARCHES_PER_TICK. Planning order (rule 3) is not touched.
        private void SelectSearches()
        {
            _due.Clear();
            foreach (Entry entry in _order)
            {
                entry.MaySearch = false;
                entry.IsAlone = !_grid.HasNeighbour(entry.GridIndex);
                if (entry.IsAlone || !entry.WasPlanning) entry.OwedSince = NOT_OWED;
                if (entry.IsAlone) continue;
                if (entry.OwedSince == NOT_OWED)
                {
                    if (!IsDue(entry)) continue;
                    entry.OwedSince = _tick;
                    // Most likely an O1 repeat, which costs no search: it takes a spare one if it needs one after all,
                    // else it queues from the next tick on.
                    if (FailedOnThisRoute(entry)) continue;
                }
                _due.Add(entry);
            }
            if (_due.Count > MAX_SEARCHES_PER_TICK) _due.Sort(_longestOwedFirst);
            int granted = Mathf.Min(_due.Count, MAX_SEARCHES_PER_TICK);
            for (int i = 0; i < granted; i++) _due[i].MaySearch = true;
            _spareSearches = MAX_SEARCHES_PER_TICK - granted;
        }

        private static int CompareOwed(Entry a, Entry b)
        {
            if (a.OwedSince != b.OwedSince) return a.OwedSince.CompareTo(b.OwedSince);
            return a.Id.CompareTo(b.Id);
        }

        // M6: due, but no search left this tick: it flies on, on its plan or, without one for this route, freely at route
        // speed. It stays owed.
        private MemberKind Wait(Entry entry)
        {
            SearchesOwed++;
            return HasPlanForThisRoute(entry) ? MemberKind.Keep : MemberKind.Free;
        }

        private static bool HasPlanForThisRoute(Entry entry) =>
            entry.Profile != null && entry.PlannedRevision == entry.State.Revision;

        private static bool FailedOnThisRoute(Entry entry) =>
            entry.FailedLastTick && entry.FailedRevision == entry.State.Revision;

        // O4: plans the band's searches in one Burst batch, then finishes every member in priority order.
        private void Flush()
        {
            if (_members.Count == 0) return;
            _batch.Sync(_table);
            for (int i = 0; i < _members.Count; i++)
            {
                if (_members[i].Kind != MemberKind.Search) continue;
                Member member = _members[i];
                member.Index = _batch.Add(member.Request);
                _members[i] = member;
            }
            _batch.Run();
            foreach (Member member in _members)
            {
                switch (member.Kind)
                {
                    case MemberKind.Keep:
                        KeepPlan(member.Entry);
                        break;
                    case MemberKind.Free:
                        Apply(member.Entry, Free(member.Entry.State, member.Entry.Window), false, false, 0, "");
                        break;
                    case MemberKind.Repeat:
                        Apply(member.Entry, null, true, true, member.Nearby, "");
                        break;
                    case MemberKind.Managed:
                        Apply(member.Entry, member.Profile, member.SawTraffic, false, member.Nearby, member.Note);
                        break;
                    default:
                        ShipSpeedProfile profile = _batch.Profile(member.Index);
                        Apply(member.Entry, profile, _batch.SawTraffic(member.Index), false, member.Nearby,
                            profile == null
                                ? DescribeFailure(_batch.Failure(member.Index), _batch.Blockers(member.Index))
                                : "");
                        break;
                }
            }
            _members.Clear();
            _band.Clear();
            _batch.ClearRequests();
        }

        // What a search reads: the table along its route (segment boxes plus reach, padded hull) and the O1 circle.
        private static void ReadRegion(Entry entry, float nearbyRadius, out Vector2 min, out Vector2 max)
        {
            ShipAvoidanceState state = entry.State;
            float margin = state.RouteSpeed * SNAPSHOT_INTERVAL;
            float reach = entry.HalfLength + entry.HalfWidth + 2f * margin +
                2f * ShipSpeedPlanner.SegmentLength(state.RouteSpeed, state.Acceleration);
            RouteBounds(state.Route, reach, out min, out max);
            Vector2 center = entry.Box.Center;
            min = Vector2.Min(min, center - new Vector2(nearbyRadius, nearbyRadius));
            max = Vector2.Max(max, center + new Vector2(nearbyRadius, nearbyRadius));
        }

        // Where a ship's reservation can be: along its route, its hull stretched by the longest sample sweep of any
        // plan this tick.
        private void ReserveRegion(Entry entry, out Vector2 min, out Vector2 max)
        {
            ShipAvoidanceState state = entry.State;
            float speed = Mathf.Max(state.Speed, state.RouteSpeed);
            float reach = entry.Box.BoundingRadius + SAMPLE_SWEEP_TICKS * _maxTickSeconds * speed;
            RouteBounds(state.Route, reach, out min, out max);
            min = Vector2.Min(min, entry.Box.Center - new Vector2(reach, reach));
            max = Vector2.Max(max, entry.Box.Center + new Vector2(reach, reach));
        }

        // The route's bounds padded by <reach>, plus slack for arcs between the route samples (10° apart).
        private static void RouteBounds(ShipRoute route, float reach, out Vector2 min, out Vector2 max)
        {
            ShipRouteSweep.Bounds(route.Samples, out min, out max);
            Vector2 size = max - min;
            float pad = reach + ROUTE_BOUNDS_SLACK * Mathf.Max(size.x, size.y) + 1f;
            min -= new Vector2(pad, pad);
            max += new Vector2(pad, pad);
        }

        private static bool IsFinite(in ShipSpeedRequest request) =>
            IsFinite(request.StartDistance) && IsFinite(request.StartSpeed) && IsFinite(request.RouteSpeed) &&
            IsFinite(request.Acceleration) && IsFinite(request.HullNow.Center.x) && IsFinite(request.HullNow.Center.y) &&
            IsFinite(request.HullNow.Forward.x) && IsFinite(request.HullNow.Forward.y) &&
            IsFinite(request.WindowSeconds);

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        // O3: due on its slice of ticks, at once on a new route, without a kept plan, or when a ship near it stopped.
        private bool IsDue(Entry entry)
        {
            if (!HasPlanForThisRoute(entry) || (entry.Id + _tick) % STAGGER_SLICES == 0) return true;
            float reach = entry.Box.BoundingRadius + entry.State.RouteSpeed * entry.Window;
            foreach (Entry stop in _stops)
            {
                if (!entry.Span.Overlaps(stop.Span)) continue;
                float touch = reach + stop.Box.BoundingRadius;
                if ((stop.Box.Center - entry.Box.Center).sqrMagnitude <= touch * touch) return true;
            }
            return false;
        }

        private void KeepPlan(Entry entry)
        {
            _table.ReserveMoving(entry.Id, entry.Profile, entry.HalfLength, entry.HalfWidth, entry.Span,
                entry.PlanGroup, _planTime - entry.PlannedAt);
            entry.DebugState = entry.LastDebugState;
            CheckReroute(entry);
            Kept++;
        }

        // T6: a hull parked, or a slot landed, on its route since it was built: rebuild it once.
        private void CheckReroute(Entry entry)
        {
            ShipAvoidanceState state = entry.State;
            if (!_reroutes.ShouldReroute(entry.Id, entry.Avoidance.OrderGroup, state.Revision, state.Route,
                    state.RouteDistance, entry.HalfLength, entry.HalfWidth))
                return;
            entry.Avoidance.Reroute(state.Revision);
            entry.DebugState = ShipAvoidanceDebugState.Rerouted;
            Reroutes++;
        }

        // A ship's plan for this tick (null: no safe timing, or a repeated failure): fly it, reserve it.
        private void Apply(Entry entry, ShipSpeedProfile profile, bool sawTraffic, bool repeatsFailure, int nearby,
            string failureNote)
        {
            ShipAvoidanceState state = entry.State;
            int revision = state.Revision;
            entry.FailedLastTick = profile == null;
            if (profile == null)
            {
                // No safe timing. User rule 2026-12-11: avoidance never stops a ship. It flies on at its route speed
                // (two Imperators head-on both held for ~50 s in battle 21:50), and its route is rebuilt to go round
                // what is in the way; a rebuild that finds no way round keeps the route (ShipMoveComponent).
                if (!repeatsFailure)
                {
                    entry.FailureNote = failureNote;
                    entry.FailedRevision = revision;
                    entry.FailedNearby = nearby;
                }
                else
                {
                    Repeats++;
                }
                profile = Free(state, entry.Window);
                entry.DebugState = ShipAvoidanceDebugState.Blocked;
                _holds++;
                RecordHold(entry, repeatsFailure);
                // One rebuild per destination and set of ships around, not per route: every rebuild is a new route,
                // so "once per route" asked again every 0.5 s (battle 2026-12-14 12:17: 17 % of all route plans).
                Vector3 end = RouteEnd(state.Route);
                if (!entry.HasAskedRebuild || entry.AskedNearby != nearby ||
                    (entry.AskedEnd - end).sqrMagnitude > SAME_END_DISTANCE * SAME_END_DISTANCE)
                {
                    entry.HasAskedRebuild = true;
                    entry.AskedNearby = nearby;
                    entry.AskedEnd = end;
                    entry.Avoidance.Reroute(revision);
                    Reroutes++;
                }
            }
            else
            {
                entry.DebugState = sawTraffic ? ShipAvoidanceDebugState.Delayed : ShipAvoidanceDebugState.Free;
                if (sawTraffic) _traffic++;
            }
            _table.ReserveMoving(entry.Id, profile, entry.HalfLength, entry.HalfWidth, entry.Span, entry.PlanGroup);
            entry.Profile = profile;
            entry.PlannedAt = _planTime;
            entry.PlannedRevision = revision;
            // R3: nothing in its window, or no safe timing: it flies its route freely (the plan still reserves its way
            // for the others). Quantized plans made free ships change speed for no reason.
            bool flies = entry.DebugState != ShipAvoidanceDebugState.Delayed;
            CheckReroute(entry);
            entry.Avoidance.SetSpeedPlan(revision, flies ? null : profile);
            Plans++;
        }

        private static Vector3 RouteEnd(ShipRoute route) => route.Pieces[route.Pieces.Count - 1].End;

        // T6: what a route can newly meet: a hull without a route stands where it is; a ship with one parks at its end.
        private void WatchRoutes(Entry entry)
        {
            if (entry.Avoidance == null)
            {
                _reroutes.AddParked(entry.Id, 0, entry.Box);
                return;
            }
            int group = entry.Avoidance.OrderGroup;
            // A standing hull is skipped by its group mates only while its own plan waits in the queue (it is about to
            // leave); one that stopped to fire or arrived is in their way like any parked hull.
            if (entry.State.Route == null)
                _reroutes.AddParked(entry.Id, entry.State.HasQueuedPlan ? group : 0, entry.Box);
            else _reroutes.AddSlot(entry.Id, group, entry.State.Route, entry.HalfLength, entry.HalfWidth);
        }

        // Diagnostics: why the plan failed and who blocked the route (id, then f = for good, h = held, m = moving).
        private static string DescribeFailure(string failure, IReadOnlyList<Vector2Int> blockers)
        {
            var note = new System.Text.StringBuilder(failure);
            foreach (Vector2Int blocker in blockers)
                note.Append(' ').Append(blocker.x).Append(blocker.y == 1 ? 'f' : 'm');
            return note.ToString();
        }

        // Rule 3: larger hulls first, then registration order.
        private static int ComparePriority(Entry a, Entry b)
        {
            if (a.HalfLength != b.HalfLength) return b.HalfLength.CompareTo(a.HalfLength);
            return a.Id.CompareTo(b.Id);
        }

        private void Read(Entry entry)
        {
            IShipNavigationAgent agent = entry.Agent;
            Vector3 position = agent.NavigationPosition;
            // Rule 17: a shifted ship plans and reserves at its target height only, so the span test skips the pair.
            if (entry.HeightTarget != 0f) entry.Span = agent.NavigationBaseHullSpan.Shifted(entry.HeightTarget);
            else entry.Span = entry.Avoidance != null ? entry.Avoidance.SweptHullSpan : agent.NavigationHullSpan;
            entry.LiveSpan = agent.NavigationHullSpan;
            entry.IsPlaced = true;
            entry.WasPlanning = entry.Plans;
            entry.Plans = false;
            entry.PlanGroup = 0;
            entry.LastDebugState = entry.DebugState;
            entry.DebugState = ShipAvoidanceDebugState.Standing;
            var forward = Vector2.up;
            if (entry.Avoidance == null)
            {
                // A navigation agent outside planning: a square of its navigation radius.
                entry.HalfLength = entry.HalfWidth = agent.NavigationRadius;
            }
            else
            {
                entry.HalfLength = entry.Avoidance.HullHalfLength;
                entry.HalfWidth = entry.Avoidance.HullHalfWidth;
                if (!entry.Avoidance.TryGetAvoidanceState(out ShipAvoidanceState state))
                {
                    entry.IsPlaced = false;
                    entry.Profile = null;
                    return;
                }
                entry.State = state;
                forward = Planar(state.Forward);
                entry.Plans = IsEnabled && state.IsFlying && state.Route != null && state.RouteSpeed > 0f;
                // Ships of one order skip each other in speed planning only on lanes of their group path, which never
                // cross (T7). On their own routes mates flew through each other (battle 2026-12-14 12:17, 11 %).
                if (state.Route != null && state.Route.IsGroupLane) entry.PlanGroup = entry.Avoidance.OrderGroup;
                // Not planning now (toggle off, paused, pivoting, braking): drop a plan it may still fly.
                if (!entry.Plans) entry.Avoidance.SetSpeedPlan(state.Revision, null);
            }
            // A plan is kept only while the ship plans (O3 reuses it on ticks it is not due; T4 reads it).
            if (!entry.Plans) entry.Profile = null;
            entry.Box = new ShipHullBox(new Vector2(position.x, position.z), forward, entry.HalfLength, entry.HalfWidth);
        }

        // Rule 4: the plan looks as far ahead as the hull needs to swing a quarter turn from rest, and at least as long as
        // it takes to stop from route speed.
        private static float Window(float rotationSpeed, float acceleration, float routeSpeed) =>
            Mathf.Max(QUARTER_TURN_DEGREES / Mathf.Max(rotationSpeed, Mathf.Epsilon),
                routeSpeed / Mathf.Max(acceleration, Mathf.Epsilon));

        // O2: nothing in reach: from its speed straight to route speed, then on at it (reserved for others, never flown:
        // a free ship gets no plan).
        private static ShipSpeedProfile Free(in ShipAvoidanceState state, float window)
        {
            var profile = new ShipSpeedProfile(state.Route, state.RouteDistance, state.Speed);
            float change = state.RouteSpeed - state.Speed;
            float acceleration = Mathf.Max(state.Acceleration, Mathf.Epsilon);
            float ramp = Mathf.Abs(change) / acceleration;
            if (ramp > 0f) profile.Add(ramp, Mathf.Sign(change) * acceleration);
            profile.Add(Mathf.Max(window - ramp, SNAPSHOT_INTERVAL), 0f);
            return profile;
        }


        private void DrawDebug()
        {
            _debugShips.Clear();
            foreach (Entry entry in _entries.Values)
            {
                Vector3 position = entry.Agent.NavigationPosition;
                Vector2 forward = entry.Box.Forward.sqrMagnitude > 0f ? entry.Box.Forward : Vector2.up;
                if (entry.Avoidance != null && entry.Avoidance.TryGetAvoidanceState(out ShipAvoidanceState state))
                    forward = Planar(state.Forward);
                var hull = new ShipHullBox(new Vector2(position.x, position.z), forward, entry.HalfLength, entry.HalfWidth);
                _debugShips.Add(new ShipAvoidanceDebugShip(hull, position.y, entry.DebugState,
                    entry.DebugState == ShipAvoidanceDebugState.Blocked ? entry.FailureNote : ""));
            }
            DebugView.Draw(_debugShips);
        }

        private static Vector2 Planar(Vector3 direction)
        {
            var planar = new Vector2(direction.x, direction.z);
            return planar.sqrMagnitude > float.Epsilon ? planar.normalized : Vector2.up;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private const string HEADER =
            "time,planning,notPlanning,aroundTraffic,holding,planMs,orderTime,contacts,flatContacts," +
            "searches,searchesOwed";
        private static readonly TelemetryLog _log = new TelemetryLog("_avoidance.csv", HEADER);
        private const string HOLD_HEADER = "time,shipId,x,z,routeDistance,speed,reason,orderTime,entityId,repeat,rank";
        private static readonly TelemetryLog _holdLog = new TelemetryLog("_avoidance_holds.csv", HOLD_HEADER);
        // orderTime columns carry Time.time, the order log's first column (_ai_orders.csv), so the logs join exactly.
        private const string SHIP_HEADER = "time,orderTime,shipId,entityId,halfLength,halfWidth";
        private static readonly TelemetryLog _shipLog = new TelemetryLog("_avoidance_ships.csv", SHIP_HEADER);
        private const string CONTACT_HEADER = "time,orderTime,shipA,shipB,entityA,entityB," +
            "xA,zA,headingA,speedA,stateA,groupA,laneA,xB,zB,headingB,speedB,stateB,groupB,laneB,yA,yB,offsetA,offsetB";
        private static readonly TelemetryLog _contactLog = new TelemetryLog("_avoidance_contacts.csv", CONTACT_HEADER);
        private const string HEIGHT_HEADER =
            "time,orderTime,shipId,entityId,partnerId,partnerEntityId,side,shift,lead,outcome,seconds";
        private static readonly TelemetryLog _heightLog = new TelemetryLog("_avoidance_height.csv", HEIGHT_HEADER);
        // Partner id written when a height row has no partner.
        private const int NO_PARTNER_ID = -1;
        // Placed ships this tick, reused by the contact scan.
        private readonly List<Entry> _placed = new List<Entry>();
        // The last planning tick's measured planning time (Replan only, without telemetry).
        private float _planMs;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Install()
        {
            _log.Install();
            _holdLog.Install();
            _shipLog.Install();
            _contactLog.Install();
            _heightLog.Install();
        }
#endif

        // Telemetry only: one row per search without a safe timing (the ship flies on), with why it failed.
        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private void RecordHold(Entry entry, bool repeatsFailure)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _holdLog.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "{0:F2},{1},{2:F0},{3:F0},{4:F0},{5:F1},{6},{7:F2},{8},{9},{10}",
                _planTime, entry.Id, entry.Box.Center.x, entry.Box.Center.y, entry.State.RouteDistance,
                entry.State.Speed, entry.FailureNote, Time.time, EntityIdOf(entry), repeatsFailure ? 1 : 0,
                _order.IndexOf(entry)));
#endif
        }

        // Telemetry only: one row per planning tick.
        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private void Record()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            int contacts = RecordContacts(out int flatContacts);
            _log.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "{0:F2},{1},{2},{3},{4},{5:F2},{6:F2},{7},{8},{9},{10}",
                _planTime, _order.Count, _entries.Count - _order.Count, _traffic, _holds, _planMs, Time.time,
                contacts, flatContacts, _searches, SearchesOwed));
#endif
        }

        // Telemetry only: the planning time of the tick just planned (Replan's own work, without telemetry).
        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private void MeasurePlan(long start)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _planMs = (Stopwatch.GetTimestamp() - start) * 1000f / Stopwatch.Frequency;
#endif
        }

        // Telemetry only: one row when an avoidance ship registers, with its hull and the entity id the order log writes.
        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private void RecordShip(Entry entry)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (entry.Avoidance == null) return;
            _shipLog.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0:F2},{1:F2},{2},{3},{4:F2},{5:F2}",
                _planTime, Time.time, entry.Id, entry.Avoidance.EntityId, entry.Avoidance.HullHalfLength,
                entry.Avoidance.HullHalfWidth));
#endif
        }

        // Telemetry only: one row per height transition (shifted, late, extended, released; noSide and held when they
        // begin), not per tick.
        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private void RecordHeight(Entry entry, Entry partner, in ShipHeightSeparationResult result)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            ShipHeightOutcome previous = entry.HeightOutcome;
            entry.HeightOutcome = result.Outcome;
            string outcome;
            float seconds = _planTime - entry.HeightShiftStart;
            switch (result.Outcome)
            {
                case ShipHeightOutcome.Shifted:
                    entry.HeightShiftStart = _planTime;
                    outcome = "shifted";
                    seconds = 0f;
                    break;
                case ShipHeightOutcome.Late:
                    entry.HeightShiftStart = _planTime;
                    outcome = "late";
                    seconds = 0f;
                    break;
                case ShipHeightOutcome.Extended:
                    outcome = "extended";
                    break;
                case ShipHeightOutcome.NoSide:
                    if (previous == ShipHeightOutcome.NoSide) return;
                    outcome = "noSide";
                    seconds = 0f;
                    break;
                case ShipHeightOutcome.Held:
                    if (previous == ShipHeightOutcome.Held) return;
                    outcome = "held";
                    break;
                case ShipHeightOutcome.Released:
                    outcome = "released";
                    break;
                default:
                    return;
            }
            string side = result.Target > 0f ? "up" : result.Target < 0f ? "down" : "none";
            _heightLog.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "{0:F2},{1:F2},{2},{3},{4},{5},{6},{7:F1},{8:F2},{9},{10:F2}",
                _planTime, Time.time, entry.Id, EntityIdOf(entry), partner != null ? partner.Id : NO_PARTNER_ID,
                partner != null ? EntityIdOf(partner) : NO_ENTITY_ID, side, result.Target, result.Lead, outcome,
                seconds));
#endif
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // Telemetry only: one row per pair of placed ships whose hulls overlap now (spans and boxes read this tick).
        private int RecordContacts(out int flatContacts)
        {
            _placed.Clear();
            foreach (Entry entry in _entries.Values)
                if (entry.IsPlaced) _placed.Add(entry);
            int contacts = 0;
            flatContacts = 0;
            float orderTime = Time.time;
            for (int i = 0; i < _placed.Count; i++)
            {
                Entry first = _placed[i];
                float firstRadius = first.Box.BoundingRadius;
                for (int j = i + 1; j < _placed.Count; j++)
                {
                    Entry second = _placed[j];
                    float reach = firstRadius + second.Box.BoundingRadius;
                    if ((second.Box.Center - first.Box.Center).sqrMagnitude > reach * reach) continue;
                    if (!ShipHullBox.Overlaps(first.Box, second.Box)) continue;
                    // Boxes overlap at any height: what a height shift can run into (plan Ship_Height_Separation).
                    flatContacts++;
                    if (!first.LiveSpan.Overlaps(second.LiveSpan)) continue;
                    Entry a = first.Id < second.Id ? first : second;
                    Entry b = a == first ? second : first;
                    _contactLog.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "{0:F2},{1:F2},{2},{3},{4},{5},{6},{7},{8:F1},{9:F1},{10:F1},{11:F1}",
                        _planTime, orderTime, a.Id, b.Id, EntityIdOf(a), EntityIdOf(b), ContactFields(a),
                        ContactFields(b), a.Agent.NavigationPosition.y, b.Agent.NavigationPosition.y,
                        a.Agent.NavigationPosition.y - a.Agent.NavigationHeight,
                        b.Agent.NavigationPosition.y - b.Agent.NavigationHeight));
                    contacts++;
                }
            }
            _placed.Clear();
            return contacts;
        }

        // x, z, heading (degrees, 0 = +Z, 90 = +X, as the order log), speed, state, group, lane.
        private static string ContactFields(Entry entry)
        {
            float heading = Mathf.Atan2(entry.Box.Forward.x, entry.Box.Forward.y) * Mathf.Rad2Deg;
            float speed = entry.Avoidance != null ? entry.State.Speed : 0f;
            int group = entry.Avoidance != null ? entry.Avoidance.OrderGroup : 0;
            return string.Format(CultureInfo.InvariantCulture, "{0:F1},{1:F1},{2:F0},{3:F1},{4},{5},{6}",
                entry.Box.Center.x, entry.Box.Center.y, heading, speed, entry.DebugState, group,
                entry.PlanGroup != 0 ? 1 : 0);
        }

        private static long EntityIdOf(Entry entry) =>
            entry.Avoidance != null ? entry.Avoidance.EntityId : NO_ENTITY_ID;
#endif

        // O4: what a ship does this tick: search (Burst band), keep its plan (O3, M6), fly free (O2, M6), hold again (O1),
        // or a managed search (non-finite input).
        private enum MemberKind
        {
            Search,
            Keep,
            Free,
            Repeat,
            Managed
        }

        private struct Member
        {
            public readonly Entry Entry;
            public MemberKind Kind;
            public int Nearby;
            public ShipSpeedRequest Request;
            // Its request in the Burst batch.
            public int Index;
            // Managed only: the plan, whether it saw traffic, why it failed.
            public ShipSpeedProfile Profile;
            public bool SawTraffic;
            public string Note;

            public Member(Entry entry)
            {
                Entry = entry;
                Kind = MemberKind.Search;
                Nearby = 0;
                Request = default;
                Index = -1;
                Profile = null;
                SawTraffic = false;
                Note = "";
            }
        }

        private sealed class Entry
        {
            public readonly int Id;
            public readonly IShipNavigationAgent Agent;
            public readonly IShipAvoidanceAgent Avoidance;
            public ShipAvoidanceState State;
            // Planning span: every height the hull can occupy this window (base, current, target); reservations carry it.
            public ShipHullSpan Span;
            // Where the hull is now (contact telemetry).
            public ShipHullSpan LiveSpan;
            public ShipHullBox Box;
            public float HalfLength;
            public float HalfWidth;
            public bool IsPlaced;
            public bool Plans;
            // Its order group while it flies a lane of the group's path (mates on lanes skip each other); else 0.
            public int PlanGroup;
            // Its last search found no safe timing (it flew on without a plan).
            public bool FailedLastTick;
            // The route end and nearby key of the failed search it last asked a rebuild for (once per pair).
            public bool HasAskedRebuild;
            public Vector3 AskedEnd;
            public int AskedNearby;
            // Why its last plan failed (diagnostics: debug cheat, hold log).
            public string FailureNote = "";
            public float Window;
            // O2: its reach in the planning grid this tick.
            public int GridIndex;
            // O2: no other ship's reach meets its own this tick.
            public bool IsAlone;
            // M6: the planning tick it came due and has not searched since (NOT_OWED: none), and whether it may search now.
            public int OwedSince;
            public bool MaySearch;
            // O3: planning last tick; the route revision its kept plan was made for; last tick's debug state.
            public bool WasPlanning;
            public int PlannedRevision = -1;
            public ShipAvoidanceDebugState LastDebugState;
            // O1: the route revision and nearby key of its last failed search.
            public int FailedRevision = -1;
            public int FailedNearby;
            // T4: its last plan and the planning tick it was made on (route building reads it); null when it did not plan.
            public ShipSpeedProfile Profile;
            public float PlannedAt;
            public ShipAvoidanceDebugState DebugState;
            // Height separation: the offset target this coordinator last set (its only writer); telemetry: when the
            // shift began and last tick's outcome.
            public float HeightTarget;
            public float HeightShiftStart;
            public ShipHeightOutcome HeightOutcome;

            public Entry(int id, IShipNavigationAgent agent)
            {
                Id = id;
                Agent = agent;
                Avoidance = agent as IShipAvoidanceAgent;
            }
        }
    }
}
