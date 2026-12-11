using System;
using System.Collections.Generic;
using Nebukam.Common;
using Nebukam.ORCA;
using Unity.Mathematics;
using UnityEngine;

namespace EmpireAtWar.Sandbox.ShipAvoidance
{
    /// <summary>
    /// Flies sandbox ships with N:ORCA as a black box: each step the library gets every ship's real position,
    /// real velocity and wanted velocity, and returns a safe velocity. The ship then steers toward it at its own
    /// turn rate. No avoidance logic lives here.
    /// </summary>
    public sealed class ShipAvoidanceSandboxSimulation : IDisposable
    {
        // Same as the battle audit metric: a pair overlaps when closer than this share of both radii.
        private const float OVERLAP_FRACTION = 0.9f;

        private readonly ORCABundle<Agent> _orca = new ORCABundle<Agent>();
        private readonly List<SandboxShip> _ships = new List<SandboxShip>();
        private float _fastestSpeed;
        private float _largestRadius;

        public ShipAvoidanceSandboxSimulation()
        {
            _orca.plane = AxisPair.XZ;
        }

        public IReadOnlyList<SandboxShip> Ships => _ships;
        public bool AvoidanceEnabled { get; set; } = true;
        public bool EveryoneSteers { get; set; }
        public float Elapsed { get; private set; }
        public float OverlapShipSeconds { get; private set; }
        public float ClosestApproach { get; private set; } = float.MaxValue;

        public int ArrivedCount
        {
            get
            {
                int count = 0;
                foreach (SandboxShip ship in _ships)
                {
                    count += ship.HasArrived ? 1 : 0;
                }

                return count;
            }
        }

        public void Add(SandboxShipClass shipClass, Vector2 position, float heading, Vector2 destination)
        {
            Agent agent = _orca.NewAgent(new float3(position.x, shipClass.Baseline, position.y));
            agent.radius = shipClass.Radius;
            agent.radiusObst = shipClass.Radius;
            agent.height = shipClass.HullHeight;
            agent.maxSpeed = shipClass.Speed;
            agent.timeHorizon = shipClass.QuarterTurnSeconds;
            _ships.Add(new SandboxShip(shipClass, agent, position, heading, destination));
            _fastestSpeed = Mathf.Max(_fastestSpeed, shipClass.Speed);
            _largestRadius = Mathf.Max(_largestRadius, shipClass.Radius);
        }

        public void Step(float deltaTime)
        {
            foreach (SandboxShip ship in _ships)
            {
                Vector2 preferred = ship.PreferredVelocity();
                Vector2 velocity = ship.Velocity;
                // A standing ship never moves on its own; a ship that holds its course is avoided by the others.
                ship.Steers = AvoidanceEnabled && !ship.HasArrived && (EveryoneSteers || ship.Class.Yields);

                Agent agent = ship.Agent;
                agent.pos = new float3(ship.Position.x, ship.Class.Baseline, ship.Position.y);
                agent.velocity = new float3(velocity.x, 0f, velocity.y);
                agent.prefVelocity = new float3(preferred.x, 0f, preferred.y);
                agent.navigationEnabled = ship.Steers;
                // Far enough to see the fastest ship coming for one look-ahead.
                agent.neighborDist = (ship.Class.Speed + _fastestSpeed) * agent.timeHorizon + _largestRadius;
            }

            _orca.orca.Run(deltaTime);

            foreach (SandboxShip ship in _ships)
            {
                float3 safe = ship.Agent.velocity;
                ship.Step(ship.Steers ? new Vector2(safe.x, safe.z) : ship.PreferredVelocity(), deltaTime);
            }

            MeasureOverlaps(deltaTime);
            Elapsed += deltaTime;
        }

        public void Dispose()
        {
            _orca.Dispose();
        }

        private void MeasureOverlaps(float deltaTime)
        {
            foreach (SandboxShip ship in _ships)
            {
                ship.IsOverlapping = false;
            }

            for (int i = 0; i < _ships.Count; i++)
            {
                for (int j = i + 1; j < _ships.Count; j++)
                {
                    SandboxShip a = _ships[i];
                    SandboxShip b = _ships[j];
                    if (!HullSpansOverlap(a.Class, b.Class))
                    {
                        continue;
                    }

                    float approach = Vector2.Distance(a.Position, b.Position) / (a.Class.Radius + b.Class.Radius);
                    ClosestApproach = Mathf.Min(ClosestApproach, approach);
                    if (approach < OVERLAP_FRACTION)
                    {
                        a.IsOverlapping = true;
                        b.IsOverlapping = true;
                    }
                }
            }

            foreach (SandboxShip ship in _ships)
            {
                OverlapShipSeconds += ship.IsOverlapping ? deltaTime : 0f;
            }
        }

        private static bool HullSpansOverlap(SandboxShipClass a, SandboxShipClass b)
        {
            return a.Baseline <= b.Baseline + b.HullHeight && b.Baseline <= a.Baseline + a.HullHeight;
        }
    }
}
