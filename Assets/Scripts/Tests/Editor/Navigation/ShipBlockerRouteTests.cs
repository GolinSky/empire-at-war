using System;
using System.Collections.Generic;
using System.Reflection;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using EmpireAtWar.Tests.Editor;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Movement
{
    /// <summary>Routes planned through <see cref="ShipNavigationService"/> go round other ships' hulls (battle
    /// 2026-12-13 12:50: MC80 Independence flew straight through Home One parked on its line).</summary>
    [Category("Navigation")]
    public sealed class ShipBlockerRouteTests
    {
        private const float HEIGHT = -241f;
        private readonly List<ShipNavigationService> _services = new List<ShipNavigationService>();
        private readonly BattleClock _clock = new BattleClock(new SkirmishStateModel());

        [TearDown]
        public void TearDown()
        {
            foreach (ShipNavigationService service in _services)
            {
                service.Dispose();
            }
            _services.Clear();
        }

        // Both ship datas set IgnoresMapObstacles: those ships planned a bare line that never looked at other ships.
        [TestCase(false)]
        [TestCase(true)]
        public void CapitalParkedOnTheLine_RouteGoesRoundIt(bool ignoresMapObstacles)
        {
            var service = new ShipNavigationService(new NoContacts(), new TestHazards(),
                new OfflineSession(TestPlayers.Human), _clock);
            _services.Add(service);
            var homeOne = new Capital(new Vector3(-586f, HEIGHT, 1508f), Heading(170f), 200f, 43f, 199f, 1,
                ignoresMapObstacles);
            var mc80 = new Capital(new Vector3(-430f, HEIGHT, 805f), Heading(-12f), 200f, 49f, 218f, 2,
                ignoresMapObstacles);
            service.Register(homeOne, homeOne.NavigationPosition);
            service.Register(mc80, mc80.NavigationPosition);
            var destination = new Vector3(-691f, HEIGHT, 2021f);

            ShipNavigationPlan plan = service.Plan(mc80, mc80.Forward, destination, Array.Empty<ObstacleContact>(),
                0.5f, mc80.NavigationRadius, MapRange(4000f));

            Assert.That(plan.IsStationary, Is.False);
            Assert.That(plan.Detour.HasValue, Is.True, "A detour round Home One was built.");
            int piece = 0;
            var parked = new ShipHullBox(new Vector2(-586f, 1508f), new Vector2(homeOne.Forward.x, homeOne.Forward.z),
                200f, 43f);
            for (float distance = 0f; distance <= plan.Route.Length; distance += 4f)
            {
                Vector3 point = plan.Route.EvaluateDistance(distance, ref piece, out Vector3 tangent, out _);
                var own = new ShipHullBox(new Vector2(point.x, point.z), new Vector2(tangent.x, tangent.z).normalized,
                    200f, 49f);
                Assert.That(ShipHullBox.Overlaps(own, parked), Is.False, $"At route distance {distance:F0}.");
            }
        }

        // Battle 2026-12-14 12:17: a ship that stopped to fire stood on the line of the mates behind it; routes skipped
        // every ship of the same order, so they flew into it. A mate that stands for good is a hull to go round; one
        // whose own plan still waits in the queue is about to leave and is not.
        [TestCase(false, true)]
        [TestCase(true, false)]
        public void GroupMateOnTheLine_RouteGoesRoundItOnlyWhenItStandsForGood(bool mateIsAboutToLeave,
            bool expectsDetour)
        {
            const int GROUP = 5;
            var service = new ShipNavigationService(new NoContacts(), new TestHazards(),
                new OfflineSession(TestPlayers.Human), _clock);
            _services.Add(service);
            var homeOne = new Capital(new Vector3(-586f, HEIGHT, 1508f), Heading(170f), 200f, 43f, 199f, GROUP, false,
                mateIsAboutToLeave);
            var mc80 = new Capital(new Vector3(-430f, HEIGHT, 805f), Heading(-12f), 200f, 49f, 218f, GROUP, false);
            service.Register(homeOne, homeOne.NavigationPosition);
            service.Register(mc80, mc80.NavigationPosition);

            ShipNavigationPlan plan = service.Plan(mc80, mc80.Forward, new Vector3(-691f, HEIGHT, 2021f),
                Array.Empty<ObstacleContact>(), 0.5f, mc80.NavigationRadius, MapRange(4000f));

            Assert.That(plan.IsStationary, Is.False);
            Assert.That(plan.Detour.HasValue, Is.EqualTo(expectsDetour));
        }

        // Battle 2026-12-19 15:28: routes ignored flying mates of the same order, ran round the same corners and merged.
        // The mate is off the line now and parks on it before the later ship gets there.
        [Test]
        public void GroupMateOffLanesConvergingOnTheLine_LaterRouteGoesRoundItsPlannedPosition()
        {
            var mateRoute = new ShipRoute(new[]
                { ShipRoutePiece.Line(new Vector3(-400f, HEIGHT, 600f), new Vector3(0f, HEIGHT, 1000f)) });
            var mate = new Capital(new Vector3(-400f, HEIGHT, 600f), Heading(45f), 100f, 30f, 104f, 5, false)
            {
                FlyingRoute = mateRoute
            };
            ShipNavigationPlan plan = PlanBehind(mate);

            Assert.That(plan.Detour.HasValue, Is.True, "A detour round the mate's slot was built.");
            ShipRouteBlocker planned = ShipRouteBlocker.Flying(
                new ShipHullBox(new Vector2(-400f, 600f), new Vector2(mate.Forward.x, mate.Forward.z), 100f, 30f),
                mateRoute, 0f, mate.NavigationSpeed, false);
            int piece = 0;
            for (float distance = 0f; distance <= plan.Route.Length; distance += 4f)
            {
                Vector3 point = plan.Route.EvaluateDistance(distance, ref piece, out Vector3 tangent, out _);
                var own = new ShipHullBox(new Vector2(point.x, point.z), new Vector2(tangent.x, tangent.z).normalized,
                    100f, 30f);
                Assert.That(ShipHullBox.Overlaps(own, planned.At(distance / mate.NavigationSpeed)), Is.False,
                    $"At route distance {distance:F0}.");
            }
        }

        // The case T0 was added for: a mate ahead in the same column at the same speed stays ahead.
        [Test]
        public void GroupMateAheadFlyingTheSameWay_RouteUnchanged()
        {
            var mate = new Capital(new Vector3(0f, HEIGHT, 260f), Vector3.forward, 100f, 30f, 104f, 5, false)
            {
                FlyingRoute = new ShipRoute(new[]
                    { ShipRoutePiece.Line(new Vector3(0f, HEIGHT, 260f), new Vector3(0f, HEIGHT, 3500f)) })
            };

            ShipNavigationPlan plan = PlanBehind(mate);

            Assert.That(plan.Detour.HasValue, Is.False);
        }

        // Side by side at one speed, closing in and crossing the own line on the way: flying the same way is no excuse.
        [TestCase(0f, 260f, 0f, 4000f, false)]
        [TestCase(200f, 50f, -200f, 2050f, true)]
        public void GroupMateFlyingTheSameWay_BlocksOnlyWhenTheHullsWouldTouch(float fromX, float fromZ, float toX,
            float toZ, bool expectsHit)
        {
            const float SPEED = 26f;
            var own = new ShipRoute(new[] { ShipRoutePiece.Line(Vector3.zero, new Vector3(0f, 0f, 2000f)) });
            var from = new Vector3(fromX, 0f, fromZ);
            var mateRoute = new ShipRoute(new[] { ShipRoutePiece.Line(from, new Vector3(toX, 0f, toZ)) });
            Vector2 heading = new Vector2(toX - fromX, toZ - fromZ).normalized;
            var now = new ShipHullBox(new Vector2(fromX, fromZ), heading, 100f, 30f);

            Assert.That(ShipRouteSweep.Hits(own, ShipRouteBlocker.Mate(now, mateRoute, 0f, SPEED, false), 100f, 30f,
                SPEED), Is.EqualTo(expectsHit));
        }

        // Plan Ship_Height_Separation HS2: routes run and ships park at base height; a parked hull lifted clear for a
        // moment is still a hull to go round, so routes do not flicker with height shifts.
        [Test]
        public void CapitalParkedOnTheLine_LiftedClearForNow_RouteStillGoesRoundIt()
        {
            var service = new ShipNavigationService(new NoContacts(), new TestHazards(),
                new OfflineSession(TestPlayers.Human), _clock);
            _services.Add(service);
            var homeOne = new Capital(new Vector3(-586f, HEIGHT, 1508f), Heading(170f), 200f, 43f, 199f, 1, false);
            var mc80 = new Capital(new Vector3(-430f, HEIGHT, 805f), Heading(-12f), 200f, 49f, 218f, 2, false);
            homeOne.NavigationHullSpan = new ShipHullSpan(HEIGHT + 100f, HEIGHT + 160f);
            service.Register(homeOne, homeOne.NavigationPosition);
            service.Register(mc80, mc80.NavigationPosition);

            ShipNavigationPlan plan = service.Plan(mc80, mc80.Forward, new Vector3(-691f, HEIGHT, 2021f),
                Array.Empty<ObstacleContact>(), 0.5f, mc80.NavigationRadius, MapRange(4000f));

            Assert.That(plan.IsStationary, Is.False);
            Assert.That(plan.Detour.HasValue, Is.True, "Base spans overlap: Home One still blocks the line.");
        }

        // Plan Ship_Height_Separation HS3: off (the default) no ship ever gets a height target; on, the smaller of two
        // ships about to meet head-on shifts and the larger keeps its height.
        [TestCase(false)]
        [TestCase(true)]
        public void HeadOnPair_HeightSeparation_OnlyWhenOn_OnlyTheSmallerShifts(bool isOn)
        {
            var service = new ShipNavigationService(new NoContacts(), new TestHazards(),
                new OfflineSession(TestPlayers.Human), _clock);
            _services.Add(service);
            service.IsHeightSeparationEnabled = isOn;
            var large = new Capital(new Vector3(0f, HEIGHT, 0f), Vector3.forward, 200f, 43f, 199f, 1, false)
            {
                EntityId = 1L,
                FlyingRoute = new ShipRoute(new[]
                    { ShipRoutePiece.Line(new Vector3(0f, HEIGHT, 0f), new Vector3(0f, HEIGHT, 2000f)) })
            };
            var small = new Capital(new Vector3(0f, HEIGHT, 350f), Vector3.back, 100f, 30f, 104f, 2, false)
            {
                EntityId = 2L,
                FlyingRoute = new ShipRoute(new[]
                    { ShipRoutePiece.Line(new Vector3(0f, HEIGHT, 350f), new Vector3(0f, HEIGHT, -1650f)) })
            };
            service.Register(large, large.NavigationPosition);
            service.Register(small, small.NavigationPosition);

            service.TickAvoidance();

            Assert.That(large.HeightTargets, Is.Empty, "The larger ship keeps its height.");
            if (isOn)
            {
                Assert.That(small.HeightTargets.Count, Is.EqualTo(1));
                Assert.That(Mathf.Abs(small.HeightTargets[0]), Is.GreaterThanOrEqualTo(60f),
                    "The shift clears the other hull's span (60 thick) from the own base span.");
            }
            else
            {
                Assert.That(small.HeightTargets, Is.Empty, "Off: no height target is ever set.");
            }
        }

        // The route of a ship of the mate's order from the map center 2000 north, planned after the mate's.
        private ShipNavigationPlan PlanBehind(Capital mate)
        {
            var service = new ShipNavigationService(new NoContacts(), new TestHazards(),
                new OfflineSession(TestPlayers.Human), _clock);
            _services.Add(service);
            var own = new Capital(new Vector3(0f, HEIGHT, 0f), Vector3.forward, 100f, 30f, 104f, mate.OrderGroup, false);
            service.Register(mate, mate.FlyingRoute.Pieces[0].End);
            service.Register(own, own.NavigationPosition);
            ShipNavigationPlan plan = service.Plan(own, own.Forward, new Vector3(0f, HEIGHT, 2000f),
                Array.Empty<ObstacleContact>(), 0.5f, own.NavigationRadius, MapRange(4000f));
            Assert.That(plan.IsStationary, Is.False);
            return plan;
        }

        private static Vector3 Heading(float degrees) =>
            new Vector3(Mathf.Sin(degrees * Mathf.Deg2Rad), 0f, Mathf.Cos(degrees * Mathf.Deg2Rad));

        private static Vector2Range MapRange(float half)
        {
            var range = new Vector2Range();
            Type type = typeof(Vector2Range).BaseType;
            type.GetField("<Min>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(range, new Vector2(-half, -half));
            type.GetField("<Max>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(range, new Vector2(half, half));
            return range;
        }

        private sealed class NoContacts : IMapObstacleContactProvider
        {
            public float FloorHeight => float.NegativeInfinity;
            public void CopyContacts(List<ObstacleContact> destination) => destination.Clear();
        }

        // A standing capital (MC80 / Home One class: speed 26, 7°/s), each order its own group.
        private sealed class Capital : IShipAvoidanceAgent
        {
            private readonly bool _hasQueuedPlan;

            public Vector3 NavigationPosition { get; }
            public Vector3 Forward { get; }
            public float NavigationHeight => HEIGHT;
            // Live span: settable to lift the hull off its base height.
            public ShipHullSpan NavigationHullSpan { get; set; } = new ShipHullSpan(HEIGHT - 30f, HEIGHT + 30f);
            public ShipHullSpan NavigationBaseHullSpan => new ShipHullSpan(HEIGHT - 30f, HEIGHT + 30f);
            public ShipHullSpan SweptHullSpan => NavigationBaseHullSpan.Union(NavigationHullSpan);
            public float NavigationRadius { get; }
            public float NavigationSpeed => 26f;
            public float NavigationCurrentSpeed => 0f;
            public float NavigationRotationSpeed => 7f;
            public bool IgnoresMapObstacles { get; }
            public float HullHalfLength { get; }
            public float HullHalfWidth { get; }
            public int OrderGroup { get; }
            public long EntityId { get; set; }
            public ShipGroupFormation OrderFormation => default;
            public float ClimbRate => 31.75f;
            public float HeightOffsetTarget => 0f;
            // Set: the ship flies this route at 26 from its start (it plans); unset: it stands.
            public ShipRoute FlyingRoute { get; set; }
            // Every height offset target the coordinator set, in order.
            public List<float> HeightTargets { get; } = new List<float>();

            public Capital(Vector3 position, Vector3 forward, float halfLength, float halfWidth, float radius,
                int group, bool ignoresMapObstacles, bool hasQueuedPlan = false)
            {
                IgnoresMapObstacles = ignoresMapObstacles;
                NavigationPosition = position;
                Forward = forward;
                HullHalfLength = halfLength;
                HullHalfWidth = halfWidth;
                NavigationRadius = radius;
                OrderGroup = group;
                _hasQueuedPlan = hasQueuedPlan;
            }

            public bool TryGetAvoidanceState(out ShipAvoidanceState state)
            {
                bool isFlying = FlyingRoute != null;
                state = new ShipAvoidanceState(0, isFlying, Forward, isFlying ? 26f : 0f, 26f, 2f, FlyingRoute, 0f,
                    _hasQueuedPlan);
                return true;
            }

            public void SetSpeedPlan(int revision, ShipSpeedProfile profile) { }

            public void SetHeightOffsetTarget(float target) => HeightTargets.Add(target);

            public void Reroute(int revision) { }
        }
    }
}
