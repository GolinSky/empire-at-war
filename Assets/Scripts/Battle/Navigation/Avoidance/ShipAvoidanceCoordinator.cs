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
        private static readonly ProfilerMarker _planMarker = new ProfilerMarker("Battle.Avoidance.Plan");
        private readonly Dictionary<int, Entry> _entries = new Dictionary<int, Entry>();
        private readonly List<Entry> _order = new List<Entry>();
        private readonly List<ShipAvoidanceDebugShip> _debugShips = new List<ShipAvoidanceDebugShip>();
        private readonly ShipReservationTable _table = new ShipReservationTable();
        private readonly ShipSpeedPlanner _planner;
        private float _nextPlan;
        private float _planTime;

        public ShipAvoidanceCoordinator() => _planner = new ShipSpeedPlanner(_table);

        // Off by default until the speed planning is proven in battle (plan Ship_Speed_Planning_SIPP, P6).
        public bool IsEnabled { get; set; }
        /// <summary>Debug cheat: when set, every tick draws every registered ship's hull box (live pose).</summary>
        public IShipAvoidanceDebugView DebugView { get; set; }
        /// <summary>Running counts: plans made, and holds (no plan found).</summary>
        public int Plans { get; private set; }
        public int Holds { get; private set; }

        public void Register(int id, IShipNavigationAgent agent) => _entries.Add(id, new Entry(id, agent));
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
            foreach (Entry entry in _entries.Values)
            {
                Read(entry);
                if (!entry.IsPlaced) continue;
                if (entry.Plans) _order.Add(entry);
                else _table.ReserveStanding(entry.Box, entry.Span);
            }
            // Rule 3: larger hulls plan first and keep their speed; smaller ones time around them.
            _order.Sort((a, b) => a.HalfLength != b.HalfLength ? b.HalfLength.CompareTo(a.HalfLength) : a.Id.CompareTo(b.Id));
            int holds = 0;
            int traffic = 0;
            foreach (Entry entry in _order)
            {
                ShipAvoidanceState state = entry.State;
                var request = new ShipSpeedRequest(state.Route, state.RouteDistance, state.Speed, state.RouteSpeed,
                    state.Acceleration, entry.HalfLength, entry.HalfWidth, entry.Span,
                    Window(entry.Agent.NavigationRotationSpeed, state.Acceleration, state.RouteSpeed));
                ShipSpeedProfile profile = _planner.Plan(request);
                if (profile == null)
                {
                    // Rule 6: no safe plan in the window: brake to a stop on the route; others plan around that.
                    profile = Hold(state);
                    entry.DebugState = ShipAvoidanceDebugState.Holding;
                    holds++;
                }
                else
                {
                    entry.DebugState = _planner.LastSawTraffic ? ShipAvoidanceDebugState.Delayed
                        : ShipAvoidanceDebugState.Free;
                    if (_planner.LastSawTraffic) traffic++;
                }
                _table.ReserveMoving(profile, entry.HalfLength, entry.HalfWidth, entry.Span);
                entry.Avoidance.SetSpeedPlan(state.Revision, profile);
                Plans++;
            }
            Holds += holds;
            Record(_order.Count, _entries.Count - _order.Count, traffic, holds,
                (Stopwatch.GetTimestamp() - start) * 1000f / Stopwatch.Frequency);
        }

        private void Read(Entry entry)
        {
            IShipNavigationAgent agent = entry.Agent;
            Vector3 position = agent.NavigationPosition;
            entry.Span = agent.NavigationHullSpan;
            entry.IsPlaced = true;
            entry.Plans = false;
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
            var profile = new ShipSpeedProfile(state.Route, state.RouteDistance, state.Speed);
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
                _debugShips.Add(new ShipAvoidanceDebugShip(hull, position.y, entry.DebugState));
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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Install() => _log.Install();
#endif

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
