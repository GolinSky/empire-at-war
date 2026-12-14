using System;
using System.Collections.Generic;
using System.Reflection;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Core;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Movement
{
    // Plan Ship_Speed_Planning_SIPP, T1–T2: routes go round other ships' hull boxes on arcs the hull can fly; slots
    // never cross; slow start arcs.
    [Category("Navigation")]
    public sealed class ShipHullDetoursTests
    {
        private const float OWN_HALF_LENGTH = 40f;
        private const float OWN_HALF_WIDTH = 20f;
        private const float OTHER_HALF_LENGTH = 60f;
        private const float OTHER_HALF_WIDTH = 30f;
        private const float TURN_RADIUS = 150f;
        private const float OWN_SPEED = 50f;
        // Turn radius = speed ÷ turn rate: 50 ÷ (19.1°/s in radians) ≈ 150.
        private const float ROTATION_SPEED = OWN_SPEED / TURN_RADIUS * Mathf.Rad2Deg;
        private const float MAP_HALF_SIZE = 2000f;
        private const float CLEARANCE = 0.25f;
        // MC80 Independence / Home One class (battle 2026-12-13): logic-test inputs, not read from the ship data.
        private const float CAPITAL_HALF_LENGTH = 200f;
        private const float CAPITAL_HALF_WIDTH = 49f;
        private const float CAPITAL_SPEED = 26f;
        private const float CAPITAL_TURN_RADIUS = 213f;
        private static readonly Vector3 _start = Vector3.zero;
        private static readonly Vector3 _goal = Vector3.forward * 1200f;

        [Test]
        public void ParkedShipOnTheRoute_RouteGoesRoundItOnAnArcNoTighterThanTheTurn()
        {
            var parked = new ShipRouteBlocker(Hull(new Vector2(5f, 600f), Vector2.up), false);

            ShipRoute route = Build(parked, out ShipRoute direct, out Vector3? detour);

            Assert.That(route, Is.Not.SameAs(direct), "A detour was built.");
            Assert.That(detour.HasValue, Is.True);
            AssertClear(route, parked);
            AssertReaches(route);
            Assert.That(WidestArc(route), Is.GreaterThanOrEqualTo(TURN_RADIUS - 0.01f),
                "The arc round the hull is flown at the full turn radius.");
        }

        [Test]
        public void OncomingShip_IsPassedKeepingRight()
        {
            // Flies from z 900 to 300 at own speed: the hulls would meet near z 450.
            var oncoming = Flying(new Vector2(0f, 900f), new Vector2(0f, 300f), OWN_SPEED, true);

            ShipRoute route = Build(oncoming, out ShipRoute direct, out _);

            Assert.That(route, Is.Not.SameAs(direct));
            AssertClear(route, oncoming);
            Assert.That(MaxSide(route), Is.GreaterThan(0f), "Right of a route heading +z is +x.");
            Assert.That(MinSide(route), Is.GreaterThan(-1f), "It never swings left.");
        }

        // A ship coming head-on close ahead is still passed keeping right, though the detour starts within one turn
        // radius (two Imperators closing found no detour and stopped, battle 2026-12-11 21:50).
        [Test]
        public void OncomingShipClose_IsStillPassedKeepingRight()
        {
            var oncoming = Flying(new Vector2(0f, 500f), new Vector2(0f, -400f), OWN_SPEED, true);

            ShipRoute route = Build(oncoming, out ShipRoute direct, out _);

            Assert.That(route, Is.Not.SameAs(direct));
            AssertClear(route, oncoming);
            Assert.That(MaxSide(route), Is.GreaterThan(0f));
        }

        // T4: a ship on the route now that will be long gone when this ship gets there is no obstacle.
        [Test]
        public void ShipCrossingAheadThatWillHaveLeft_RouteUnchanged()
        {
            var crossing = Flying(new Vector2(0f, 600f), new Vector2(1800f, 600f), 2f * OWN_SPEED, false);

            ShipRoute route = Build(crossing, out ShipRoute direct, out Vector3? detour);

            Assert.That(route, Is.SameAs(direct));
            Assert.That(detour.HasValue, Is.False);
        }

        // T4: a ship flying to a slot on the route parks there before this ship passes: the route goes round the slot.
        [Test]
        public void ShipParkingOnTheRouteFirst_RouteGoesRoundItsSlot()
        {
            var parking = Flying(new Vector2(800f, 600f), new Vector2(0f, 600f), 4f * OWN_SPEED, false);

            ShipRoute route = Build(parking, out ShipRoute direct, out _);

            Assert.That(route, Is.Not.SameAs(direct));
            AssertClear(route, parking);
        }

        [Test]
        public void ShipBesideTheRoute_RouteUnchanged()
        {
            var beside = new ShipRouteBlocker(Hull(new Vector2(300f, 600f), Vector2.up), false);

            ShipRoute route = Build(beside, out ShipRoute direct, out Vector3? detour);

            Assert.That(route, Is.SameAs(direct));
            Assert.That(detour.HasValue, Is.False);
        }

        // T1: a long hull lying across the route blocks it although its center is far to the side.
        [Test]
        public void LongHullAcrossTheRoute_FarCenter_StillBlocks()
        {
            var across = new ShipRouteBlocker(new ShipHullBox(new Vector2(150f, 600f), Vector2.right, 200f, 20f), false);

            ShipRoute route = Build(across, out ShipRoute direct, out _);

            Assert.That(route, Is.Not.SameAs(direct));
            AssertClear(route, across);
        }

        // A hull lying along the route is passed close beside it, not on a circle round its whole length.
        [Test]
        public void LongHullAlongTheRoute_IsPassedCloseBesideIt()
        {
            var along = new ShipRouteBlocker(new ShipHullBox(new Vector2(10f, 600f), Vector2.up, 200f, 20f), false);

            ShipRoute route = Build(along, out _, out _);

            AssertClear(route, along);
            float widest = Mathf.Max(MaxSide(route), -MinSide(route));
            float needed = 10f + 20f + OWN_HALF_WIDTH + OWN_HALF_WIDTH * 0.5f;
            Assert.That(widest, Is.LessThan(needed + OWN_HALF_WIDTH), "It bulges no wider than the hulls need.");
        }

        // T3: a goal close beside the bow shrank the start arc to radius 1–16 (a pivot in all but name). Without hull
        // wraps every arc is at least a sixth of the turn radius (4d3cb3315, battle 22:15), or the hull turns in place.
        [TestCase(60f, 30f)]
        [TestCase(-60f, 30f)]
        [TestCase(30f, 15f)]
        public void StartArc_NeverTighterThanASixthOfTheTurn(float x, float z)
        {
            using var cache = new ShipNavigationCache();
            IShipPathGraph graph = cache.GetGraph(Array.Empty<ObstacleContact>(), Bounds(MAP_HALF_SIZE), _start,
                CLEARANCE, Array.Empty<IHazardSource>());
            graph.SetHeading(Vector3.forward, TURN_RADIUS);

            ShipRoute route = ShipTangentRouteBuilder.Build(graph, new List<Vector3> { _start, new Vector3(x, 0f, z) },
                Vector3.forward, TURN_RADIUS, false);

            foreach (ShipRoutePiece piece in route.Pieces)
            {
                if (piece.Curvature == 0f) continue;
                Assert.That(1f / Mathf.Abs(piece.Curvature), Is.GreaterThanOrEqualTo(TURN_RADIUS / 6f - 0.01f));
            }
        }

        // T3: wraps round a hull right ahead do not fit (the start lies inside them, or no start arc of a third of the
        // turn radius reaches them): the detour is dropped and speed planning times the ship round the hull.
        [Test]
        public void HullCloseAhead_NoArcFits_DirectRouteKept()
        {
            var across = new ShipRouteBlocker(new ShipHullBox(new Vector2(0f, 130f), Vector2.right, 60f, 30f), false);

            ShipRoute route = Build(across, out ShipRoute direct, out Vector3? detour);

            Assert.That(route, Is.SameAs(direct));
            Assert.That(detour.HasValue, Is.False);
        }

        // Battle 2026-12-14 12:17: a ship stopped to fire less than a turn radius ahead of the ship behind it. A way
        // round at the full turn radius does not fit there; the direct route stayed and the ship rammed it. A parked
        // hull is now tried at 2/3 and 1/3 of the turn radius too, like a moving one.
        [Test]
        public void ParkedHullCloseAhead_IsPassedOnATighterArcInsteadOfRammed()
        {
            var parked = new ShipRouteBlocker(Hull(new Vector2(5f, 200f), Vector2.up), false);

            ShipRoute route = Build(parked, out ShipRoute direct, out Vector3? detour);

            Assert.That(route, Is.Not.SameAs(direct), "A detour was built.");
            Assert.That(detour.HasValue, Is.True);
            AssertClear(route, parked);
            AssertReaches(route);
        }

        // T5: going round a hull lying across the whole way costs more than 1.3 × the direct route: the direct route
        // stays, and speed planning times the ship round the hull.
        [Test]
        public void DetourLongerThanAThirdMore_DirectRouteKept()
        {
            var wall = new ShipRouteBlocker(new ShipHullBox(new Vector2(0f, 600f), Vector2.right, 800f, 20f), false);

            ShipRoute route = Build(wall, out ShipRoute direct, out Vector3? detour);

            Assert.That(route, Is.SameAs(direct));
            Assert.That(detour.HasValue, Is.False);
        }

        // T5: candidates go two hulls deep; whichever wins clears both.
        [Test]
        public void TwoHullsStaggered_RouteClearsBoth()
        {
            var first = new ShipRouteBlocker(Hull(new Vector2(0f, 400f), Vector2.up), false);
            var second = new ShipRouteBlocker(Hull(new Vector2(-110f, 700f), Vector2.up), false);

            ShipRoute route = Build(new[] { first, second }, out ShipRoute direct, out _);

            Assert.That(route, Is.Not.SameAs(direct));
            AssertClear(route, first);
            AssertClear(route, second);
            AssertReaches(route);
        }

        // Battle 2026-12-13 12:20: MC80 Independence (half 200 × 49, turn radius 213) ordered along a line Home One
        // (half 200 × 43) was parked on, 600 ahead. Every detour turned more than 60° off a bow 6° from the goal, so all
        // were refused; the ship never stops, so it rammed. A blocked ship takes the quickest clear detour anyway.
        [Test]
        public void CapitalParkedAlongTheRoute_SharpDetourBeatsRamming()
        {
            var parked = new ShipRouteBlocker(new ShipHullBox(new Vector2(7f, 605f), Vector2.down, 200f, 43f), false);

            ShipRoute route = BuildCapital(new[] { parked }, 1050f, out ShipRoute direct, out bool isBlocked);

            Assert.That(route, Is.Not.SameAs(direct), "A detour was built.");
            Assert.That(isBlocked, Is.False);
            AssertClear(route, parked, CAPITAL_HALF_LENGTH, CAPITAL_HALF_WIDTH, CAPITAL_SPEED);
        }

        // Same battle: Home One ordered back down that line 2 s later met the MC80 head-on, 580 ahead, both at full speed.
        [Test]
        public void CapitalHeadOn_IsPassedKeepingRight()
        {
            var route0 = new ShipRoute(new[]
            {
                ShipRoutePiece.Line(new Vector3(0f, 0f, 580f), new Vector3(0f, 0f, -450f))
            });
            var oncoming = ShipRouteBlocker.Flying(new ShipHullBox(new Vector2(0f, 580f), Vector2.down, 200f, 49f),
                route0, 0f, CAPITAL_SPEED, true);

            ShipRoute route = BuildCapital(new[] { oncoming }, 973f, out ShipRoute direct, out bool isBlocked);

            Assert.That(route, Is.Not.SameAs(direct), "A detour was built.");
            Assert.That(isBlocked, Is.False);
            Assert.That(MaxSide(route), Is.GreaterThan(0f), "Right of a route heading +z is +x.");
            AssertClear(route, oncoming, CAPITAL_HALF_LENGTH, CAPITAL_HALF_WIDTH, CAPITAL_SPEED);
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
            Assert.That(ShipRoutePlanner.IsPivotStart(Vector3.forward, Vector3.back * 500f, 100f), Is.False);
            Assert.That(ShipRoutePlanner.IsPivotStart(Vector3.forward, Vector3.back * 30f, 100f), Is.True);
        }

        private static ShipRoute Build(ShipRouteBlocker blocker, out ShipRoute direct, out Vector3? detour) =>
            Build(new[] { blocker }, out direct, out detour);

        private static ShipRoute Build(ShipRouteBlocker[] blockers, out ShipRoute direct, out Vector3? detour)
        {
            using var cache = new ShipNavigationCache();
            IShipPathGraph graph = cache.GetGraph(Array.Empty<ObstacleContact>(), Bounds(MAP_HALF_SIZE), _start,
                CLEARANCE, Array.Empty<IHazardSource>());
            graph.SetHeading(Vector3.forward, TURN_RADIUS);
            var waypoints = new List<Vector3> { _start, _goal };
            direct = ShipTangentRouteBuilder.Build(graph, waypoints, Vector3.forward, TURN_RADIUS, false);
            return ShipHullDetours.Build(graph, waypoints, Vector3.forward, TURN_RADIUS, false, default, false, direct,
                blockers, new ShipDetourHull(OWN_HALF_LENGTH, OWN_HALF_WIDTH, OWN_SPEED, OWN_SPEED,
                    ROTATION_SPEED), out detour, out _);
        }

        // A capital of the MC80 / Home One class flying from the start along +z for <length>.
        private static ShipRoute BuildCapital(ShipRouteBlocker[] blockers, float length, out ShipRoute direct,
            out bool isBlocked)
        {
            float rotationSpeed = CAPITAL_SPEED / CAPITAL_TURN_RADIUS * Mathf.Rad2Deg;
            Vector3 goal = Vector3.forward * length;
            using var cache = new ShipNavigationCache();
            IShipPathGraph graph = cache.GetGraph(Array.Empty<ObstacleContact>(), Bounds(MAP_HALF_SIZE), _start,
                CLEARANCE, Array.Empty<IHazardSource>());
            graph.SetHeading(Vector3.forward, CAPITAL_TURN_RADIUS);
            var waypoints = new List<Vector3> { _start, goal };
            direct = ShipTangentRouteBuilder.Build(graph, waypoints, Vector3.forward, CAPITAL_TURN_RADIUS, false);
            return ShipHullDetours.Build(graph, waypoints, Vector3.forward, CAPITAL_TURN_RADIUS, false, default, false,
                direct, blockers, new ShipDetourHull(CAPITAL_HALF_LENGTH, CAPITAL_HALF_WIDTH, CAPITAL_SPEED,
                    CAPITAL_SPEED, rotationSpeed), out _, out isBlocked);
        }

        private static ShipHullBox Hull(Vector2 center, Vector2 forward) =>
            new ShipHullBox(center, forward, OTHER_HALF_LENGTH, OTHER_HALF_WIDTH);

        // Another ship flying straight from <from> to <to> at <speed>, then parked there.
        private static ShipRouteBlocker Flying(Vector2 from, Vector2 to, float speed, bool keepRight)
        {
            var route = new ShipRoute(new[] { ShipRoutePiece.Line(new Vector3(from.x, 0f, from.y), new Vector3(to.x, 0f, to.y)) });
            return ShipRouteBlocker.Flying(Hull(from, (to - from).normalized), route, 0f, speed, keepRight);
        }

        // The own hull (unpadded), heading along the route at own speed, never touches the blocker where it is then.
        private static void AssertClear(ShipRoute route, ShipRouteBlocker blocker) =>
            AssertClear(route, blocker, OWN_HALF_LENGTH, OWN_HALF_WIDTH, OWN_SPEED);

        private static void AssertClear(ShipRoute route, ShipRouteBlocker blocker, float halfLength, float halfWidth,
            float speed)
        {
            int piece = 0;
            for (float distance = 0f; distance <= route.Length; distance += 2f)
            {
                Vector3 point = route.EvaluateDistance(distance, ref piece, out Vector3 tangent, out _);
                var own = new ShipHullBox(new Vector2(point.x, point.z), new Vector2(tangent.x, tangent.z).normalized,
                    halfLength, halfWidth);
                Assert.That(ShipHullBox.Overlaps(own, blocker.At(distance / speed)), Is.False,
                    $"At route distance {distance:F0}.");
            }
        }

        private static void AssertReaches(ShipRoute route)
        {
            Vector3 end = route.Pieces[route.Pieces.Count - 1].End;
            Assert.That(Vector3.Distance(end, _goal), Is.LessThan(0.1f));
        }

        private static float WidestArc(ShipRoute route)
        {
            float widest = 0f;
            foreach (ShipRoutePiece piece in route.Pieces)
                if (piece.Curvature != 0f) widest = Mathf.Max(widest, 1f / Mathf.Abs(piece.Curvature));
            return widest;
        }

        private static float MaxSide(ShipRoute route)
        {
            float side = float.MinValue;
            foreach (Vector3 sample in route.Samples) side = Mathf.Max(side, sample.x);
            return side;
        }

        private static float MinSide(ShipRoute route)
        {
            float side = float.MaxValue;
            foreach (Vector3 sample in route.Samples) side = Mathf.Min(side, sample.x);
            return side;
        }

        private static Vector2Range Bounds(float halfSize)
        {
            var bounds = new Vector2Range();
            Type type = typeof(Vector2Range).BaseType;
            type.GetField("<Min>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(bounds, new Vector2(-halfSize, -halfSize));
            type.GetField("<Max>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(bounds, new Vector2(halfSize, halfSize));
            return bounds;
        }
    }
}
