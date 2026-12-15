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
            public long EntityId => 0L;
            public ShipGroupFormation OrderFormation => default;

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
                state = new ShipAvoidanceState(0, false, Forward, 0f, 26f, 2f, null, 0f, _hasQueuedPlan);
                return true;
            }

            public void SetSpeedPlan(int revision, ShipSpeedProfile profile) { }

            public void Reroute(int revision) { }
        }
    }
}
