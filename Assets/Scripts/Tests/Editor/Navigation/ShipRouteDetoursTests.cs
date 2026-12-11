using System.Collections.Generic;
using EmpireAtWar.Battle.Navigation;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Movement
{
    // Plan Ship_Speed_Planning_SIPP, R1–R3: routes are built around ships, slots never cross, slow start arcs.
    [Category("Navigation")]
    public sealed class ShipRouteDetoursTests
    {
        private const float OWN_RADIUS = 20f;
        private const float OTHER_RADIUS = 30f;
        private static readonly ObstacleContact[] _noContacts = new ObstacleContact[0];

        [Test]
        public void ParkedShipOnTheLeg_RouteGoesAroundIt()
        {
            List<Vector3> waypoints = Leg();
            var parked = new ShipRouteBlocker(new Vector2(5f, 300f), new Vector2(5f, 300f), OTHER_RADIUS, false);

            ShipRouteDetours.Insert(waypoints, new[] { parked }, OWN_RADIUS, _noContacts, 0f, 0f, 0f);

            Assert.That(waypoints.Count, Is.GreaterThan(2), "A detour was inserted.");
            AssertClear(waypoints, parked, OWN_RADIUS + OTHER_RADIUS);
            Assert.That(waypoints[1].x, Is.LessThan(0f), "It passes on the side away from the parked hull.");
        }

        [Test]
        public void OncomingShip_IsPassedKeepingRight()
        {
            List<Vector3> waypoints = Leg();
            var oncoming = new ShipRouteBlocker(new Vector2(0f, 500f), new Vector2(0f, 100f), OTHER_RADIUS, true);

            ShipRouteDetours.Insert(waypoints, new[] { oncoming }, OWN_RADIUS, _noContacts, 0f, 0f, 0f);

            Assert.That(waypoints.Count, Is.GreaterThan(2));
            Assert.That(waypoints[1].x, Is.GreaterThan(0f), "Right of a route heading +z is +x.");
            AssertClear(waypoints, oncoming, OWN_RADIUS + OTHER_RADIUS);
        }

        [Test]
        public void ShipBesideTheLeg_RouteUnchanged()
        {
            List<Vector3> waypoints = Leg();
            var beside = new ShipRouteBlocker(new Vector2(200f, 300f), new Vector2(200f, 300f), OTHER_RADIUS, false);

            ShipRouteDetours.Insert(waypoints, new[] { beside }, OWN_RADIUS, _noContacts, 0f, 0f, 0f);

            Assert.That(waypoints.Count, Is.EqualTo(2));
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

        private static List<Vector3> Leg() => new List<Vector3> { Vector3.zero, Vector3.forward * 600f };

        private static void AssertClear(List<Vector3> waypoints, ShipRouteBlocker blocker, float reach)
        {
            for (int i = 0; i < waypoints.Count - 1; i++)
            {
                for (float t = 0f; t <= 1f; t += 0.01f)
                {
                    Vector3 point = Vector3.Lerp(waypoints[i], waypoints[i + 1], t);
                    Vector2 planar = new Vector2(point.x, point.z);
                    Vector2 span = blocker.To - blocker.From;
                    float along = span.sqrMagnitude > 0f
                        ? Mathf.Clamp01(Vector2.Dot(planar - blocker.From, span) / span.sqrMagnitude)
                        : 0f;
                    float distance = Vector2.Distance(planar, blocker.From + span * along);
                    Assert.That(distance, Is.GreaterThanOrEqualTo(reach - 0.01f), $"Leg {i} at {t:F2} cuts the ship.");
                }
            }
        }
    }
}
