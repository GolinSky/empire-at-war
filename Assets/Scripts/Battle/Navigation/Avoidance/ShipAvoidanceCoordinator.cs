using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities.Ships;
using Nebukam.Common;
using Nebukam.ORCA;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using Agent = Nebukam.ORCA.Agent;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Globalization;
using EmpireAtWar.Platform.Diagnostics;
#endif

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// Drives the N:ORCA library as a black box (plan Ship_Avoidance_NOrca, rules 1–7): every
    /// <see cref="SNAPSHOT_INTERVAL"/> it copies every registered ship into one library agent, solves off the main
    /// thread and hands each steering ship its safe velocity on the frame the solve completes. The only file that
    /// names <c>Nebukam.*</c> types.
    /// </summary>
    internal sealed class ShipAvoidanceCoordinator : IDisposable
    {
        // The spacing snapshot interval, reused (plan rule "No magic values").
        internal const float SNAPSHOT_INTERVAL = 0.2f;
        // A safe velocity this close to the wanted one means nothing is in the way (rule 5), units per second.
        private const float UNCHANGED_VELOCITY = 0.01f;
        // Telemetry: a ship capped below this speed waits; the follower drops a bend there too.
        private const float WAITING_SPEED = ShipPursuitFollower.PIVOT_SPEED;
        private const float QUARTER_TURN_DEGREES = 90f;
        private static readonly ProfilerMarker _snapshotMarker = new ProfilerMarker("Battle.Avoidance.Snapshot");
        private static readonly ProfilerMarker _applyMarker = new ProfilerMarker("Battle.Avoidance.Apply");
        // The only owner of N:ORCA types (plan Ship_Avoidance_NOrca, rule 1).
        private readonly ORCABundle<Agent> _orca = new ORCABundle<Agent>();
        private readonly Dictionary<int, Entry> _entries = new Dictionary<int, Entry>();
        private readonly List<Entry> _snapshot = new List<Entry>();
        private bool _isScheduled;
        private float _nextSnapshot;
        private float _snapshotTime;

        // Off by default until the N:ORCA adapter is proven in battle (plan Ship_Avoidance_NOrca, L0 → L5).
        public bool IsEnabled { get; set; }
        /// <summary>Results that changed a ship's velocity at or above <see cref="WAITING_SPEED"/>.</summary>
        public int Steering { get; private set; }
        /// <summary>Results that capped a ship below <see cref="WAITING_SPEED"/>.</summary>
        public int Waiting { get; private set; }

        public ShipAvoidanceCoordinator() => _orca.plane = AxisPair.XZ;

        public void Register(int id, IShipNavigationAgent agent) =>
            _entries.Add(id, new Entry(id, agent, _orca.NewAgent(float3.zero)));

        public void Unregister(int id)
        {
            if (!_entries.TryGetValue(id, out Entry entry)) return;
            _entries.Remove(id);
            _orca.agents.Remove(entry.Orca);
        }

        public void Tick(float now)
        {
            if (_isScheduled && _orca.orca.TryComplete())
            {
                _isScheduled = false;
                Apply();
            }
            if (_isScheduled || now < _nextSnapshot || _entries.Count == 0) return;
            using (_snapshotMarker.Auto())
            {
                _nextSnapshot = now + SNAPSHOT_INTERVAL;
                _snapshotTime = now;
                _snapshot.Clear();
                float maxRadius = 0f;
                float maxSpeed = 0f;
                foreach (Entry entry in _entries.Values)
                {
                    Read(entry);
                    _snapshot.Add(entry);
                    if (!entry.IsPlaced) continue;
                    maxRadius = math.max(maxRadius, entry.Radius);
                    maxSpeed = math.max(maxSpeed, math.max(entry.State.Speed, entry.State.RouteSpeed));
                }
                for (int i = 0; i < _snapshot.Count; i++) Write(_snapshot[i], maxRadius, maxSpeed);
                _orca.orca.Schedule(SNAPSHOT_INTERVAL);
                _isScheduled = true;
            }
        }

        public void Dispose()
        {
            if (_isScheduled) _orca.orca.Complete();
            _isScheduled = false;
            _orca.Dispose();
        }

        private void Read(Entry entry)
        {
            IShipNavigationAgent agent = entry.Agent;
            entry.Position = agent.NavigationPosition;
            entry.Span = agent.NavigationHullSpan;
            entry.Radius = agent.NavigationRadius;
            entry.IsPlaced = true;
            entry.HasState = false;
            entry.Steers = false;
            entry.State = default;
            entry.Preferred = Vector3.zero;
            // A navigation agent outside avoidance is a standing ship to the others.
            if (entry.Avoidance == null) return;
            // Rule 4: hyperspace arrival or not placed → others ignore it.
            if (!entry.Avoidance.TryGetAvoidanceState(out ShipAvoidanceState state))
            {
                entry.IsPlaced = false;
                return;
            }
            entry.HasState = true;
            entry.State = state;
            // Rule 3: only flying ships that may bend now steer, and only with the dev toggle on.
            entry.Steers = IsEnabled && state.IsFlying && state.CanBend;
            if (!state.IsFlying) return;
            entry.Preferred = Planar(state.AimPoint - entry.Position) * state.RouteSpeed;
        }

        // Rule 2: one agent per ship, every field from the live ship.
        private static void Write(Entry entry, float maxRadius, float maxSpeed)
        {
            Agent orca = entry.Orca;
            orca.pos = new float3(entry.Position.x, entry.Span.Bottom, entry.Position.z);
            orca.height = math.max(0f, entry.Span.Top - entry.Span.Bottom);
            orca.radius = entry.Radius;
            orca.radiusObst = entry.Radius;
            orca.collisionEnabled = entry.IsPlaced;
            orca.navigationEnabled = entry.Steers;
            Vector3 velocity = entry.HasState ? Planar(entry.State.Forward) * entry.State.Speed : Vector3.zero;
            orca.velocity = new float3(velocity.x, 0f, velocity.z);
            orca.prefVelocity = new float3(entry.Preferred.x, 0f, entry.Preferred.z);
            orca.maxSpeed = entry.HasState ? entry.State.RouteSpeed : 0f;
            if (!entry.Steers) return;
            float horizon = LookAhead(entry.Agent.NavigationRotationSpeed, entry.State.TurnAcceleration);
            orca.timeHorizon = horizon;
            orca.neighborDist = (entry.State.RouteSpeed + maxSpeed) * horizon + maxRadius;
        }

        /// <summary>Seconds for a quarter turn from rest: the turn itself plus reaching the turn rate.</summary>
        private static float LookAhead(float rotationSpeed, float turnAcceleration) =>
            QUARTER_TURN_DEGREES / math.max(rotationSpeed, math.EPSILON) +
            rotationSpeed / math.max(turnAcceleration, math.EPSILON);

        private void Apply()
        {
            using (_applyMarker.Auto())
            {
                for (int i = 0; i < _snapshot.Count; i++)
                {
                    Entry entry = _snapshot[i];
                    // Rule 6: a ship unregistered or re-registered since the snapshot gets nothing.
                    if (entry.Avoidance == null || !entry.HasState ||
                        !_entries.TryGetValue(entry.Id, out Entry current) || !ReferenceEquals(current, entry)) continue;
                    int revision = entry.State.Revision;
                    if (!entry.Steers)
                    {
                        entry.Avoidance.SetAvoidanceVelocity(revision, null);
                        continue;
                    }
                    float3 result = entry.Orca.velocity;
                    var safe = new Vector3(result.x, 0f, result.z);
                    // Rule 5: the wanted velocity back unchanged → nothing in the way.
                    if ((safe - entry.Preferred).sqrMagnitude <= UNCHANGED_VELOCITY * UNCHANGED_VELOCITY)
                    {
                        entry.Avoidance.SetAvoidanceVelocity(revision, null);
                        continue;
                    }
                    if (safe.magnitude < WAITING_SPEED) Waiting++;
                    else Steering++;
                    entry.Avoidance.SetAvoidanceVelocity(revision, safe);
                }
                Record();
            }
        }

        private static Vector3 Planar(Vector3 direction)
        {
            direction.y = 0f;
            float length = direction.magnitude;
            return length > float.Epsilon ? direction / length : Vector3.zero;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private const string HEADER = "time,flying,standing,flyingInContact,standingInContact,steering,waiting";
        private static readonly TelemetryLog _log = new TelemetryLog("_avoidance.csv", HEADER);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Install() => _log.Install();

        private bool IsInContact(Entry own)
        {
            for (int i = 0; i < _snapshot.Count; i++)
            {
                Entry other = _snapshot[i];
                if (ReferenceEquals(other, own) || !other.IsPlaced) continue;
                if (!(own.Span.Bottom < other.Span.Top && other.Span.Bottom < own.Span.Top)) continue;
                float contact = (own.Radius + other.Radius) * (1f - ShipSpacingJob.MIN_PENETRATION_FRACTION);
                float dx = own.Position.x - other.Position.x;
                float dz = own.Position.z - other.Position.z;
                if (dx * dx + dz * dz < contact * contact) return true;
            }
            return false;
        }
#endif

        // Telemetry only: ships overlapping a ship on their own layer per snapshot, and the running counters.
        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private void Record()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            int flying = 0;
            int standing = 0;
            int flyingInContact = 0;
            int standingInContact = 0;
            for (int i = 0; i < _snapshot.Count; i++)
            {
                Entry own = _snapshot[i];
                if (!own.IsPlaced) continue;
                bool isFlying = own.HasState && own.State.IsFlying;
                if (isFlying) flying++;
                else standing++;
                if (!IsInContact(own)) continue;
                if (isFlying) flyingInContact++;
                else standingInContact++;
            }
            _log.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0:F2},{1},{2},{3},{4},{5},{6}",
                _snapshotTime, flying, standing, flyingInContact, standingInContact, Steering, Waiting));
#endif
        }

        private sealed class Entry
        {
            public readonly int Id;
            public readonly IShipNavigationAgent Agent;
            public readonly IShipAvoidanceAgent Avoidance;
            public readonly Agent Orca;
            // Snapshot copy: read on the main thread before the solve, used again when its result arrives.
            public Vector3 Position;
            public ShipHullSpan Span;
            public float Radius;
            public bool IsPlaced;
            public bool HasState;
            public bool Steers;
            public ShipAvoidanceState State;
            public Vector3 Preferred;

            public Entry(int id, IShipNavigationAgent agent, Agent orca)
            {
                Id = id;
                Agent = agent;
                Avoidance = agent as IShipAvoidanceAgent;
                Orca = orca;
            }
        }
    }
}
