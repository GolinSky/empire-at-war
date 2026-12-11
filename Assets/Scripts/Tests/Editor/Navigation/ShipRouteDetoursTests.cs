using System.Collections.Generic;
using EmpireAtWar.Battle.Navigation;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Movement
{
    // Plan Ship_Speed_Planning_SIPP, R1–R3 and T1: routes are built around ship hull boxes, slots never cross, slow
    // start arcs.
    [Category("Navigation")]
    public sealed class ShipRouteDetoursTests
    {
        private const float OWN_HALF_LENGTH = 40f;
        private const float OWN_HALF_WIDTH = 20f;
        private const float OTHER_HALF_LENGTH = 60f;
        private const float OTHER_HALF_WIDTH = 30f;
        private static readonly ObstacleContact[] _noContacts = new ObstacleContact[0];

        [Test]
        public void ParkedShipOnTheLeg_RouteGoesAroundIt()
        {
            List<Vector3> waypoints = Leg();
            var parked = new ShipRouteBlocker(Hull(new Vector2(5f, 300f), Vector2.up), false);

            Insert(waypoints, parked);

            Assert.That(waypoints.Count, Is.GreaterThan(2), "A detour was inserted.");
            AssertClear(waypoints, parked);
            Assert.That(waypoints[1].x, Is.LessThan(0f), "It passes on the side away from the parked hull.");
        }

        [Test]
        public void OncomingShip_IsPassedKeepingRight()
        {
            List<Vector3> waypoints = Leg();
            // Its path from z 600 to 300, hull-wide.
            var path = new ShipHullBox(new Vector2(0f, 450f), Vector2.down, 150f + OTHER_HALF_LENGTH, OTHER_HALF_WIDTH);
            var oncoming = new ShipRouteBlocker(path, true);

            Insert(waypoints, oncoming);

            Assert.That(waypoints.Count, Is.GreaterThan(2));
            Assert.That(waypoints[1].x, Is.GreaterThan(0f), "Right of a route heading +z is +x.");
            AssertClear(waypoints, oncoming);
        }

        [Test]
        public void ShipBesideTheLeg_RouteUnchanged()
        {
            List<Vector3> waypoints = Leg();
            var beside = new ShipRouteBlocker(Hull(new Vector2(200f, 300f), Vector2.up), false);

            Insert(waypoints, beside);

            Assert.That(waypoints.Count, Is.EqualTo(2));
        }

        // T1: a long hull lying across the leg blocks it although its center is far to the side (a radius circle of
        // its width missed it).
        [Test]
        public void LongHullAcrossTheLeg_FarCenter_StillBlocks()
        {
            List<Vector3> waypoints = Leg();
            var across = new ShipRouteBlocker(new ShipHullBox(new Vector2(150f, 300f), Vector2.right, 200f, 20f), false);

            Insert(waypoints, across);

            Assert.That(waypoints.Count, Is.GreaterThan(2));
            AssertClear(waypoints, across);
        }

        [Test]
        public void MinimumCostAssignment_FindsTheCheapestPairing()
        {
            double[,] cost = { { 4, 1, 3 }, { 2, 0, 5 }, { 3, 2, 2 } };
            var assignment = new int[3];

            MinimumCostAssignment.Solve(3, 3, (row, column) => cost[row, column], assignment);

            Assert.That(assignment, Is.EqualTo(new[] { 1, 0, 2 }), "1 + 2 + 2 = 5 is the minimum.");
        }

        [Test]
        public void TargetFarAstern_StartsOnAnArc_CloseAstern_TurnsInPlace()
        {
            const float TURN_RADIUS = 100f;
            Assert.That(ShipRoutePlanner.IsPivotStart(Vector3.forward, Vector3.back * 500f, TURN_RADIUS), Is.False);
            Assert.That(ShipRoutePlanner.IsPivotStart(Vector3.forward, Vector3.back * 30f, TURN_RADIUS), Is.True);
        }

        private static List<Vector3> Leg() => new List<Vector3> { Vector3.zero, Vector3.forward * 800f };

        private static ShipHullBox Hull(Vector2 center, Vector2 forward) =>
            new ShipHullBox(center, forward, OTHER_HALF_LENGTH, OTHER_HALF_WIDTH);

        private static void Insert(List<Vector3> waypoints, ShipRouteBlocker blocker) =>
            ShipRouteDetours.Insert(waypoints, new[] { blocker }, OWN_HALF_LENGTH, OWN_HALF_WIDTH, _noContacts, 0f, 0f,
                0f);

        // The own hull (unpadded), heading along each leg, never touches the blocker's box.
        private static void AssertClear(List<Vector3> waypoints, ShipRouteBlocker blocker)
        {
            for (int i = 0; i < waypoints.Count - 1; i++)
            {
                var a = new Vector2(waypoints[i].x, waypoints[i].z);
                var b = new Vector2(waypoints[i + 1].x, waypoints[i + 1].z);
                Vector2 forward = (b - a).normalized;
                for (float t = 0f; t <= 1f; t += 0.01f)
                {
                    var own = new ShipHullBox(Vector2.Lerp(a, b, t), forward, OWN_HALF_LENGTH, OWN_HALF_WIDTH);
                    Assert.That(ShipHullBox.Overlaps(own, blocker.Box), Is.False, $"Leg {i} at {t:F2} cuts the ship.");
                }
            }
        }
    }
}
