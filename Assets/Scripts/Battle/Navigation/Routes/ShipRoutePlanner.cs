using System.Collections.Generic;
using UnityEngine;
using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.Navigation
{
    internal static class ShipRoutePlanner
    {
        // A first leg more than this many degrees off the bow is behind the beam.
        private const float PIVOT_START_ANGLE = 90f;
        // Same shares as ShipTangentRouteBuilder's start arcs (full, 2/3, 1/3 of the turn radius).
        private const int START_ARC_SHARES = 3;

        public static ShipRoutePlan Build(
            IShipNavigationAgent agent,
            Vector3 forward,
            Vector3 destination,
            IReadOnlyList<ObstacleContact> contacts,
            IShipPathGraph pathGraph,
            List<Vector3> waypoints,
            float heightTolerance,
            float clearance,
            int registrationId,
            IReadOnlyList<ShipRouteBlocker> shipBlockers = null,
            IReadOnlyList<Vector3> groupPath = null)
        {
            // Routes fly at base height; the live height carries the ship's height offset (plan Ship_Height_Separation).
            Vector3 origin = agent.NavigationPosition;
            origin.y = agent.NavigationHeight;
            if ((destination - origin).sqrMagnitude < 0.000001f)
                return BuildStationaryPlan(origin, forward);
            bool allowEscape = !ShipAvoidancePlanner.IsPointClear(
                origin, contacts, agent.NavigationHeight, heightTolerance, clearance);
            float minimumTurnRadius = ShipRotationKinematics.CalculateMinimumTurnRadius(
                Mathf.Max(agent.NavigationSpeed, 0f),
                Mathf.Max(agent.NavigationRotationSpeed, Mathf.Epsilon));
            pathGraph.SetHeading(forward, minimumTurnRadius);
            waypoints.Clear();
            var ship = agent as IShipAvoidanceAgent;
            bool isLane = ship != null && TryBuildLane(groupPath, ship.OrderFormation, origin, destination, contacts,
                agent.NavigationHeight, heightTolerance, clearance, allowEscape, waypoints);
            if (isLane)
            {
                pathGraph.ForgetRouteCorners();
            }
            else if (ShipAvoidancePlanner.IsSegmentClear(
                    origin, destination, contacts, agent.NavigationHeight,
                    heightTolerance, clearance, allowEscape) && pathGraph.IsUnpenalizedSegment(origin, destination))
            {
                waypoints.Add(origin);
                waypoints.Add(destination);
            }
            else if (!pathGraph.TryFindPath(destination, agent.NavigationHeight, waypoints))
            {
                return BuildStationaryPlan(origin, forward);
            }
            var context = new ShipTangentFailureSnapshot.AgentContext
            {
                IsAvailable = true, RegistrationId = registrationId, CurrentSpeed = agent.NavigationCurrentSpeed,
                Clearance = clearance, Height = agent.NavigationHeight
            };
            // T3: the goal's bearing decides, never a first leg (a sideways detour leg made ships pivot with the target
            // ahead and room in front, battle 2026-12-11 20:33).
            bool pivotStart = IsPivotStart(forward, destination - origin, minimumTurnRadius);
            ShipRoute lane = ShipTangentRouteBuilder.Build(pathGraph, waypoints, forward, minimumTurnRadius, allowEscape,
                context, pivotStart);
            // T2: round parked ships, other orders' slots and oncoming ships as arcs. A navigation agent outside speed
            // planning: a square of its navigation radius.
            // Mates on lanes of the same path are no obstacles for a ship on its own lane: lanes never cross (T7).
            IReadOnlyList<ShipRouteBlocker> blockers = isLane ? WithoutLaneMates(shipBlockers) : shipBlockers;
            ShipRoute route = ShipHullDetours.Build(pathGraph, waypoints, forward, minimumTurnRadius, allowEscape, context,
                pivotStart, lane, blockers, DetourHull(agent), out Vector3? shipDetour, out bool isShipBlocked);
            if (isLane && !ReferenceEquals(route, lane))
            {
                // The way round a hull leaves the lane and may cross the mates' lanes: prefer one clear of them too.
                ShipRoute clear = ShipHullDetours.Build(pathGraph, waypoints, forward, minimumTurnRadius, allowEscape,
                    context, pivotStart, lane, shipBlockers, DetourHull(agent), out Vector3? clearDetour,
                    out bool isStillBlocked);
                if (!isStillBlocked)
                {
                    route = clear;
                    shipDetour = clearDetour;
                }
            }
            // A lane left for a way round a hull is a route of its own: its ship is timed against its mates again.
            route.IsGroupLane = isLane && ReferenceEquals(route, lane);
            Vector3? detour = shipDetour ?? (waypoints.Count > 2 ? waypoints[1] : (Vector3?)null);
            float turnDuration = Vector3.Angle(forward, route.InitialTangent) <= 1f ? 0f : ShipRotationKinematics.CalculateTurnDuration(
                Quaternion.LookRotation(PlanarGeometry.NormalizeDirection(forward, Vector3.forward), Vector3.up),
                route.InitialTangent, Mathf.Max(agent.NavigationRotationSpeed, Mathf.Epsilon));
            return new ShipRoutePlan(route, destination, detour, turnDuration, isShipBlocked: isShipBlocked);
        }

        /// <summary>
        /// A goal behind the beam turns the hull in place and then flies straight: brake, pivot, go. A start arc
        /// to a point astern is a wide loop whose side is a coin flip. A ship under way brakes first
        /// (<c>ShipMoveComponent</c> brakes when the route does not leave along the bow) and pivots from rest.
        /// </summary>
        internal static bool IsPivotStart(Vector3 forward, Vector3 goalOffset) =>
            Vector3.Angle(PlanarGeometry.Flatten(forward), PlanarGeometry.Flatten(goalOffset)) > PIVOT_START_ANGLE;

        /// <summary>
        /// R2/T3 (plan Ship_Speed_Planning_SIPP): the goal behind the beam and closer than the tightest start arc (one
        /// third of the full-speed turn radius) spans: turn in place. Farther astern the start arc swings round at
        /// reduced speed. Only the goal's bearing counts, never the first leg.
        /// </summary>
        internal static bool IsPivotStart(Vector3 forward, Vector3 goalOffset, float turnRadius) =>
            IsPivotStart(forward, goalOffset) &&
            PlanarGeometry.Flatten(goalOffset).magnitude < 2f * turnRadius / START_ARC_SHARES;

        /// <summary>The hull the detours round other ships are planned for; a navigation agent outside speed planning is
        /// a square of its navigation radius.</summary>
        internal static ShipDetourHull DetourHull(IShipNavigationAgent agent)
        {
            var ship = agent as IShipAvoidanceAgent;
            return new ShipDetourHull(ship != null ? ship.HullHalfLength : agent.NavigationRadius,
                ship != null ? ship.HullHalfWidth : agent.NavigationRadius, Mathf.Max(agent.NavigationSpeed, 0f),
                agent.NavigationCurrentSpeed, agent.NavigationRotationSpeed);
        }

        /// <summary>
        /// T7 (plan Ship_Speed_Planning_SIPP): the ship's lane of its group's center path, kept only when every leg is
        /// clear of the map for this ship (its own clearance and height); otherwise the ship plans its own route.
        /// </summary>
        private static bool TryBuildLane(IReadOnlyList<Vector3> groupPath, ShipGroupFormation formation,
            Vector3 origin, Vector3 destination, IReadOnlyList<ObstacleContact> contacts, float height,
            float heightTolerance, float clearance, bool allowEscape, List<Vector3> waypoints)
        {
            if (!ShipGroupLane.TryBuild(groupPath, formation, origin, destination, waypoints))
            {
                return false;
            }
            for (int i = 1; i < waypoints.Count; i++)
            {
                if (ShipAvoidancePlanner.IsSegmentClear(waypoints[i - 1], waypoints[i], contacts, height,
                        heightTolerance, clearance, allowEscape && i == 1))
                {
                    continue;
                }
                waypoints.Clear();
                return false;
            }
            return true;
        }

        private static List<ShipRouteBlocker> WithoutLaneMates(IReadOnlyList<ShipRouteBlocker> blockers)
        {
            var others = new List<ShipRouteBlocker>();
            if (blockers == null)
            {
                return others;
            }
            foreach (ShipRouteBlocker blocker in blockers)
            {
                if (!blocker.IsLaneMate)
                {
                    others.Add(blocker);
                }
            }
            return others;
        }

        private static ShipRoutePlan BuildStationaryPlan(Vector3 origin, Vector3 forward)
        {
            Vector3 direction = PlanarGeometry.NormalizeDirection(forward, Vector3.forward);
            var piece = new ShipRoutePiece(origin, Mathf.Atan2(direction.x, direction.z), 0f, 0f);
            return new ShipRoutePlan(new ShipRoute(new[] { piece }), origin, null, 0f, true);
        }
    }
}
