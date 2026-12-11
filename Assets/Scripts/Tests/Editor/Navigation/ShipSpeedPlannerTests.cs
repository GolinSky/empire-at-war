using EmpireAtWar.Battle.Navigation;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Movement
{
    // Plan Ship_Speed_Planning_SIPP, P1–P2: the SIPP-IP port plans a speed profile along one route around reservations.
    [Category("Navigation")]
    public sealed class ShipSpeedPlannerTests
    {
        private const float SPEED = 20f;
        private const float ACCELERATION = 10f;
        private const float HALF_LENGTH = 30f;
        private const float HALF_WIDTH = 10f;
        private const float WINDOW = 60f;
        private const int OWN = 1;
        private const int OTHER = 2;
        private static readonly ShipHullSpan _layer = new ShipHullSpan(-10f, 10f);
        private static readonly ShipHullSpan _otherLayer = new ShipHullSpan(50f, 70f);

        private readonly ShipReservationTable _table = new ShipReservationTable();
        private ShipSpeedPlanner _planner;

        [SetUp]
        public void SetUp()
        {
            _table.Clear();
            _planner = new ShipSpeedPlanner(_table);
        }

        [Test]
        public void FreeRoute_ReachesTheEndAtRouteSpeedAndStops()
        {
            ShipRoute route = Line(Vector3.zero, Vector3.forward * 600f);

            ShipSpeedProfile profile = _planner.Plan(Request(route));

            Assert.That(profile, Is.Not.Null);
            profile.Evaluate(profile.EndTime, out float end, out float endSpeed);
            Assert.That(end, Is.EqualTo(route.Length).Within(1f));
            Assert.That(endSpeed, Is.EqualTo(0f).Within(0.01f));
            float top = 0f;
            for (float t = 0f; t < profile.EndTime; t += 0.1f)
            {
                profile.Evaluate(t, out _, out float speed);
                top = Mathf.Max(top, speed);
                Assert.That(speed, Is.LessThanOrEqualTo(SPEED + 0.01f));
            }
            Assert.That(top, Is.EqualTo(SPEED).Within(0.01f));
        }

        [Test]
        public void ShipCrossingAhead_IsWaitedForAndNeverTouched()
        {
            ShipRoute route = Line(Vector3.zero, Vector3.forward * 600f);
            ShipSpeedProfile free = _planner.Plan(Request(route));
            // A ship crossing the route 200 ahead, at the crossing when the free plan would be.
            float meet = TimeAt(free, 200f);
            ShipSpeedProfile crossing = Cruise(new Vector3(-SPEED * meet, 0f, 200f), new Vector3(800f, 0f, 200f), SPEED);
            _table.ReserveMoving(OTHER, crossing, HALF_LENGTH, HALF_WIDTH, _layer);

            ShipSpeedProfile planned = _planner.Plan(Request(route));

            Assert.That(planned, Is.Not.Null);
            Assert.That(planned.EndTime, Is.GreaterThan(free.EndTime), "It waits or slows for the crossing ship.");
            for (float t = 0f; t < planned.EndTime; t += 0.05f)
            {
                ShipHullBox own = planned.HullAt(t, HALF_LENGTH, HALF_WIDTH);
                ShipHullBox other = crossing.HullAt(t, HALF_LENGTH, HALF_WIDTH);
                Assert.That(ShipHullBox.Overlaps(own, other), Is.False, $"Hulls touch at {t:F2} s.");
            }
        }

        [Test]
        public void ShipCrossingOnAnotherLayer_ChangesNothing()
        {
            ShipRoute route = Line(Vector3.zero, Vector3.forward * 600f);
            ShipSpeedProfile free = _planner.Plan(Request(route));
            _table.ReserveMoving(OTHER, Cruise(new Vector3(-400f, 0f, 200f), new Vector3(400f, 0f, 200f), SPEED), HALF_LENGTH,
                HALF_WIDTH, _otherLayer);

            ShipSpeedProfile planned = _planner.Plan(Request(route));

            Assert.That(planned.EndTime, Is.EqualTo(free.EndTime));
        }

        [Test]
        public void ShipStandingOnTheRoute_NoPlan()
        {
            ShipRoute route = Line(Vector3.zero, Vector3.forward * 600f);
            _table.ReserveStanding(OTHER, new ShipHullBox(new Vector2(0f, 300f), Vector2.right, HALF_LENGTH, HALF_WIDTH), _layer);

            Assert.That(_planner.Plan(Request(route)), Is.Null, "Speed alone cannot pass it: the caller holds the ship.");
        }

        [Test]
        public void ShipBesideTheRoute_ChangesNothing()
        {
            ShipRoute route = Line(Vector3.zero, Vector3.forward * 600f);
            ShipSpeedProfile free = _planner.Plan(Request(route));
            // Flying alongside, one beam apart plus a margin: hull boxes never touch.
            _table.ReserveMoving(OTHER, Cruise(new Vector3(2f * HALF_WIDTH + 5f, 0f, 0f), new Vector3(2f * HALF_WIDTH + 5f, 0f, 600f),
                SPEED), HALF_LENGTH, HALF_WIDTH, _layer);

            ShipSpeedProfile planned = _planner.Plan(Request(route));

            Assert.That(planned.EndTime, Is.EqualTo(free.EndTime));
        }

        // User rule 2026-12-11: avoidance never stops a ship. A plan slows it at most to the lowest speed level; it
        // reaches speed 0 only at the end of its route.
        [Test]
        public void CrossingShip_PlanNeverStopsBeforeTheRouteEnd()
        {
            ShipRoute route = Line(Vector3.zero, Vector3.forward * 600f);
            ShipSpeedProfile free = _planner.Plan(Request(route));
            float meet = TimeAt(free, 200f);
            _table.ReserveMoving(OTHER, Cruise(new Vector3(-SPEED * meet, 0f, 200f), new Vector3(800f, 0f, 200f), SPEED),
                HALF_LENGTH, HALF_WIDTH, _layer);

            ShipSpeedProfile planned = _planner.Plan(Request(route));

            if (planned == null) return;
            for (float t = 1f; t < planned.EndTime; t += 0.05f)
            {
                planned.Evaluate(t, out float distance, out float speed);
                if (distance < route.Length - 1f)
                    Assert.That(speed, Is.GreaterThan(0.01f), $"Stopped on the way at {t:F2} s.");
            }
        }

        // O1: the key changes only when the ships around change (who, or standing vs moving); far ships, other layers and
        // the own reservation leave it alone.
        [Test]
        public void NearbyKey_ChangesOnlyWithTheShipsAround()
        {
            var standing = new ShipHullBox(new Vector2(0f, 300f), Vector2.right, HALF_LENGTH, HALF_WIDTH);
            _table.ReserveStanding(OTHER, standing, _layer);
            int key = NearbyKey();

            _table.ReserveStanding(OWN, new ShipHullBox(Vector2.zero, Vector2.up, HALF_LENGTH, HALF_WIDTH), _layer);
            _table.ReserveStanding(3, new ShipHullBox(new Vector2(5000f, 0f), Vector2.up, HALF_LENGTH, HALF_WIDTH), _layer);
            _table.ReserveStanding(4, standing, _otherLayer);
            Assert.That(NearbyKey(), Is.EqualTo(key));

            _table.Clear();
            _table.ReserveMoving(OTHER, Cruise(new Vector3(0f, 0f, 300f), new Vector3(400f, 0f, 300f), SPEED), HALF_LENGTH,
                HALF_WIDTH, _layer);
            Assert.That(NearbyKey(), Is.Not.EqualTo(key), "The same ship moving instead of standing.");

            _table.Clear();
            _table.ReserveStanding(5, standing, _layer);
            Assert.That(NearbyKey(), Is.Not.EqualTo(key), "Another ship.");
        }

        // O3: a plan kept from an earlier tick is reserved where it puts the ship now, not where it started.
        [Test]
        public void AgedReservation_StandsWhereItsPlanPutsTheShipNow()
        {
            int empty = NearbyKey();
            ShipSpeedProfile closing = Cruise(new Vector3(0f, 0f, 5000f), Vector3.zero, 1000f);

            _table.ReserveMoving(OTHER, closing, HALF_LENGTH, HALF_WIDTH, _layer);
            Assert.That(NearbyKey(), Is.EqualTo(empty), "Planned now: still 5000 away.");

            _table.Clear();
            _table.ReserveMoving(OTHER, closing, HALF_LENGTH, HALF_WIDTH, _layer, age: 4.8f);
            Assert.That(NearbyKey(), Is.Not.EqualTo(empty), "Planned 4.8 s ago: 200 away now.");
        }

        private int NearbyKey() => _table.NearbyKey(OWN, 0, Vector2.zero, 1000f, _layer);

        private static ShipSpeedRequest Request(ShipRoute route) =>
            new ShipSpeedRequest(OWN, new ShipHullBox(Vector2.zero, Vector2.up, HALF_LENGTH, HALF_WIDTH), route, 0f, 0f,
                SPEED, ACCELERATION, HALF_LENGTH, HALF_WIDTH, _layer, WINDOW);

        private static float TimeAt(ShipSpeedProfile profile, float distance)
        {
            for (float t = 0f; t < profile.EndTime; t += 0.05f)
            {
                profile.Evaluate(t, out float covered, out _);
                if (covered >= distance) return t;
            }
            return profile.EndTime;
        }

        private static ShipRoute Line(Vector3 from, Vector3 to) => new ShipRoute(new[] { ShipRoutePiece.Line(from, to) });

        private static ShipSpeedProfile Cruise(Vector3 from, Vector3 to, float speed)
        {
            ShipRoute route = Line(from, to);
            var profile = new ShipSpeedProfile(route, 0f, speed);
            profile.Add(route.Length / speed, 0f);
            return profile;
        }
    }
}
