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
        // O3: a ship searches on one planning tick in this many (every 0.6 s), at once on a new route or a stop near it.
        private const int STAGGER_SLICES = 3;
        private static readonly ProfilerMarker _planMarker = new ProfilerMarker("Battle.Avoidance.Plan");
        private readonly Dictionary<int, Entry> _entries = new Dictionary<int, Entry>();
        private readonly List<Entry> _order = new List<Entry>();
        private readonly List<ShipAvoidanceDebugShip> _debugShips = new List<ShipAvoidanceDebugShip>();
        private readonly ShipReservationTable _table = new ShipReservationTable();
        private readonly ShipRerouteWatch _reroutes = new ShipRerouteWatch();
        private readonly ShipPlanningGrid _grid = new ShipPlanningGrid();
        private readonly List<Entry> _stops = new List<Entry>();
        private int _tick;
        private readonly ShipSpeedPlanner _planner;
        private float _nextPlan;
        private float _planTime;

        public ShipAvoidanceCoordinator()
        {
            _planner = new ShipSpeedPlanner(_table);
        }

        // Off by default until the speed planning is proven in battle (plan Ship_Speed_Planning_SIPP, P6).
        public bool IsEnabled { get; set; }
        /// <summary>Debug cheat: when set, every tick draws every registered ship's hull box (live pose).</summary>
        public IShipAvoidanceDebugView DebugView { get; set; }
        /// <summary>Running counts: plans made, and holds (no plan found).</summary>
        public int Plans { get; private set; }
        public int Holds { get; private set; }
        /// <summary>Running count of route rebuilds asked for (T6).</summary>
        public int Reroutes { get; private set; }
        /// <summary>Running count of failed searches not repeated (O1).</summary>
        public int Repeats { get; private set; }
        /// <summary>Running count of plans kept on a tick the ship was not due (O3).</summary>
        public int Kept { get; private set; }

        public void Register(int id, IShipNavigationAgent agent) => _entries.Add(id, new Entry(id, agent));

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
            }
            if (DebugView != null) DrawDebug();
        }

        public void Dispose() => DebugView?.Hide();

        private void Replan()
        {
            long start = Stopwatch.GetTimestamp();
            _order.Clear();
            _stops.Clear();
            _table.Clear();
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
                // Not planning, or held last tick (stopped where it is): every ship, larger ones too, plans around it.
                // Larger ships planned first and drove into a smaller one that held for them (head-on).
                if (!entry.Plans) _table.ReserveStanding(entry.Id, entry.Box, entry.Span);
                // Held last tick (stopped where it is): it stands for ships flying along it (head-on or from behind),
                // larger ones too: they planned first and drove into it. Ships crossing it time around it as usual
                // (standing for them too sent a capital onto a lane through a waiting column).
                else if (entry.HeldLastTick) _table.ReserveStanding(entry.Id, entry.Box, entry.Span, isHeld: true);
            }
            _reroutes.Commit();
            // Rule 3: larger hulls plan first and keep their speed; smaller ones time around them.
            // Aging: a ship held longer than its own window plans first, longest held first; it then gets a free path
            // and the rest time around it. Ships holding for each other blocked each other for good (crossing corvettes
            // never arrived in the scenario test).
            foreach (Entry entry in _order)
            {
                entry.Window = Window(entry.Agent.NavigationRotationSpeed, entry.State.Acceleration,
                    entry.State.RouteSpeed);
                entry.IsAged = entry.HeldLastTick && _planTime - entry.HoldSince >= entry.Window;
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
            int holds = 0;
            int traffic = 0;
            foreach (Entry entry in _order)
            {
                // O2: no other hull can come within reach in its window: it flies free, no search.
                bool isAlone = !_grid.HasNeighbour(entry.GridIndex);
                // O3: a ship not due this tick keeps its last plan, reserved where that plan puts it now.
                if (!isAlone && !IsDue(entry))
                {
                    KeepPlan(entry);
                    continue;
                }
                PlanShip(entry, isAlone, ref holds, ref traffic);
            }
            Holds += holds;
            Record(_order.Count, _entries.Count - _order.Count, traffic, holds,
                (Stopwatch.GetTimestamp() - start) * 1000f / Stopwatch.Frequency);
        }

        // O3: due on its slice of ticks, at once on a new route, without a kept plan, or when a ship near it stopped.
        private bool IsDue(Entry entry)
        {
            if (entry.Profile == null || entry.PlannedRevision != entry.State.Revision ||
                (entry.Id + _tick) % STAGGER_SLICES == 0)
                return true;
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
                entry.Avoidance.OrderGroup, _planTime - entry.PlannedAt);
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

        private void PlanShip(Entry entry, bool isAlone, ref int holds, ref int traffic)
        {
            ShipAvoidanceState state = entry.State;
            var request = new ShipSpeedRequest(entry.Id, entry.Box, state.Route, state.RouteDistance, state.Speed,
                state.RouteSpeed, state.Acceleration, entry.HalfLength, entry.HalfWidth, entry.Span,
                entry.Window, entry.IsAged, state.RouteSpeed * SNAPSHOT_INTERVAL, entry.Avoidance.OrderGroup);
            int revision = state.Revision;
            // O1: held last tick on this route, same ships around, same aging: the search finds no timing again.
            int nearby = isAlone ? 0 : _table.NearbyKey(entry.Id, entry.Avoidance.OrderGroup, entry.Box.Center,
                NEARBY_WINDOWS * state.RouteSpeed * entry.Window + entry.Box.BoundingRadius, entry.Span);
            bool repeatsFailure = !isAlone && entry.HeldLastTick && entry.FailedRevision == revision &&
                entry.FailedNearby == nearby && entry.FailedAged == entry.IsAged;
            ShipSpeedProfile profile = isAlone ? Free(state, entry.Window)
                : repeatsFailure ? null
                : _planner.Plan(request);
            bool sawTraffic = !isAlone && (repeatsFailure || _planner.LastSawTraffic);
            if (profile == null)
            {
                // Rule 6: no safe plan: brake to a stop on the route; others plan around that.
                if (!repeatsFailure)
                {
                    entry.HoldNote = DescribeFailure();
                    entry.FailedRevision = revision;
                    entry.FailedNearby = nearby;
                    entry.FailedAged = entry.IsAged;
                }
                else
                {
                    Repeats++;
                }
                profile = Hold(state);
                entry.DebugState = ShipAvoidanceDebugState.Holding;
                holds++;
                RecordHold(entry);
            }
            else
            {
                entry.DebugState = sawTraffic ? ShipAvoidanceDebugState.Delayed : ShipAvoidanceDebugState.Free;
                if (sawTraffic) traffic++;
            }
            if (profile.IsHold && !entry.HeldLastTick) entry.HoldSince = _planTime;
            entry.HeldLastTick = profile.IsHold;
            _table.ReserveMoving(entry.Id, profile, entry.HalfLength, entry.HalfWidth, entry.Span,
                entry.Avoidance.OrderGroup);
            entry.Profile = profile;
            entry.PlannedAt = _planTime;
            entry.PlannedRevision = revision;
            // R3: nothing in its window: it flies its route freely (the plan still reserves its way for the
            // others). Quantized plans made free ships change speed for no reason.
            bool isFree = entry.DebugState == ShipAvoidanceDebugState.Free;
            CheckReroute(entry);
            entry.Avoidance.SetSpeedPlan(revision, isFree ? null : profile);
            Plans++;
        }

        // T6: what a route can newly meet: a hull without a route stands where it is; a ship with one parks at its end.
        private void WatchRoutes(Entry entry)
        {
            if (entry.Avoidance == null)
            {
                _reroutes.AddParked(entry.Id, 0, entry.Box);
                return;
            }
            int group = entry.Avoidance.OrderGroup;
            if (entry.State.Route == null) _reroutes.AddParked(entry.Id, group, entry.Box);
            else _reroutes.AddSlot(entry.Id, group, entry.State.Route, entry.HalfLength, entry.HalfWidth);
        }

        // Diagnostics: why the plan failed and who blocked the route (id, then f = for good, h = held, m = moving).
        private string DescribeFailure()
        {
            var note = new System.Text.StringBuilder(_planner.LastFailure);
            foreach (Vector2Int blocker in _table.LastBlockers)
                note.Append(' ').Append(blocker.x).Append(blocker.y == 2 ? 'h' : blocker.y == 1 ? 'f' : 'm');
            return note.ToString();
        }

        // Rule 3 with aging: aged ships first (longest held first), then larger hulls, then registration order.
        private static int ComparePriority(Entry a, Entry b)
        {
            if (a.IsAged != b.IsAged) return a.IsAged ? -1 : 1;
            if (a.IsAged && a.HoldSince != b.HoldSince) return a.HoldSince.CompareTo(b.HoldSince);
            if (a.HalfLength != b.HalfLength) return b.HalfLength.CompareTo(a.HalfLength);
            return a.Id.CompareTo(b.Id);
        }

        private void Read(Entry entry)
        {
            IShipNavigationAgent agent = entry.Agent;
            Vector3 position = agent.NavigationPosition;
            entry.Span = agent.NavigationHullSpan;
            entry.IsPlaced = true;
            entry.WasPlanning = entry.Plans;
            entry.Plans = false;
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

        private static ShipSpeedProfile Hold(in ShipAvoidanceState state)
        {
            var profile = new ShipSpeedProfile(state.Route, state.RouteDistance, state.Speed) { IsHold = true };
            float acceleration = Mathf.Max(state.Acceleration, Mathf.Epsilon);
            profile.Add(state.Speed / acceleration, -acceleration);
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
                    entry.DebugState == ShipAvoidanceDebugState.Holding ? entry.HoldNote : ""));
            }
            DebugView.Draw(_debugShips);
        }

        private static Vector2 Planar(Vector3 direction)
        {
            var planar = new Vector2(direction.x, direction.z);
            return planar.sqrMagnitude > float.Epsilon ? planar.normalized : Vector2.up;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private const string HEADER = "time,planning,notPlanning,aroundTraffic,holding,planMs";
        private static readonly TelemetryLog _log = new TelemetryLog("_avoidance.csv", HEADER);
        private const string HOLD_HEADER = "time,shipId,x,z,routeDistance,speed,reason";
        private static readonly TelemetryLog _holdLog = new TelemetryLog("_avoidance_holds.csv", HOLD_HEADER);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Install()
        {
            _log.Install();
            _holdLog.Install();
        }
#endif

        // Telemetry only: one row per hold, with why the plan failed.
        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private void RecordHold(Entry entry)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _holdLog.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0:F2},{1},{2:F0},{3:F0},{4:F0},{5:F1},{6}",
                _planTime, entry.Id, entry.Box.Center.x, entry.Box.Center.y, entry.State.RouteDistance,
                entry.State.Speed, entry.HoldNote));
