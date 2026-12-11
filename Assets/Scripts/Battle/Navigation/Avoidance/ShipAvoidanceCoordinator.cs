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
        // Side-lane offsets tried, in own hull half-widths: from beam to beam with an equal hull (2) out to a hull three
        // times as wide.
        private const int LANE_FIRST_STEP = 2;
        private const int LANE_LAST_STEP = 6;
        // A lane's own legs (out, along, back) before the original route resumes.
        private const int LANE_LEGS = 3;
        private static readonly ProfilerMarker _planMarker = new ProfilerMarker("Battle.Avoidance.Plan");
        private readonly Dictionary<int, Entry> _entries = new Dictionary<int, Entry>();
        private readonly List<Entry> _order = new List<Entry>();
        private readonly List<ShipAvoidanceDebugShip> _debugShips = new List<ShipAvoidanceDebugShip>();
        private readonly ShipReservationTable _table = new ShipReservationTable();
        private readonly ShipSpeedPlanner _planner;
        private readonly IMapObstacleContactProvider _obstacles;
        private readonly List<ObstacleContact> _allContacts = new List<ObstacleContact>();
        private readonly List<ObstacleContact> _contacts = new List<ObstacleContact>();
        private bool _hasContacts;
        private float _nextPlan;
        private float _planTime;

        public ShipAvoidanceCoordinator(IMapObstacleContactProvider obstacles)
        {
            _obstacles = obstacles;
            _planner = new ShipSpeedPlanner(_table);
        }

        // Off by default until the speed planning is proven in battle (plan Ship_Speed_Planning_SIPP, P6).
        public bool IsEnabled { get; set; }
        /// <summary>Debug cheat: when set, every tick draws every registered ship's hull box (live pose).</summary>
        public IShipAvoidanceDebugView DebugView { get; set; }
        /// <summary>Running counts: plans made, and holds (no plan found).</summary>
        public int Plans { get; private set; }
        public int Holds { get; private set; }
        /// <summary>Running count of side lanes taken (P4).</summary>
        public int Lanes { get; private set; }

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
        public void Unregister(int id) => _entries.Remove(id);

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
            _table.Clear();
            _hasContacts = false;
            foreach (Entry entry in _entries.Values)
            {
                Read(entry);
                if (!entry.IsPlaced) continue;
                if (entry.Plans) _order.Add(entry);
                // Not planning, or held last tick (stopped where it is): every ship, larger ones too, plans around it.
                // Larger ships planned first and drove into a smaller one that held for them (head-on).
                if (!entry.Plans) _table.ReserveStanding(entry.Id, entry.Box, entry.Span);
                // Held last tick (stopped where it is): it stands for ships flying along it (head-on or from behind),
                // larger ones too: they planned first and drove into it. Ships crossing it time around it as usual
                // (standing for them too sent a capital onto a lane through a waiting column).
                else if (entry.HeldLastTick) _table.ReserveStanding(entry.Id, entry.Box, entry.Span, isHeld: true);
            }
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
            _order.Sort(ComparePriority);
            int holds = 0;
            int traffic = 0;
            foreach (Entry entry in _order)
            {
                ShipAvoidanceState state = entry.State;
                var request = new ShipSpeedRequest(entry.Id, entry.Box, state.Route, state.RouteDistance, state.Speed,
                    state.RouteSpeed, state.Acceleration, entry.HalfLength, entry.HalfWidth, entry.Span,
                    entry.Window, entry.IsAged, state.RouteSpeed * SNAPSHOT_INTERVAL, entry.Avoidance.OrderGroup);
                int revision = state.Revision;
                ShipSpeedProfile profile = _planner.Plan(request);
                bool sawTraffic = _planner.LastSawTraffic;
                if (profile == null) entry.HoldNote = DescribeFailure();
                // One lane at a time: a ship still on its lane's legs holds instead of zigzagging onto another (a
                // Gladiator took a new lane every tick and turned 1338° in the scenario test).
                bool isOnLaneLegs = state.Revision == entry.LaneRevision && state.RouteDistance < entry.LaneLegsEnd;
                if (profile == null && !isOnLaneLegs &&
                    TryLane(entry, request, out ShipRoute lane, out ShipSpeedProfile laneProfile))
                {
                    // P4: speed alone cannot pass; a side lane can.
                    int laneRevision = entry.Avoidance.FlySideLane(revision, lane);
                    if (laneRevision >= 0)
                    {
                        revision = laneRevision;
                        profile = laneProfile;
                        entry.LaneRevision = laneRevision;
                        entry.LaneLegsEnd = LegsLength(lane);
                        entry.DebugState = ShipAvoidanceDebugState.SideLane;
                        Lanes++;
                    }
                }
                if (profile == null)
                {
                    // Rule 6: no safe plan and no lane: brake to a stop on the route; others plan around that.
                    profile = Hold(state);
                    entry.DebugState = ShipAvoidanceDebugState.Holding;
                    holds++;
                    RecordHold(entry);
                }
                else if (entry.DebugState != ShipAvoidanceDebugState.SideLane)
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
                // R3: nothing in its window: it flies its route freely (the plan still reserves its way for the
                // others). Quantized plans made free ships change speed for no reason.
                bool isFree = entry.DebugState == ShipAvoidanceDebugState.Free;
                entry.Avoidance.SetSpeedPlan(revision, isFree ? null : profile);
                Plans++;
            }
            Holds += holds;
            Record(_order.Count, _entries.Count - _order.Count, traffic, holds,
                (Stopwatch.GetTimestamp() - start) * 1000f / Stopwatch.Frequency);
        }

        /// <summary>
        /// P4 side lane: lanes beside the stretch with traffic, right of the route first (both ships of a head-on pair
        /// then pass each other on their right), wider and wider in hull widths, each clear of map obstacles and with a
        /// safe speed plan. The first that works wins.
        /// </summary>
        private bool TryLane(Entry entry, in ShipSpeedRequest request, out ShipRoute lane, out ShipSpeedProfile profile)
        {
            lane = null;
            profile = null;
            if (!_planner.LastSawTraffic) return false;
            float blockStart = _planner.LastTrafficStart;
            float blockEnd = _planner.LastTrafficEnd;
            Vector3 position = entry.Agent.NavigationPosition;
            CopyContacts(entry.Span);
            for (int step = LANE_FIRST_STEP; step <= LANE_LAST_STEP; step++)
            {
                float offset = step * entry.HalfWidth;
                for (int s = 0; s < 2; s++)
                {
                    int side = s == 0 ? 1 : -1;
                    ShipRoute candidate = ShipSideLane.Build(request.Route, request.StartDistance, position, blockStart,
                        blockEnd, entry.HalfLength, offset, side);
                    if (!IsClear(candidate, position.y, entry.HalfWidth)) continue;
                    ShipSpeedProfile planned = _planner.Plan(request.WithRoute(candidate, 0f));
                    if (planned == null) continue;
                    lane = candidate;
                    profile = planned;
                    return true;
                }
            }
            return false;
        }

        // The lane's legs (the first three pieces; the rest is the original route) miss every map obstacle on the layer.
        private bool IsClear(ShipRoute lane, float height, float clearance)
        {
            int legs = Mathf.Min(LANE_LEGS, lane.Pieces.Count);
            for (int i = 0; i < legs; i++)
            {
                ShipRoutePiece piece = lane.Pieces[i];
                if (!ShipAvoidancePlanner.IsSegmentClear(piece.Start, piece.End, _contacts, height, 0f, clearance))
                    return false;
            }
            return true;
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

        private static float LegsLength(ShipRoute lane)
        {
            float length = 0f;
            int legs = Mathf.Min(LANE_LEGS, lane.Pieces.Count);
            for (int i = 0; i < legs; i++) length += lane.Pieces[i].Length;
            return length;
        }

        private void CopyContacts(ShipHullSpan span)
        {
            if (!_hasContacts)
            {
                _obstacles.CopyContacts(_allContacts);
                _hasContacts = true;
            }
            _contacts.Clear();
            foreach (ObstacleContact contact in _allContacts)
            {
                if (!contact.IsShip && span.Overlaps(new ShipHullSpan(contact.Bottom, contact.Top))) _contacts.Add(contact);
            }
        }

        private void Read(Entry entry)
        {
            IShipNavigationAgent agent = entry.Agent;
            Vector3 position = agent.NavigationPosition;
            entry.Span = agent.NavigationHullSpan;
            entry.IsPlaced = true;
            entry.Plans = false;
            entry.Profile = null;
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
                    return;
                }
                entry.State = state;
                forward = Planar(state.Forward);
                entry.Plans = IsEnabled && state.IsFlying && state.Route != null && state.RouteSpeed > 0f;
                // Not planning now (toggle off, paused, pivoting, braking): drop a plan it may still fly.
                if (!entry.Plans) entry.Avoidance.SetSpeedPlan(state.Revision, null);
            }
            entry.Box = new ShipHullBox(new Vector2(position.x, position.z), forward, entry.HalfLength, entry.HalfWidth);
        }

        // Rule 4: the plan looks as far ahead as the hull needs to swing a quarter turn from rest, and at least as long as
        // it takes to stop from route speed.
        private static float Window(float rotationSpeed, float acceleration, float routeSpeed) =>
            Mathf.Max(QUARTER_TURN_DEGREES / Mathf.Max(rotationSpeed, Mathf.Epsilon),
                routeSpeed / Mathf.Max(acceleration, Mathf.Epsilon));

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
            // The route revision of its last side lane, and where that lane's own legs end (route distance).
            public int LaneRevision = -1;
            public float LaneLegsEnd;
            // Planning tick when the current run of holds began; held longer than its window = aged (plans first).
            public float HoldSince;
            // Why its last plan failed (diagnostics: debug cheat, hold log).
            public string HoldNote = "";
            public bool IsAged;
            public float Window;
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
