using System;
using System.Collections.Generic;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Globalization;
using EmpireAtWar.Platform.Diagnostics;
#endif

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// Owns the avoidance snapshots (plan Ship_Height_Avoidance, A1): every <see cref="SNAPSHOT_INTERVAL"/> it copies
    /// every registered ship, solves <see cref="ShipAvoidanceJob"/> off the main thread and applies each result once,
    /// on the frame its job completes. Own grid and snapshot: spacing results wait for the plan queue.
    /// </summary>
    internal sealed class ShipAvoidanceCoordinator : IDisposable
    {
        // The spacing snapshot interval, reused (plan rule "No magic values").
        internal const float SNAPSHOT_INTERVAL = 0.2f;
        private static readonly ProfilerMarker _snapshotMarker = new ProfilerMarker("Battle.Avoidance.Snapshot");
        private static readonly ProfilerMarker _applyMarker = new ProfilerMarker("Battle.Avoidance.Apply");
        private readonly ShipAvoidanceBatch _batch = new ShipAvoidanceBatch();
        private readonly Dictionary<int, Entry> _entries = new Dictionary<int, Entry>();
        private readonly List<Entry> _snapshot = new List<Entry>();
        private readonly List<ObstacleContact> _contacts = new List<ObstacleContact>();
        private readonly IMapObstacleContactProvider _obstacles;
        private float _nextSnapshot;
        private float _snapshotTime;

        public bool IsEnabled { get; set; } = true;
        public int Bends { get; private set; }
        public int Blocked { get; private set; }
        public int Saturated { get; private set; }
        /// <summary>Ship-snapshots of flying / standing ships, and of those overlapping a ship on their own layer.</summary>
        public int FlyingSamples { get; private set; }
        public int StandingSamples { get; private set; }
        public int FlyingInContact { get; private set; }
        public int StandingInContact { get; private set; }

        public ShipAvoidanceCoordinator(IMapObstacleContactProvider obstacles) => _obstacles = obstacles;

        public void Register(int id, IShipNavigationAgent agent) => _entries.Add(id, new Entry(agent));
        public void Unregister(int id) => _entries.Remove(id);

        public void Tick(float now)
        {
            if (_batch.TryComplete()) Apply();
            if (_batch.IsScheduled || now < _nextSnapshot || _entries.Count == 0) return;
            using (_snapshotMarker.Auto())
            {
                _nextSnapshot = now + SNAPSHOT_INTERVAL;
                _snapshotTime = now;
                _batch.EnsureCapacity(_entries.Count);
                _snapshot.Clear();
                var inputs = _batch.Inputs;
                float maxRadius = 0f;
                float maxSpeed = 0f;
                foreach (KeyValuePair<int, Entry> pair in _entries)
                {
                    ShipAvoidanceInput input = Read(pair.Key, pair.Value);
                    inputs[_snapshot.Count] = input;
                    _snapshot.Add(pair.Value);
                    if (!input.Valid) continue;
                    maxRadius = math.max(maxRadius, input.Radius);
                    maxSpeed = math.max(maxSpeed, math.max(input.Speed, input.RouteSpeed));
                }
                CopyObstacles();
                _batch.Schedule(_snapshot.Count, maxRadius, maxSpeed, SNAPSHOT_INTERVAL);
            }
        }

        public void Dispose() => _batch.Dispose();

        private ShipAvoidanceInput Read(int id, Entry entry)
        {
            IShipNavigationAgent agent = entry.Agent;
            Vector3 position = agent.NavigationPosition;
            ShipHullSpan span = agent.NavigationHullSpan;
            var input = new ShipAvoidanceInput
            {
                RegistrationId = id,
                Position = new float2(position.x, position.z),
                Destination = new float2(position.x, position.z),
                Radius = agent.NavigationRadius,
                Bottom = span.Bottom,
                Top = span.Top,
                Valid = true
            };
            entry.CanBend = false;
            // A navigation agent outside avoidance is a standing ship to the others.
            if (entry.Avoidance == null) return input;
            if (!entry.Avoidance.TryGetAvoidanceState(out ShipAvoidanceState state))
            {
                input.Valid = false;
                return input;
            }
            entry.CanBend = IsEnabled && state.CanBend;
            input.Revision = state.Revision;
            input.Forward = Planar(state.Forward);
            input.AimPoint = new float2(state.AimPoint.x, state.AimPoint.z);
            input.Destination = new float2(state.Destination.x, state.Destination.z);
            input.Speed = state.Speed;
            input.YawRate = state.YawRate;
            input.RouteSpeed = state.RouteSpeed;
            input.Acceleration = state.Acceleration;
            input.RotationSpeed = agent.NavigationRotationSpeed;
            input.TurnAcceleration = state.TurnAcceleration;
            input.TravelLeft = state.TravelLeft;
            input.LastSide = state.LastSide;
            input.Flying = state.IsFlying;
            input.CanBend = entry.CanBend;
            return input;
        }

        private void CopyObstacles()
        {
            _obstacles.CopyContacts(_contacts);
            var obstacles = _batch.Obstacles;
            obstacles.Clear();
            for (int i = 0; i < _contacts.Count; i++)
            {
                ObstacleContact contact = _contacts[i];
                if (contact.IsShip) continue;
                obstacles.Add(new ShipAvoidanceObstacle
                {
                    Position = new float2(contact.Position.x, contact.Position.z), Radius = contact.Radius,
                    Bottom = contact.Bottom, Top = contact.Top
                });
            }
        }

        private void Apply()
        {
            using (_applyMarker.Auto())
            {
                int flyingInContact = 0;
                int standingInContact = 0;
                int flying = 0;
                int standing = 0;
                for (int i = 0; i < _batch.Count; i++)
                {
                    ShipAvoidanceInput input = _batch.Inputs[i];
                    ShipAvoidanceResult result = _batch.Results[i];
                    if (!input.Valid) continue;
                    if (input.Flying) flying++;
                    else standing++;
                    if (result.InContact && input.Flying) flyingInContact++;
                    else if (result.InContact) standingInContact++;
                    if (result.Saturated) Saturated++;
                    if (result.Blocked) Blocked++;
                    Entry entry = _snapshot[i];
                    if (entry.Avoidance == null || !_entries.TryGetValue(input.RegistrationId, out Entry current) ||
                        !ReferenceEquals(current, entry)) continue;
                    // A ship that may not bend now (last lookahead, avoidance off) drops a bend it still flies.
                    if (entry.CanBend && result.Side != 0)
                    {
                        Bends++;
                        entry.Avoidance.SetAvoidanceBend(result.Revision,
                            new Vector3(result.Heading.x, 0f, result.Heading.y));
                    }
                    else
                    {
                        entry.Avoidance.SetAvoidanceBend(result.Revision, null);
                    }
                }
                FlyingSamples += flying;
                StandingSamples += standing;
                FlyingInContact += flyingInContact;
                StandingInContact += standingInContact;
                Record(flying, standing, flyingInContact, standingInContact);
            }
        }

        private static float2 Planar(Vector3 direction)
        {
            var planar = new float2(direction.x, direction.z);
            float length = math.length(planar);
            return length > float.Epsilon ? planar / length : new float2(0f, 1f);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private const string HEADER = "time,flying,standing,flyingInContact,standingInContact,bends,blocked,saturated";
        private static readonly TelemetryLog _log = new TelemetryLog("_avoidance.csv", HEADER);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Install() => _log.Install();
#endif

        // Telemetry only: ships in contact on their own layer per snapshot, and the running counters.
        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private void Record(int flying, int standing, int flyingInContact, int standingInContact)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _log.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0:F2},{1},{2},{3},{4},{5},{6},{7}",
                _snapshotTime, flying, standing, flyingInContact, standingInContact, Bends, Blocked, Saturated));
#endif
        }

        private sealed class Entry
        {
            public readonly IShipNavigationAgent Agent;
            public readonly IShipAvoidanceAgent Avoidance;
            // The snapshot let this ship bend: only then does its result reach it.
            public bool CanBend;

            public Entry(IShipNavigationAgent agent)
            {
                Agent = agent;
                Avoidance = agent as IShipAvoidanceAgent;
            }
        }
    }
}