#endif
        }

        // Telemetry only: one row per planning tick.
        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private void Record(int planning, int notPlanning, int traffic, int holding, float milliseconds)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _log.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0:F2},{1},{2},{3},{4},{5:F2}", _planTime,
                planning, notPlanning, traffic, holding, milliseconds));
#endif
        }

        private sealed class Entry
        {
            public readonly int Id;
            public readonly IShipNavigationAgent Agent;
            public readonly IShipAvoidanceAgent Avoidance;
            public ShipAvoidanceState State;
            public ShipHullSpan Span;
            public ShipHullBox Box;
            public float HalfLength;
            public float HalfWidth;
            public bool IsPlaced;
            public bool Plans;
            // Its last plan was a hold: it stands where it is, and every ship plans around it this tick.
            public bool HeldLastTick;
            // Planning tick when the current run of holds began; held longer than its window = aged (plans first).
            public float HoldSince;
            // Why its last plan failed (diagnostics: debug cheat, hold log).
            public string HoldNote = "";
            public bool IsAged;
            public float Window;
            // O2: its reach in the planning grid this tick.
            public int GridIndex;
            // O3: planning last tick; the route revision its kept plan was made for; last tick's debug state.
            public bool WasPlanning;
            public int PlannedRevision = -1;
            public ShipAvoidanceDebugState LastDebugState;
            // O1: the route revision, nearby key and aging of its last failed search.
            public int FailedRevision = -1;
            public int FailedNearby;
            public bool FailedAged;
            // T4: its last plan and the planning tick it was made on (route building reads it); null when it did not plan.
            public ShipSpeedProfile Profile;
            public float PlannedAt;
            public ShipAvoidanceDebugState DebugState;

            public Entry(int id, IShipNavigationAgent agent)
            {
                Id = id;
                Agent = agent;
                Avoidance = agent as IShipAvoidanceAgent;
            }
        }
    }
}
