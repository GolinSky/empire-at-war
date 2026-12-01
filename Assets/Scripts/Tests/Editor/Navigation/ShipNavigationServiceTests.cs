using System.Collections.Generic;
using EmpireAtWar.Entities.Units;
using EmpireAtWar.Models.Players;
using EmpireAtWar.Tests.Editor;
using System.Reflection;
using EmpireAtWar.Components.Radar;
using EmpireAtWar.Components.Ship.Movement;
using EmpireAtWar.Components.Combat;
using EmpireAtWar.Components.Weapon;
using EmpireAtWar.Entities.Map;
using EmpireAtWar.Entities.Map.Hazards;
using EmpireAtWar.Models.SkirmishCamera;
using EmpireAtWar.Models.Factions;
using EmpireAtWar.Services.ShipNavigation;
using EmpireAtWar.Services.ShipSpawning;
using EmpireAtWar.Components.Obstacles;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.Entities.BaseEntity.EntityFacades;
using EmpireAtWar.Components.Ship.Health;
using EmpireAtWar.Models.Health;
using EmpireAtWar.Ship;
using EmpireAtWar.Entities.SpaceStation;
using EmpireAtWar.Mvc;
using EmpireAtWar.Services.Stations;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Movement
{
    [Category("Navigation")]
    public sealed class ShipNavigationServiceTests
    {
        [Test]
        public void FacingRefreshQueueCarriesExcessRequestsToNextFrame()
        {
            var scheduler = new EmpireAtWar.Services.Ships.ShipFacingSolveScheduler();
            var executed = new List<int>();
            var expected = new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 };
            foreach (int requestId in expected)
                scheduler.Request(() => executed.Add(requestId));

            scheduler.LateTick();

            Assert.That(executed.Count, Is.InRange(1, 8));
            Assert.That(executed[0], Is.EqualTo(1));
            for (int i = 0; i < expected.Length - 1; i++) scheduler.LateTick();
            Assert.That(executed, Is.EqualTo(expected));
        }

        private Vector2Range _mapRange;
        private readonly List<ShipNavigationService> _services = new List<ShipNavigationService>();

        [SetUp]
        public void SetUp()
        {
            _mapRange = new Vector2Range();
            SetRangeValue("<Min>k__BackingField", new Vector2(-100f, -100f));
            SetRangeValue("<Max>k__BackingField", new Vector2(100f, 100f));
        }

        [TearDown]
        public void TearDown()
        {
            foreach (ShipNavigationService service in _services) service.Dispose();
            _services.Clear();
        }

        [Test]
        public void Plan_BendsAroundHazardWithoutBlockingDestinationsInsideIt()
        {
            SpaceHazardData data = ScriptableObject.CreateInstance<SpaceHazardData>();
            try
            {
                HazardShape zone = TestHazards.CreateEllipse(data, Vector3.zero, Vector3.forward, 30f, 20f);
                ShipNavigationService service = new ShipNavigationService(
                    new FakeMapObstacleContactProvider(System.Array.Empty<RadarContact>()),
                    new TestHazards { Sources = new IHazardSource[] { zone } }, new OfflineSession(TestPlayers.Human));
                _services.Add(service);
                FakeAgent agent = new FakeAgent(new Vector3(-80f, 0f, 0f), 0f, 4f, 10f, 30f);
                ShipNavigationPlan around = Plan(service, agent, new Vector3(80f, 0f, 0f));
                Assert.That(around.IsStationary, Is.False);
                Assert.That(around.Destination, Is.EqualTo(new Vector3(80f, 0f, 0f)));
                Assert.That(around.Route.Length, Is.GreaterThan(160f));
                bool hasCurve = false;
                foreach (ShipRoutePiece piece in around.Route.Pieces) hasCurve |= piece.Curvature != 0f;
                Assert.That(hasCurve, Is.True, "Hazard corridors should produce curved routes; their edges are soft.");
                Assert.That(Vector3.Distance(around.Route.EvaluateNormalizedDistance(1f, out _), around.Destination),
                    Is.LessThan(0.001f));
                ShipNavigationPlan inside = service.Plan(agent, Vector3.right, Vector3.zero,
                    System.Array.Empty<RadarContact>(), 0.5f, agent.NavigationRadius, _mapRange);
                Assert.That(inside.IsStationary, Is.False);
                Assert.That(inside.Destination, Is.EqualTo(Vector3.zero));
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void Plan_UsesConfiguredShipSpeed()
        {
            FakeAgent slow = new FakeAgent(Vector3.zero, 0f, 4f, 5f, 30f);
            FakeAgent fast = new FakeAgent(Vector3.zero, 0f, 4f, 20f, 30f);
            ShipNavigationService slowService = CreateService();
            ShipNavigationService fastService = CreateService();

            ShipNavigationPlan slowPlan = Plan(
                slowService,
                slow,
                new Vector3(50f, 0f, 0f));
            ShipNavigationPlan fastPlan = Plan(
                fastService,
                fast,
                new Vector3(50f, 0f, 0f));

            Assert.That(slowPlan.MovementDuration, Is.GreaterThan(fastPlan.MovementDuration));
            Assert.That(slowPlan.MovementDuration, Is.GreaterThan(slowPlan.Route.Length / slow.NavigationSpeed));
            Assert.That(fastPlan.MovementDuration, Is.GreaterThan(fastPlan.Route.Length / fast.NavigationSpeed));
            Assert.That(fastPlan.SpeedProfile.Duration, Is.EqualTo(fastPlan.MovementDuration));
            Assert.That(fastPlan.SpeedProfile.Matches(fastPlan.Route, fast.NavigationSpeed,
                fast.NavigationRotationSpeed, fast.NavigationCurrentSpeed, 0f), Is.True);
        }

        [Test]
        public void Plan_EdgeObstacleKeepsEntireDetourInsideMap()
        {
            SetRangeValue("<Max>k__BackingField", new Vector2(99f, 99f));
            FakeAgent agent = new FakeAgent(new Vector3(-40f, 0f, 94f), 0f, 2f, 10f, 30f);
            ShipNavigationService service = CreateService(new[]
            {
                new RadarContact(new Vector3(0f, 0f, 91f), 12f, false)
            });

            ShipNavigationPlan plan = Plan(service, agent, new Vector3(40f, 0f, 94f));

            Assert.That(plan.IsStationary, Is.False);
            Assert.That(plan.Destination, Is.EqualTo(new Vector3(40f, 0f, 94f)));
            for (int i = 0; i <= 1000; i++)
            {
                Vector3 position = plan.Route.EvaluateNormalizedDistance(i / 1000f, out _);
                Assert.That(position.x, Is.InRange(-100f, 99f));
                Assert.That(position.z, Is.InRange(-100f, 99f));
            }
        }

        [Test]
        public void MixedFleetReusesMoreThanEightClearanceLayers()
        {
            using var cache = new ShipNavigationCache();
            var graphs = new IShipPathGraph[12];
            for (int i = 0; i < graphs.Length; i++)
                graphs[i] = cache.GetGraph(System.Array.Empty<RadarContact>(), _mapRange,
                    Vector3.zero, i + 1f, System.Array.Empty<IHazardSource>());

            for (int i = 0; i < graphs.Length; i++)
                Assert.That(cache.GetGraph(System.Array.Empty<RadarContact>(), _mapRange,
                    Vector3.zero, i + 1f, System.Array.Empty<IHazardSource>()), Is.SameAs(graphs[i]));
        }

        [Test]
        public void ClearanceLayersShareOneHazardSamplingPassPerSourceSet()
        {
            var data = ScriptableObject.CreateInstance<SpaceHazardData>();
            try
            {
                using var cache = new ShipNavigationCache();
                var origin = new Vector3(-60f, 0f, 0f);
                var goal = new Vector3(60f, 0f, 0f);
                var contacts = System.Array.Empty<RadarContact>();
                var crossing = new CountingHazard(data, 0f);
                IShipPathGraph first = cache.GetGraph(contacts, _mapRange, origin, 3f, new[] { crossing });
                Assert.That(first.IsUnpenalizedSegment(origin, goal), Is.False);
                int firstPass = crossing.ContainsCalls;
                Assert.That(firstPass, Is.GreaterThan(0));

                IShipPathGraph larger = cache.GetGraph(contacts, _mapRange, origin, 8f, new[] { crossing });
                Assert.That(larger, Is.Not.SameAs(first));
                Assert.That(larger.IsUnpenalizedSegment(origin, goal), Is.False);
                Assert.That(crossing.ContainsCalls, Is.EqualTo(firstPass));

                var offCourse = new CountingHazard(data, 50f);
                IShipPathGraph changed = cache.GetGraph(contacts, _mapRange, origin, 8f, new[] { offCourse });
                Assert.That(changed.IsUnpenalizedSegment(origin, goal), Is.True);
                Assert.That(offCourse.ContainsCalls, Is.EqualTo(firstPass));
                Assert.That(crossing.ContainsCalls, Is.EqualTo(firstPass));
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void PreparedHazardRasterIsReusedByFirstPlanningLayer()
        {
            var data = ScriptableObject.CreateInstance<SpaceHazardData>();
            try
            {
                using var cache = new ShipNavigationCache();
                var origin = new Vector3(-60f, 0f, 0f);
                var crossing = new CountingHazard(data, 0f);
                NavigationHazardRaster prepared = cache.GetRaster(_mapRange, new[] { crossing });
                int preparedPass = crossing.ContainsCalls;
                Assert.That(preparedPass, Is.GreaterThan(0));

                IShipPathGraph graph = cache.GetGraph(System.Array.Empty<RadarContact>(), _mapRange, origin, 3f,
                    new[] { crossing });
                Assert.That(graph.IsUnpenalizedSegment(origin, new Vector3(60f, 0f, 0f)), Is.False);
                Assert.That(crossing.ContainsCalls, Is.EqualTo(preparedPass));
                Assert.That(cache.GetRaster(_mapRange, new[] { crossing }), Is.SameAs(prepared));
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }

        private sealed class CountingHazard : IHazardSource
        {
            private readonly float _centerZ;
            public SpaceHazardData Data { get; }
            public int ContainsCalls { get; private set; }

            public CountingHazard(SpaceHazardData data, float centerZ)
            {
                Data = data;
                _centerZ = centerZ;
            }

            public bool Contains(Vector3 position, float footprintRadius, bool wasInside)
            {
                ContainsCalls++;
                return Mathf.Abs(position.z - _centerZ) <= 4f;
            }
        }

        [Test]
        public void Plan_ObstacleAwareShipsShareClickAcrossHullLayers()
        {
            SetRangeValue("<Min>k__BackingField", new Vector2(-5000f, -5000f));
            SetRangeValue("<Max>k__BackingField", new Vector2(5000f, 5000f));
            var obstacle = new RadarContact(new Vector3(0f, -270f, 0f), 120f, false, -275f, -265f);
            var service = CreateService(new[] { obstacle });
            var destination = new Vector3(2400f, -241f, 0f);
            var narrowHull = new FakeAgent(new Vector3(-2400f, -241f, 0f), -241f, 22.751286f, 10f, 30f,
                new ShipHullSpan(-251f, -231f));
            var intersectingHull = new FakeAgent(new Vector3(-3200f, -241f, 0f), -241f, 265.9348f, 10f, 30f,
                new ShipHullSpan(-291f, -201f));
            var lowerHull = new FakeAgent(new Vector3(-2400f, -341f, 0f), -341f, 1059.4355f, 10f, 30f,
                new ShipHullSpan(-370f, -310f));

            ShipNavigationPlan narrowHullPlan = Plan(service, narrowHull, destination);
            ShipNavigationPlan intersectingHullPlan = Plan(service, intersectingHull, destination);
            ShipNavigationPlan lowerHullPlan = Plan(service, lowerHull, destination);

            Assert.That(narrowHullPlan.Destination, Is.EqualTo(destination));
            Assert.That(narrowHullPlan.Route.Length, Is.EqualTo(4800f).Within(0.05f));
            Assert.That(intersectingHullPlan.IsStationary, Is.False);
            Assert.That(Vector3.Distance(intersectingHullPlan.Destination, destination),
                Is.InRange(intersectingHull.NavigationRadius + narrowHull.NavigationRadius, 2f * intersectingHull.NavigationRadius + 0.01f));
            Assert.That(IsRouteClear(intersectingHullPlan.Route, new[] { obstacle },
                intersectingHull.NavigationHeight, 0.5f, intersectingHull.NavigationRadius), Is.True);
            Assert.That(lowerHullPlan.Destination, Is.EqualTo(new Vector3(2400f, -341f, 0f)));
            Assert.That(lowerHullPlan.Route.Length, Is.EqualTo(4800f).Within(0.05f));
        }

        [Test]
        public void Plan_ObstacleIgnoringShipFliesStraightThroughStationFootprint()
        {
            SetRangeValue("<Min>k__BackingField", new Vector2(-5000f, -5000f));
            SetRangeValue("<Max>k__BackingField", new Vector2(5000f, 5000f));
            var station = new RadarContact(Vector3.zero, 396f, false, -396f, 396f);
            var service = CreateService(new[] { station });
            var executor = new FakeAgent(new Vector3(-2400f, -341f, 0f), -341f, 1059.4355f, 10f, 1.5f,
                new ShipHullSpan(-416f, -267f)) { IgnoresMapObstacles = true };

            ShipNavigationPlan plan = Plan(service, executor, new Vector3(2400f, -341f, 0f));

            Assert.That(plan.Destination, Is.EqualTo(new Vector3(2400f, -341f, 0f)));
            Assert.That(plan.Route.Length, Is.EqualTo(4800f).Within(0.05f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Plan_ObstacleIgnoringShipCrossesHazardsAndMapBoundsIntoReservedDestination(bool reserveAsPending)
        {
            SpaceHazardData data = ScriptableObject.CreateInstance<SpaceHazardData>();
            try
            {
                HazardShape zone = TestHazards.CreateEllipse(data, Vector3.zero, Vector3.forward, 30f, 20f);
                var service = new ShipNavigationService(
                    new FakeMapObstacleContactProvider(new[] { new RadarContact(Vector3.zero, 30f, false) }),
                    new TestHazards { Sources = new IHazardSource[] { zone } }, new OfflineSession(TestPlayers.Human));
                _services.Add(service);
                Vector3 destination = new Vector3(300f, 0f, 0f);
                var parked = new FakeAgent(destination, 0f, 5f, 10f, 30f);
                service.Register(parked, destination);
                var executor = new FakeAgent(new Vector3(-300f, 0f, 0f), 0f, 1059.4355f, 10f, 1.5f)
                    { IgnoresMapObstacles = true };
                service.Register(executor, executor.NavigationPosition);

                ShipNavigationPlan plan = service.Plan(executor, Vector3.right, destination,
                    System.Array.Empty<RadarContact>(), 0.5f, executor.NavigationRadius, _mapRange,
                    reserveAsPending: reserveAsPending);

                Assert.That(plan.IsDeferred, Is.EqualTo(reserveAsPending));
                Assert.That(plan.IsStationary, Is.False);
                Assert.That(plan.Destination, Is.EqualTo(destination));
                Assert.That(plan.Route.Length, Is.EqualTo(600f).Within(0.01f));
                Assert.That(plan.Route.Pieces.Count, Is.EqualTo(1));
                Assert.That(plan.Route.Pieces[0].Curvature, Is.Zero);
                Assert.That(service.IsPositionClear(executor, destination, executor.NavigationRadius), Is.True);
            }
            finally { Object.DestroyImmediate(data); }
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void Plan_ObstacleIgnoringShipTurnsBeforeStraightApproach(bool preserveCourse, bool reserveAsPending)
        {
            var service = CreateService();
            var executor = new FakeAgent(Vector3.zero, 0f, 1059.4355f, 10f, 1.5f)
                { IgnoresMapObstacles = true };
            service.Register(executor, Vector3.zero);
            Vector3 destination = Vector3.back * 1000f;

            ShipNavigationPlan plan = service.Plan(executor, Vector3.forward, destination,
                System.Array.Empty<RadarContact>(), 0.5f, executor.NavigationRadius, _mapRange,
                preserveCourse, reserveAsPending);

            Assert.That(plan.TurnDuration, Is.EqualTo(120f).Within(0.01f));
            Assert.That(plan.Route.Length, Is.EqualTo(1000f).Within(0.01f));
            Assert.That(plan.Route.Pieces[0].Curvature, Is.Zero);
            Assert.That(plan.IsDeferred, Is.EqualTo(reserveAsPending),
                "Pursuit must brake and replan a turn instead of deferring until the old route finishes.");
        }

        [TestCase(false, 95f)]
        [TestCase(true, 300f)]
        public void MoveToPosition_OnlyObstacleIgnoringShipKeepsDestinationOutsideMap(bool ignoresMapObstacles,
            float expectedX)
        {
            GameObject ship = new GameObject("Map border order");
            try
            {
                ShipMoveComponent component = CreateReadyComponent(ship, out var navigation,
                    ignoresMapObstacles: ignoresMapObstacles);

                component.MoveToPosition(Vector3.right * 300f);

                Assert.That(navigation.LastDestination.x, Is.EqualTo(expectedX));
            }
            finally { Object.DestroyImmediate(ship); }
        }

        [Test]
        public void StationContact_UsesHullRadiusAndSpan()
        {
            var obstacle = new StationObstacle(new PlayerId(0), new Vector3(0f, -40f, 0f));

            RadarContact contact = obstacle.GetContact(62f, -112f, 32f);

            Assert.That(contact.Radius, Is.EqualTo(62f));
            Assert.That(contact.Bottom, Is.EqualTo(-112f));
            Assert.That(contact.Top, Is.EqualTo(32f));
        }

        [Test]
        public void IsReachable_StationOriginAllowsClearHullHeightsAndExteriorGoals()
        {
            var obstacle = new StationObstacle(new PlayerId(0), Vector3.zero);
            ShipNavigationService service = CreateService(new[] { obstacle.GetContact(30f, -10f, 10f) });

            Assert.That(service.IsReachable(Vector3.zero, Vector3.zero, 5f,
                new ShipHullSpan(11f, 15f), _mapRange), Is.True);
            Assert.That(service.IsReachable(Vector3.zero, Vector3.zero, 5f,
                new ShipHullSpan(-15f, -11f), _mapRange), Is.True);
            Assert.That(service.IsReachable(Vector3.zero, Vector3.zero, 5f,
                new ShipHullSpan(-1f, 1f), _mapRange), Is.False);
            Assert.That(service.IsReachable(Vector3.zero, new Vector3(70f, 0f, 0f), 5f,
                new ShipHullSpan(-1f, 1f), _mapRange), Is.True);
        }

        [Test]
        public void Plan_FliesAboveStationHullAndAvoidsItAtHullHeight()
        {
            var obstacle = new StationObstacle(new PlayerId(0), Vector3.zero);
            ShipNavigationService service = CreateService(new[] { obstacle.GetContact(30f, -10f, 10f) });
            var above = new FakeAgent(new Vector3(-80f, 20f, 0f), 20f, 5f, 10f, 5f,
                new ShipHullSpan(15f, 25f));
            var overlapping = new FakeAgent(new Vector3(-80f, 0f, 0f), 0f, 5f, 10f, 5f,
                new ShipHullSpan(-5f, 5f));

            ShipNavigationPlan clear = Plan(service, above, new Vector3(80f, 20f, 0f));
            ShipNavigationPlan detour = Plan(service, overlapping, new Vector3(80f, 0f, 0f));

            Assert.That(clear.Route.Length, Is.EqualTo(160f).Within(0.05f));
            Assert.That(detour.Route.Length, Is.GreaterThan(160f));
        }

        [Test]
        public void MapContacts_RemoveDestroyedStationFootprint()
        {
            var stations = new FakeStationRegistry { IsAlive = true };
            var provider = new MapObstacleContactProvider(null, stations);
            provider.UpdateState(new BattleMap(null, null, null,
                System.Array.Empty<MapObstacle>(),
                new[] { new StationObstacle(new PlayerId(0), Vector3.zero) }));
            var contacts = new List<RadarContact>();
            provider.CopyContacts(contacts);
            Assert.That(contacts.Count, Is.EqualTo(1));
            Assert.That(contacts[0].Radius, Is.EqualTo(30f), "Navigation blocks the hull, not the map keep-out radius.");
            Assert.That(contacts[0].Bottom, Is.EqualTo(-10f));
            Assert.That(contacts[0].Top, Is.EqualTo(10f));

            stations.Hull.HullTop = 20f;
            provider.CopyContacts(contacts);
            Assert.That(contacts[0].Top, Is.EqualTo(20f), "Upgrades must refresh the current hull span.");

            stations.IsSecondStation = true;
            provider.CopyContacts(contacts);
            Assert.That(contacts, Is.Empty, "A surviving second station cannot keep the main slot blocked.");

            stations.IsAlive = false;
            provider.CopyContacts(contacts);

            Assert.That(contacts, Is.Empty);
        }

        private sealed class FakeStationRegistry : IStationRegistry
        {
            public string Id => nameof(FakeStationRegistry);
            public bool IsAlive;
            public bool IsSecondStation;
            public readonly FakeStationHull Hull = new FakeStationHull();
            public bool HasProductionBase(PlayerId owner, bool stationsOnly = false) => IsAlive;
            public bool TryGetProductionBase(PlayerId owner,
                out IEntity productionBase, bool stationsOnly = false) =>
                TryGetLivingStation(owner, out productionBase);
            public bool TryGetLivingStation(PlayerId owner,
                out IEntity station)
            {
                IEntityFacade[] facades = IsSecondStation
                    ? new IEntityFacade[] { Hull, new SecondStationFacade() }
                    : new IEntityFacade[] { Hull };
                station = new Entity(null, null, facades, owner, 0, null, null);
                return IsAlive;
            }
        }

        private sealed class FakeStationHull : IStationHullFacade
        {
            public float HullBottom { get; set; } = -10f;
            public float HullTop { get; set; } = 10f;
            public float GetHullRadius(Vector3 center) => 30f;
            public bool IsHullBox(Collider collider) => false;
        }

        [Test]
        public void Plan_AvoidsMapObstacleCrossingRoute()
        {
            FakeAgent clearAgent = new FakeAgent(
                Vector3.zero,
                0f,
                5f,
                10f,
                30f);
            FakeAgent obstructedAgent = new FakeAgent(
                Vector3.zero,
                0f,
                5f,
                10f,
                30f);
            ShipNavigationService clearService = CreateService();
            ShipNavigationService obstructedService =
                CreateService();
            Vector3 destination = new Vector3(50f, 0f, 0f);

            ShipNavigationPlan clearPlan = Plan(
                clearService,
                clearAgent,
                destination);
            ShipNavigationPlan obstructedPlan = Plan(
                obstructedService,
                obstructedAgent,
                destination,
                new[]
                {
                    new RadarContact(
                        new Vector3(20f, 0f, 0f),
                        10f,
                        false)
                });

            Assert.That(
                obstructedPlan.Destination,
                Is.EqualTo(clearPlan.Destination));
            Assert.That(obstructedPlan.Detour.HasValue, Is.True);
            Assert.That(
                obstructedPlan.Route.Length,
                Is.GreaterThan(clearPlan.Route.Length));
            for (int i = 0; i < obstructedPlan.Trajectory.Length; i++)
            {
                Vector3 sample = obstructedPlan.Trajectory[i];
                float planarDistance = Vector2.Distance(
                    new Vector2(sample.x, sample.z),
                    new Vector2(20f, 0f));
                Assert.That(
                    planarDistance,
                    Is.GreaterThanOrEqualTo(14.999f),
                    $"Trajectory sample {i} entered the obstacle clearance.");
            }
        }

        [Test]
        public void Plan_AvoidsStaticMapObstacleBeforeRadarContact()
        {
            FakeAgent agent = new FakeAgent(
                Vector3.zero,
                0f,
                5f,
                10f,
                30f);
            RadarContact staticObstacle = new RadarContact(
                new Vector3(20f, 0f, 0f),
                10f,
                false);
            ShipNavigationService service = CreateService(
                new[] { staticObstacle });

            ShipNavigationPlan plan = Plan(
                service,
                agent,
                new Vector3(50f, 0f, 0f));

            Assert.That(plan.Detour.HasValue, Is.True);
        }

        [Test]
        public void Plan_IgnoresShipContactsAheadAndAtOrigin()
        {
            FakeAgent agent = new FakeAgent(
                Vector3.zero,
                0f,
                5f,
                10f,
                30f);
            ShipNavigationService service = CreateService();

            ShipNavigationPlan plan = Plan(
                service,
                agent,
                new Vector3(50f, 0f, 0f),
                new[]
                {
                    new RadarContact(
                        new Vector3(20f, 0f, 0f),
                        10f,
                        true),
                    new RadarContact(Vector3.zero, 10f, true)
                });

            Assert.That(plan.IsStationary, Is.False);
            Assert.That(plan.Destination, Is.EqualTo(new Vector3(50f, 0f, 0f)));
            Assert.That(plan.Detour.HasValue, Is.False);
        }

        [Test]
        public void Plan_SelectsClearDestinationWhenFinalPositionIsReserved()
        {
            FakeAgent ship = new FakeAgent(
                Vector3.zero,
                0f,
                4f,
                10f,
                90f);
            ShipNavigationService service = CreateService();
            Vector3 destination = new Vector3(40f, 0f, 0f);
            FakeAgent occupyingShip = new FakeAgent(
                destination,
                0f,
                4f,
                10f,
                90f);
            service.Register(occupyingShip, destination);

            ShipNavigationPlan plan = Plan(
                service,
                ship,
                destination);

            Assert.That(plan.IsStationary, Is.False);
            Assert.That(plan.Destination, Is.Not.EqualTo(destination));
            for (int i = 0; i < plan.Trajectory.Length; i++)
            {
                Assert.That(
                    Vector3.Distance(plan.Trajectory[i], destination),
                    Is.GreaterThanOrEqualTo(7.999f),
                    $"Trajectory sample {i} crossed the idle ship.");
            }
        }

        [Test]
        public void Plan_ReservedDestinationCloserThanTheRingSpacing_StaysInsteadOfFlyingBack()
        {
            // The ring slot facing the ship lies 2 radii from the point: 3 units behind a ship that is 5 away.
            FakeAgent ship = new FakeAgent(Vector3.zero, 0f, 4f, 10f, 90f);
            ShipNavigationService service = CreateService();
            Vector3 destination = new Vector3(5f, 0f, 0f);
            FakeAgent occupyingShip = new FakeAgent(destination, 0f, 4f, 10f, 90f);
            service.Register(occupyingShip, destination);
            service.Register(ship, ship.NavigationPosition);

            ShipNavigationPlan plan = service.Plan(ship, Vector3.right, destination,
                System.Array.Empty<RadarContact>(), 0.5f, ship.NavigationRadius, _mapRange);

            Assert.That(plan.IsStationary || Vector3.Distance(plan.Destination, destination) <
                Vector3.Distance(ship.NavigationPosition, destination), Is.True,
                "A substitute spot never lies farther from the requested point than the ship already is.");
        }

        // 2026-11-30 turn-back fix S3: a point ahead of the bow is never swapped for a spot behind it.
        [Test]
        public void IsSwappedBehindTheBow_OnlyWhenThePointIsAheadAndTheSubstituteBehind()
        {
            Vector3 ahead = new Vector3(1f, 0f, 20f);
            Assert.That(ShipNavigationService.IsSwappedBehindTheBow(Vector3.zero, Vector3.right, ahead,
                new Vector3(-5f, 0f, 15f)), Is.True);
            Assert.That(ShipNavigationService.IsSwappedBehindTheBow(Vector3.zero, Vector3.right, ahead,
                new Vector3(5f, 0f, 15f)), Is.False);
            Assert.That(ShipNavigationService.IsSwappedBehindTheBow(Vector3.zero, Vector3.right,
                new Vector3(-1f, 0f, 20f), new Vector3(-5f, 0f, 15f)), Is.False, "A point behind may stay behind.");
        }

        [Test]
        public void Plan_RoutesAroundOverlappingObstacleCluster()
        {
            RadarContact[] cluster =
            {
                new RadarContact(new Vector3(5f, 0f, 14f), 40.8f, false),
                new RadarContact(new Vector3(7f, 0f, 18f), 39.3f, false),
                new RadarContact(new Vector3(-22f, 0f, -7f), 39.3f, false),
                new RadarContact(new Vector3(-2f, 0f, 2f), 31.9f, false)
            };
            SetRangeValue("<Min>k__BackingField", new Vector2(-250f, -250f));
            SetRangeValue("<Max>k__BackingField", new Vector2(250f, 250f));
            FakeAgent agent = new FakeAgent(
                new Vector3(30f, 0f, 170f),
                0f,
                12f,
                4.5f,
                7.5f);
            ShipNavigationService service = CreateService(cluster);
            service.Register(agent, agent.NavigationPosition);
            Vector3 destination = new Vector3(-5f, 0f, -170f);

            ShipNavigationPlan plan = service.Plan(
                agent,
                Vector3.back,
                destination,
                System.Array.Empty<RadarContact>(),
                0.5f,
                agent.NavigationRadius,
                _mapRange);

            Assert.That(plan.IsStationary, Is.False);
            Assert.That(plan.Destination, Is.EqualTo(destination));
            Assert.That(
                IsRouteClear(
                    plan.Route,
                    cluster,
                    agent.NavigationHeight,
                    0.5f,
                    agent.NavigationRadius),
                Is.True);
        }

        [Test]
        public void Plan_StartInsideObstacleClearance_EscapesInsteadOfBlocking()
        {
            RadarContact obstacle = new RadarContact(
                new Vector3(10f, 0f, 0f),
                8f,
                false);
            FakeAgent agent = new FakeAgent(Vector3.zero, 0f, 5f, 10f, 30f);
            ShipNavigationService service = CreateService(new[] { obstacle });
            service.Register(agent, agent.NavigationPosition);

            ShipNavigationPlan plan = service.Plan(
                agent,
                Vector3.right,
                new Vector3(60f, 0f, 0f),
                System.Array.Empty<RadarContact>(),
                0.5f,
                agent.NavigationRadius,
                _mapRange);

            Assert.That(plan.IsStationary, Is.False);
            Assert.That(plan.Destination, Is.EqualTo(new Vector3(60f, 0f, 0f)));
        }

        [Test]
        public void Plan_StartInsideClearanceFacingAway_KeepsDirectCurvedRoute()
        {
            RadarContact obstacle = new RadarContact(
                new Vector3(-10f, 0f, 0f),
                8f,
                false);
            FakeAgent agent = new FakeAgent(Vector3.zero, 0f, 5f, 10f, 30f);
            ShipNavigationService service = CreateService(new[] { obstacle });
            service.Register(agent, agent.NavigationPosition);

            ShipNavigationPlan plan = service.Plan(
                agent,
                Vector3.right,
                new Vector3(60f, 0f, 20f),
                System.Array.Empty<RadarContact>(),
                0.5f,
                agent.NavigationRadius,
                _mapRange);

            Assert.That(plan.IsStationary, Is.False);
            Assert.That(plan.Detour.HasValue, Is.False);
            Assert.That(plan.TurnDuration, Is.Zero);
        }

        [Test]
        public void Plan_CrossingShipContacts_KeepDirectDestinations()
        {
            FakeAgent horizontalShip = new FakeAgent(
                Vector3.left * 40f,
                0f,
                4f,
                10f,
                90f);
            FakeAgent verticalShip = new FakeAgent(
                Vector3.back * 40f,
                0f,
                4f,
                10f,
                90f);
            ShipNavigationService service = CreateService();
            Vector3 horizontalDestination = Vector3.right * 40f;
            Vector3 verticalDestination = Vector3.forward * 40f;
            service.Register(horizontalShip, horizontalShip.NavigationPosition);
            service.Register(verticalShip, verticalShip.NavigationPosition);

            ShipNavigationPlan horizontalPlan = service.Plan(
                horizontalShip,
                Vector3.right,
                horizontalDestination,
                new[]
                {
                    new RadarContact(
                        verticalShip.NavigationPosition,
                        verticalShip.NavigationRadius,
                        true)
                },
                0.5f,
                horizontalShip.NavigationRadius,
                _mapRange);
            ShipNavigationPlan verticalPlan = service.Plan(
                verticalShip,
                Vector3.forward,
                verticalDestination,
                new[]
                {
                    new RadarContact(
                        horizontalShip.NavigationPosition,
                        horizontalShip.NavigationRadius,
                        true)
                },
                0.5f,
                verticalShip.NavigationRadius,
                _mapRange);

            Assert.That(horizontalPlan.Destination, Is.EqualTo(horizontalDestination));
            Assert.That(verticalPlan.Destination, Is.EqualTo(verticalDestination));
            Assert.That(horizontalPlan.Detour.HasValue, Is.False);
            Assert.That(verticalPlan.Detour.HasValue, Is.False);
            Assert.That(horizontalPlan.TurnDuration, Is.Zero);
            Assert.That(verticalPlan.TurnDuration, Is.Zero);
        }

        [Test]
        public void Plan_ResolvesDestinationInsideMapObstacle()
        {
            FakeAgent agent = new FakeAgent(
                Vector3.zero,
                0f,
                5f,
                10f,
                30f);
            ShipNavigationService service = CreateService();
            Vector3 obstacleCenter = new Vector3(20f, 0f, 0f);

            ShipNavigationPlan plan = Plan(
                service,
                agent,
                obstacleCenter,
                new[]
                {
                    new RadarContact(obstacleCenter, 10f, false)
                });

            Assert.That(
                Vector3.Distance(plan.Destination, obstacleCenter),
                Is.GreaterThanOrEqualTo(14.999f));
        }

        [Test]
        public void Plan_DestinationBehindAtRest_PivotsAndFliesStraight()
        {
            FakeAgent ship = new FakeAgent(Vector3.zero, 0f, 5f, 10f, 30f);
            ShipNavigationService service = CreateService();
            service.Register(ship, ship.NavigationPosition);

            ShipNavigationPlan plan = service.Plan(
                ship,
                Vector3.forward,
                Vector3.back * 40f,
                System.Array.Empty<RadarContact>(),
                0.5f,
                ship.NavigationRadius,
                _mapRange);

            Assert.That(plan.TurnDuration, Is.GreaterThan(0f), "The hull turns in place first.");
            Assert.That(Vector3.Angle(plan.Route.InitialTangent, Vector3.back), Is.LessThan(0.5f));
            Assert.That(plan.Route.Length, Is.EqualTo(40f).Within(0.01f), "No start arc: a straight leg.");
        }

        [Test]
        public void Plan_DestinationBehindUnderWay_PivotsAndFliesStraight()
        {
            // Brake, pivot, go: a ship under way flies no loop to a point behind it (ShipMoveComponent brakes first).
            FakeAgent ship = new FakeAgent(Vector3.zero, 0f, 5f, 10f, 30f) { NavigationCurrentSpeed = 10f };
            ShipNavigationService service = CreateService();
            service.Register(ship, ship.NavigationPosition);

            ShipNavigationPlan plan = service.Plan(
                ship,
                Vector3.forward,
                Vector3.back * 40f,
                System.Array.Empty<RadarContact>(),
                0.5f,
                ship.NavigationRadius,
                _mapRange);

            Assert.That(plan.TurnDuration, Is.GreaterThan(0f), "The hull turns in place first.");
            Assert.That(plan.Detour.HasValue, Is.False);
            Assert.That(Vector3.Angle(plan.Route.InitialTangent, Vector3.back), Is.LessThan(0.5f));
            Assert.That(plan.Route.Length, Is.EqualTo(40f).Within(0.01f), "No start arc: a straight leg.");
        }

        [Test]
        public void Plan_ObstacleAheadAndDestinationBehindUnderWay_PivotsAwayFromTheObstacle()
        {
            FakeAgent ship = new FakeAgent(
                Vector3.zero,
                0f,
                2f,
                10f,
                30f) { NavigationCurrentSpeed = 10f };
            RadarContact obstacle = new RadarContact(
                Vector3.forward * 8f,
                3f,
                false);
            ShipNavigationService service = CreateService(
                new[] { obstacle });
            service.Register(ship, ship.NavigationPosition);

            ShipNavigationPlan plan = service.Plan(
                ship,
                Vector3.forward,
                Vector3.back * 20f,
                System.Array.Empty<RadarContact>(),
                0.5f,
                ship.NavigationRadius,
                _mapRange);

            Assert.That(plan.TurnDuration, Is.GreaterThan(0f), "The hull turns in place first.");
            Assert.That(Vector3.Angle(plan.Route.InitialTangent, Vector3.back), Is.LessThan(0.5f),
                "No arc toward the obstacle ahead.");
            Assert.That(
                IsRouteClear(
                    plan.Route,
                    new[] { obstacle },
                    ship.NavigationHeight,
                    0.5f,
                    ship.NavigationRadius),
                Is.True);
        }

        [Test]
        public void Plan_EnclosedDestination_MovesToNearestReachableSpot()
        {
            FakeAgent agent = new FakeAgent(new Vector3(-60f, 0f, 0f), 0f, 4f, 10f, 30f);
            List<RadarContact> ring = new List<RadarContact>();
            for (int i = 0; i < 24; i++)
            {
                float angle = i * Mathf.PI * 2f / 24f;
                ring.Add(new RadarContact(
                    new Vector3(40f + Mathf.Cos(angle) * 25f, 0f, Mathf.Sin(angle) * 25f),
                    6f,
                    false));
            }

            ShipNavigationPlan plan = Plan(
                CreateService(ring),
                agent,
                new Vector3(40f, 0f, 0f));

            Assert.That(plan.IsStationary, Is.False);
            Assert.That(
                Vector3.Distance(plan.Destination, new Vector3(40f, 0f, 0f)),
                Is.GreaterThan(25f),
                "The ship must stop outside the sealed ring, not inside it.");
        }

        [Test]
        public void RepeatedMoveDuringHyperspace_KeepsPendingReservation()
        {
            GameObject gameObject = new GameObject(nameof(RepeatedMoveDuringHyperspace_KeepsPendingReservation));
            try
            {
                ShipMoveComponent component = CreateReadyComponent(gameObject,
                    out RecordingShipNavigationService navigationService, false);
                Vector3 destination = new Vector3(25f, 0f, 0f);
                component.MoveToPosition(destination);
                int cancellations = navigationService.PendingCancellationCount;

                component.MoveToPosition(destination);

                Assert.That(navigationService.PlanCallCount, Is.EqualTo(1));
                Assert.That(navigationService.PendingCancellationCount, Is.EqualTo(cancellations));
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void StopDuringHyperspace_ClearsQueuedOrderAndPendingReservation()
        {
            GameObject gameObject = new GameObject(nameof(StopDuringHyperspace_ClearsQueuedOrderAndPendingReservation));
            try
            {
                ShipMoveComponent component = CreateReadyComponent(gameObject,
                    out RecordingShipNavigationService navigationService, false);
                SetPrivateField(component, "_isNavigationRegistered", true);
                GetModel(component).Queue(new System.Numerics.Vector3(25f, 0f, 0f));

                component.Stop();

                Assert.That(navigationService.PendingCancellationCount, Is.EqualTo(1));
                Assert.That(navigationService.PlanCallCount, Is.Zero);
                // Stop clears the queued order, but the hyperspace arrival still owns movement.
                Assert.That(component.IsMoving, Is.True);
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void Plan_OrderIntoObstacleCluster_EndsOnShipSide()
        {
            SetRangeValue("<Min>k__BackingField", new Vector2(-1000f, -1000f));
            SetRangeValue("<Max>k__BackingField", new Vector2(1000f, 1000f));
            List<RadarContact> cluster = new List<RadarContact>();
            for (int x = -2; x <= 2; x++)
            {
                for (int z = -2; z <= 2; z++)
                {
                    cluster.Add(new RadarContact(new Vector3(x * 60f, 0f, z * 60f), 45f, false));
                }
            }

            FakeAgent agent = new FakeAgent(new Vector3(-500f, 0f, 0f), 0f, 36f, 10f, 20f);

            ShipNavigationPlan plan = Plan(CreateService(cluster), agent, Vector3.zero);

            Assert.That(plan.IsStationary, Is.False);
            Assert.That(plan.Destination.x, Is.LessThan(0f));
            Assert.That(plan.Route.Length, Is.LessThan(400f));
        }

        [Test]
        public void RequestPlan_RunsAtMostFourQueuedPlansPerFrameInOrder()
        {
            ShipNavigationService service = CreateService();
            List<int> executed = new List<int>();
            for (int i = 0; i < 6; i++)
            {
                service.RequestPlan(new RecordingPlanRequester(i, executed));
            }

            service.LateTick();
            Assert.That(executed, Is.EqualTo(new[] { 0, 1, 2, 3 }));

            service.LateTick();
            Assert.That(executed, Is.EqualTo(new[] { 0, 1, 2, 3, 4, 5 }));
        }

        [Test]
        public void FailedPursuit_HoldsUntilDestinationChangesOrNewOrderArrives()
        {
            GameObject ship = new GameObject("Failed pursuit");
            try
            {
                ShipMoveComponent component = CreateReadyComponent(ship, out var navigation);
                navigation.IsStationary = true;
                Vector3 destination = Vector3.forward * 50f;
                component.MoveToPosition(destination, preserveCourse: true);
                for (int i = 0; i < 20; i++)
                    component.MoveToPosition(destination + Vector3.right * 0.01f, preserveCourse: true);
                Assert.That(navigation.PlanCallCount, Is.EqualTo(1));
                Assert.That(component.IsMoving, Is.False);
                Assert.That(GetModel(component).PendingDestination, Is.Null);

                destination += Vector3.right * component.NavigationRadius * 2f;
                component.MoveToPosition(destination, preserveCourse: true);
                Assert.That(navigation.PlanCallCount, Is.EqualTo(2));
                component.MoveToPosition(destination);
                Assert.That(navigation.PlanCallCount, Is.EqualTo(3));
            }
            finally { Object.DestroyImmediate(ship); }
        }

        [Test]
        public void GravityWellAnchor_RefusesTravelAndReleasingMidBrakeKeepsTheNextOrder()
        {
            const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
            GameObject ship = new GameObject("Anchored ship");
            try
            {
                CombatModifiers modifiers = new CombatModifiers();
                ShipMoveComponent component = CreateReadyComponent(ship, out var navigation, modifiers: modifiers);
                navigation.IsDeferred = false;
                MethodInfo syncAnchor = typeof(ShipMoveComponent).GetMethod("SyncAnchor", PRIVATE_INSTANCE);
                FieldInfo anchorBraking = typeof(ShipMoveComponent).GetField("_isAnchorBraking", PRIVATE_INSTANCE);
                object motion = typeof(ShipMoveComponent).GetField("_motion", PRIVATE_INSTANCE).GetValue(component);
                FieldInfo motionBraking = motion.GetType().GetField("_isBraking", PRIVATE_INSTANCE);
                Assert.That(syncAnchor, Is.Not.Null);
                Assert.That(anchorBraking, Is.Not.Null);
                Assert.That(motionBraking, Is.Not.Null);

                // The well starts while the ship is still braking from its last leg.
                motionBraking.SetValue(motion, true);
                modifiers.AddMovementAnchor();
                syncAnchor.Invoke(component, null);
                Assert.That(anchorBraking.GetValue(component), Is.True);
                component.MoveToPosition(Vector3.forward * 50f);
                Assert.That(navigation.PlanCallCount, Is.Zero, "An anchored ship never plans travel.");

                // Retreat ends the well before the brake finishes, then issues its move.
                modifiers.RemoveMovementAnchor();
                syncAnchor.Invoke(component, null);
                Assert.That(anchorBraking.GetValue(component), Is.False);
                motionBraking.SetValue(motion, false);
                component.MoveToPosition(Vector3.forward * 50f);
                Assert.That(component.IsMoving, Is.True);
                component.Tick();
                Assert.That(component.IsMoving, Is.True, "The finished brake must not stop the order issued after the well.");
            }
            finally { Object.DestroyImmediate(ship); }
        }

        [Test]
        public void QueuedOrders_OnlyPlanLatestDestination()
        {
            GameObject ship = new GameObject("Queued orders");
            try
            {
                ShipMoveComponent component = CreateReadyComponent(ship, out var navigation);
                navigation.ExecuteImmediately = false;
                component.MoveToPosition(Vector3.forward * 25f);
                component.MoveToPosition(Vector3.forward * 50f);
                Assert.That(navigation.PlanCallCount, Is.Zero);
                Assert.That(navigation.PendingPlans.Count, Is.EqualTo(1));
                Assert.That(component.IsMoving, Is.True);
                navigation.PendingPlans.Dequeue().ExecuteQueuedPlan();
                Assert.That(navigation.PlanCallCount, Is.EqualTo(1));
                Assert.That(navigation.LastDestination.z, Is.EqualTo(50f));
            }
            finally { Object.DestroyImmediate(ship); }
        }

        [Test]
        public void HyperspaceCompletion_QueuesLandingPlan()
        {
            GameObject ship = new GameObject("Landing plan");
            try
            {
                ShipMoveComponent component = CreateReadyComponent(ship, out var navigation, isReady: false);
                component.MoveToPosition(Vector3.forward * 25f);
                navigation.ExecuteImmediately = false;
                typeof(ShipMoveComponent).GetMethod("FinishHyperSpaceJump",
                    BindingFlags.Instance | BindingFlags.NonPublic).Invoke(component, null);
                Assert.That(navigation.PlanCallCount, Is.EqualTo(1));
                Assert.That(navigation.PendingPlans.Count, Is.EqualTo(1));
                Assert.That(component.IsMoving, Is.True);
                navigation.PendingPlans.Dequeue().ExecuteQueuedPlan();
                Assert.That(navigation.PlanCallCount, Is.EqualTo(2));
            }
            finally { Object.DestroyImmediate(ship); }
        }

        [Test]
        public void ArrivalConflict_QueuesOnlyOneCorrection()
        {
            GameObject ship = new GameObject("Arrival conflict");
            try
            {
                ShipMoveComponent component = CreateReadyComponent(ship, out var navigation);
                navigation.IsDeferred = false;
                component.MoveToPosition(Vector3.forward * 25f);
                navigation.ExecuteImmediately = false;
                navigation.IsClear = false;
                TickMotion(component, 1000f);
                Assert.That(navigation.PlanCallCount, Is.EqualTo(1));
                Assert.That(navigation.PendingPlans.Count, Is.EqualTo(1));
                navigation.PendingPlans.Dequeue().ExecuteQueuedPlan();
                TickMotion(component, 1000f);
                Assert.That(navigation.PlanCallCount, Is.EqualTo(2));
                Assert.That(navigation.PendingPlans, Is.Empty);
                Assert.That(component.IsMoving, Is.False);
                for (int i = 0; i < 20; i++)
                    component.MoveToPosition(Vector3.forward * 25f, preserveCourse: true);
                Assert.That(navigation.PendingPlans, Is.Empty);
                component.MoveToPosition(Vector3.forward * 25f);
                Assert.That(navigation.PendingPlans.Count, Is.EqualTo(1));
            }
            finally { Object.DestroyImmediate(ship); }
        }

        [Test]
        public void CombatHold_RepeatedRangeStopsPreserveSettlingAndDoNotReplanOnArrival()
        {
            var ship = new GameObject("Combat settling");
            try
            {
                ShipMoveComponent component = CreateReadyComponent(ship, out var navigation);
                SetPrivateField(component, "_isNavigationRegistered", true);
                navigation.IsDeferred = false;
                var target = new SpacingTarget(ship.transform);
                component.HoldPosition(target);
                int revision = component.SpacingRevision;

                Assert.That(component.TrySettle(Vector3.forward * 25f, revision), Is.True);
                for (int i = 0; i < 20; i++)
                {
                    component.HoldPosition(target);
                    component.MoveToPosition(Vector3.right * 50f, preserveCourse: true);
                }

                Assert.That(component.SpacingRevision, Is.EqualTo(revision));
                Assert.That(component.IsMoving, Is.True);
                Assert.That(navigation.PlanCallCount, Is.EqualTo(1));
                Assert.That(navigation.LastDestination, Is.EqualTo(Vector3.forward * 25f));
                navigation.IsClear = false;
                TickMotion(component, 1000f);
                Assert.That(component.IsMoving, Is.False);
                Assert.That(component.CanSettle, Is.True);
                Assert.That(navigation.PlanCallCount, Is.EqualTo(1));
                Assert.That(navigation.PendingPlans, Is.Empty);
            }
            finally { Object.DestroyImmediate(ship); }
        }

        [Test]
        public void CombatHold_SpacingNeverSettlesOutOfGunReachOfTheTarget()
        {
            var ship = new GameObject("Spacing within reach");
            var targetObject = new GameObject("Held target");
            try
            {
                const float REACH = 20f;
                ShipMoveComponent component = CreateReadyComponent(ship, out var navigation,
                    gunReach: new GunReach(REACH));
                SetPrivateField(component, "_isNavigationRegistered", true);
                navigation.IsDeferred = false;
                component.HoldPosition(new SpacingTarget(targetObject.transform));
                int plans = navigation.PlanCallCount;

                Assert.That(component.TrySettle(Vector3.forward * (REACH + 5f), component.SpacingRevision), Is.False);
                Assert.That(navigation.PlanCallCount, Is.EqualTo(plans));
                Assert.That(component.TrySettle(Vector3.forward * (REACH - 5f), component.SpacingRevision), Is.True);
            }
            finally
            {
                Object.DestroyImmediate(ship);
                Object.DestroyImmediate(targetObject);
            }
        }

        [Test]
        public void CombatHold_SettleGoalMovedByThePlannerIsRefusedAndTheShipStays()
        {
            var ship = new GameObject("Moved combat settling");
            var targetObject = new GameObject("Held target");
            try
            {
                ShipMoveComponent component = CreateReadyComponent(ship, out var navigation);
                SetPrivateField(component, "_isNavigationRegistered", true);
                navigation.IsDeferred = false;
                targetObject.transform.position = Vector3.forward * 30f;
                component.HoldPosition(new SpacingTarget(targetObject.transform));
                // The sideways spot is taken: the planner offers a free slot behind the ship instead.
                navigation.MovedDestination = Vector3.back * 40f;
                int stops = navigation.StopCallCount;

                Assert.That(component.TrySettle(Vector3.right * 10f, component.SpacingRevision), Is.False);
                Assert.That(component.IsMoving, Is.False);
                Assert.That(component.CanSettle, Is.True);
                Assert.That(navigation.StopCallCount, Is.GreaterThan(stops));
                Assert.That(ship.transform.position, Is.EqualTo(Vector3.zero));
            }
            finally
            {
                Object.DestroyImmediate(ship);
                Object.DestroyImmediate(targetObject);
            }
        }

        [Test]
        public void CombatHold_SettleGoalMovedSlightlyAheadOfTheBeamIsTaken()
        {
            var ship = new GameObject("Substituted combat settling");
            var targetObject = new GameObject("Held target");
            try
            {
                ShipMoveComponent component = CreateReadyComponent(ship, out var navigation);
                SetPrivateField(component, "_isNavigationRegistered", true);
                navigation.IsDeferred = false;
                targetObject.transform.position = Vector3.forward * 30f;
                component.HoldPosition(new SpacingTarget(targetObject.transform));
                // The sideways spot is taken; the planner's free slot sits next to it, ahead of the beam.
                navigation.MovedDestination = Vector3.right * 10f + Vector3.forward * 4f;

                Assert.That(component.TrySettle(Vector3.right * 10f, component.SpacingRevision), Is.True,
                    "A packed hull must be able to leave the stack.");
                Assert.That(component.IsMoving, Is.True);
            }
            finally
            {
                Object.DestroyImmediate(ship);
                Object.DestroyImmediate(targetObject);
            }
        }

        [Test]
        public void CombatHold_SettleHopLongerThanItsDistanceFailsInsteadOfLooping()
        {
            var ship = new GameObject("Looping combat settling");
            try
            {
                ShipMoveComponent component = CreateReadyComponent(ship, out var navigation);
                SetPrivateField(component, "_isNavigationRegistered", true);
                navigation.IsDeferred = false;
                component.HoldPosition(new SpacingTarget(ship.transform));
                Vector3 destination = Vector3.forward * 25f;
                navigation.RouteVia = destination + Vector3.right * 100f;
                int stops = navigation.StopCallCount;

                Assert.That(component.TrySettle(destination, component.SpacingRevision), Is.False);
                Assert.That(component.IsMoving, Is.False);
                Assert.That(component.CanSettle, Is.True);
                Assert.That(navigation.StopCallCount, Is.GreaterThan(stops));
            }
            finally { Object.DestroyImmediate(ship); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CombatHold_FinishedSettlingDoesNotStopAgainOnCancel(bool stationary)
        {
            var ship = new GameObject("Finished combat settling");
            try
            {
                ShipMoveComponent component = CreateReadyComponent(ship, out var navigation);
                SetPrivateField(component, "_isNavigationRegistered", true);
                navigation.IsDeferred = false;
                navigation.IsStationary = stationary;
                component.HoldPosition(new SpacingTarget(ship.transform));

                Assert.That(component.TrySettle(Vector3.forward * 25f, component.SpacingRevision),
                    Is.EqualTo(!stationary));
                if (!stationary) TickMotion(component, 1000f);
                Assert.That(component.IsMoving, Is.False);
                Assert.That(component.CanSettle, Is.True);
                int stops = navigation.StopCallCount;

                component.CancelCombatHold();

                Assert.That(navigation.StopCallCount, Is.EqualTo(stops));
                Assert.That(component.CanSettle, Is.False);
            }
            finally { Object.DestroyImmediate(ship); }
        }

        [TestCase("stop")]
        [TestCase("order")]
        [TestCase("target")]
        [TestCase("cancel")]
        public void CombatHold_ReplacementInvalidatesOldResultsAndSettling(string replacement)
        {
            var ship = new GameObject("Replace combat settling");
            try
            {
                ShipMoveComponent component = CreateReadyComponent(ship, out var navigation);
                SetPrivateField(component, "_isNavigationRegistered", true);
                navigation.IsDeferred = false;
                var target = new SpacingTarget(ship.transform);
                component.HoldPosition(target);
                int revision = component.SpacingRevision;
                Assert.That(component.TrySettle(Vector3.forward * 25f, revision), Is.True);

                switch (replacement)
                {
                    case "stop": component.Stop(); break;
                    case "order": component.MoveToPosition(Vector3.forward * 50f); break;
                    case "target": component.HoldPosition(new SpacingTarget(ship.transform)); break;
                    case "cancel": component.CancelCombatHold(); break;
                }

                Assert.That(component.SpacingRevision, Is.GreaterThan(revision));
                int plans = navigation.PlanCallCount;
                Assert.That(component.TrySettle(Vector3.back * 25f, revision), Is.False);
                Assert.That(navigation.PlanCallCount, Is.EqualTo(plans));
                Assert.That(component.CanSettle, Is.EqualTo(replacement == "target"));
                if (replacement != "order") Assert.That(component.IsMoving, Is.False);
            }
            finally { Object.DestroyImmediate(ship); }
        }

        [TestCase("hyperspace")]
        [TestCase("ion")]
        [TestCase("immobile")]
        [TestCase("unregistered")]
        [TestCase("released")]
        [TestCase("obstacle-exempt")]
        [TestCase("destroyed-target")]
        public void CombatHold_IneligibleShipsCannotRequestCorrections(string condition)
        {
            var ship = new GameObject("Ineligible combat settling");
            try
            {
                var modifiers = new CombatModifiers();
                ShipMoveComponent component = CreateReadyComponent(ship, out var navigation,
                    isReady: condition != "hyperspace", ignoresMapObstacles: condition == "obstacle-exempt",
                    modifiers: modifiers);
                SetPrivateField(component, "_isNavigationRegistered", condition != "unregistered");
                SetPrivateField(component, "_isReleased", condition == "released");
                var target = new SpacingTarget(ship.transform) { IsDestroyed = condition == "destroyed-target" };
                component.HoldPosition(target);
                if (condition == "ion") modifiers.SetIonDisabled(true);
                if (condition == "immobile") GetModel(component).ApplyMoveCoefficient(0f);

                Assert.That(component.CanSettle, Is.False);
                Assert.That(component.TrySettle(Vector3.forward * 25f, component.SpacingRevision), Is.False);
                Assert.That(navigation.PlanCallCount, Is.Zero);
            }
            finally { Object.DestroyImmediate(ship); }
        }

        [Test]
        public void Arrival_DoesNotReplaceNewerQueuedOrder()
        {
            GameObject ship = new GameObject("New order at arrival");
            try
            {
                ShipMoveComponent component = CreateReadyComponent(ship, out var navigation);
                navigation.IsDeferred = false;
                component.MoveToPosition(Vector3.forward * 25f);
                navigation.ExecuteImmediately = false;
                component.MoveToPosition(Vector3.forward * 50f);
                navigation.IsClear = false;
                TickMotion(component, 1000f);
                navigation.PendingPlans.Dequeue().ExecuteQueuedPlan();
                Assert.That(navigation.PlanCallCount, Is.EqualTo(2));
                Assert.That(navigation.LastDestination.z, Is.EqualTo(50f));
            }
            finally { Object.DestroyImmediate(ship); }
        }

        [Test]
        public void Replan_UsesActualHullHeadingAndBrakesDespiteZeroReportedTurn()
        {
            var ship = new GameObject("Misaligned reroute");
            try
            {
                ShipMoveComponent component = CreateReadyComponent(ship, out var navigation);
                navigation.IsDeferred = false;
                component.MoveToPosition(Vector3.forward * 50f);
                for (int i = 0; i < 100; i++) TickMotion(component, 0.02f);
                var motion = (ShipMovementTweenPlayer)typeof(ShipMoveComponent).GetField("_motion",
                    BindingFlags.Instance | BindingFlags.NonPublic).GetValue(component);
                Assert.That(motion.CurrentPathTangent.Value, Is.EqualTo(Vector3.forward));
                ship.transform.rotation = Quaternion.LookRotation(Vector3.right);
                SetPrivateField(component, "_lastPlanTime", -100f);
                component.MoveToPosition(Vector3.forward * 80f);
                Assert.That(navigation.PlanCallCount, Is.EqualTo(2));
                Assert.That(navigation.LastForward, Is.EqualTo(ship.transform.forward));
                Assert.That(motion.IsBraking, Is.True,
                    "The recording planner reports zero TurnDuration; actual hull mismatch still requires braking.");
            }
            finally { Object.DestroyImmediate(ship); }
        }

        // Step 5: the pursuit follower steers onto a new route under way; the legacy player braked first.
        [Test]
        public void PursuitFollower_ReplanOffTheBowKeepsMovingInsteadOfBraking()
        {
            var ship = new GameObject("Pursuit reroute");
            try
            {
                ShipMoveComponent component = CreateReadyComponent(ship, out var navigation, usePursuit: true);
                navigation.IsDeferred = false;
                component.MoveToPosition(Vector3.forward * 500f);
                for (int i = 0; i < 100; i++) TickMotion(component, 0.02f);
                var motion = (ShipMovementTweenPlayer)typeof(ShipMoveComponent).GetField("_motion",
                    BindingFlags.Instance | BindingFlags.NonPublic).GetValue(component);
                Assert.That(motion.CurrentSpeed, Is.GreaterThan(0f));
                SetPrivateField(component, "_lastPlanTime", -100f);
                component.MoveToPosition(ship.transform.position + Vector3.right * 300f);
                Assert.That(navigation.PlanCallCount, Is.EqualTo(2));
                Assert.That(motion.IsBraking, Is.False);
                TickMotion(component, 0.02f);
                Assert.That(motion.CurrentSpeed, Is.GreaterThan(0f), "The hull turns under way.");
            }
            finally { Object.DestroyImmediate(ship); }
        }

        [Test]
        public void DeferredCorrection_QueuesPlanAfterCurrentLeg()
        {
            GameObject ship = new GameObject("Deferred correction");
            try
            {
                ShipMoveComponent component = CreateReadyComponent(ship, out var navigation);
                navigation.IsDeferred = false;
                component.MoveToPosition(Vector3.forward * 25f);
                TickMotion(component, 0.01f);
                SetPrivateField(component, "_lastPlanTime", -100f);
                navigation.IsDeferred = true;
                component.MoveToPosition(Vector3.right * 25f, preserveCourse: true);
                Assert.That(navigation.PlanCallCount, Is.EqualTo(2));
                navigation.ExecuteImmediately = false;
                TickMotion(component, 1000f);
                Assert.That(navigation.PlanCallCount, Is.EqualTo(2));
                Assert.That(navigation.PendingPlans.Count, Is.EqualTo(1));
                navigation.PendingPlans.Dequeue().ExecuteQueuedPlan();
                Assert.That(navigation.PlanCallCount, Is.EqualTo(3));
                Assert.That(navigation.LastDestination.x, Is.EqualTo(25f));
            }
            finally { Object.DestroyImmediate(ship); }
        }

        private static void TickMotion(ShipMoveComponent component, float deltaTime)
        {
            object motion = typeof(ShipMoveComponent).GetField("_motion",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(component);
            motion.GetType().GetMethod("Tick").Invoke(motion, new object[] { deltaTime });
        }

        [Test]
        public void FillReachability_SamplesOneContactSnapshotAndMatchesPointQueries()
        {
            var obstacles = new[]
            {
                new RadarContact(new Vector3(0f, 0f, 60f), 65f, false),
                new RadarContact(new Vector3(0f, 0f, -60f), 65f, false)
            };
            var provider = new FakeMapObstacleContactProvider(obstacles);
            var service = new ShipNavigationService(provider, new TestHazards(), new OfflineSession(TestPlayers.Human));
            _services.Add(service);
            var origin = new Vector3(-85f, 0f, 0f);
            var positions = new[]
            {
                origin, new Vector3(-80f, 0f, 30f), Vector3.zero, new Vector3(85f, 0f, 0f)
            };
            var reachable = new bool[positions.Length];
            var span = new ShipHullSpan(-1f, 1f);

            service.FillReachability(origin, positions, reachable, 3f, span, _mapRange);

            Assert.That(provider.CopyCount, Is.EqualTo(1));
            Assert.That(reachable, Is.EqualTo(new[] { true, true, false, false }));
            for (int i = 0; i < positions.Length; i++)
                Assert.That(reachable[i], Is.EqualTo(service.IsReachable(origin, positions[i], 3f, span, _mapRange)));

            service.FillReachability(positions[3], positions, reachable, 3f, span, _mapRange);
            Assert.That(reachable, Is.EqualTo(new[] { false, false, false, true }),
                "Changing the station origin must select the new connected region.");
        }

        [Test]
        public void TryFillReachability_SchedulesWithoutPublishingAndKeepsScalarQueriesLive()
        {
            var provider = new FakeMapObstacleContactProvider(new[]
            {
                new RadarContact(Vector3.zero, 10f, false)
            });
            var service = new ShipNavigationService(provider, new TestHazards(), new OfflineSession(TestPlayers.Human));
            _services.Add(service);
            var origin = new Vector3(-80f, 0f, 0f);
            var positions = new[] { origin, Vector3.zero };
            var published = new[] { false, true };
            var span = new ShipHullSpan(-1f, 1f);

            bool ready = service.TryFillReachability(origin, positions, published, 3f, span, _mapRange, true);

            Assert.That(ready, Is.False);
            Assert.That(provider.CopyCount, Is.EqualTo(1));
            Assert.That(published, Is.EqualTo(new[] { false, true }),
                "Scheduling must not overwrite the currently displayed mask.");
            Assert.That(service.IsReachable(origin, origin, 3f, span, _mapRange), Is.True);
            Assert.That(service.IsReachable(origin, Vector3.zero, 3f, span, _mapRange), Is.False);
        }

        private ShipNavigationService CreateService(
            IReadOnlyList<RadarContact> staticObstacles = null)
        {
            ShipNavigationService service = new ShipNavigationService(
                new FakeMapObstacleContactProvider(
                    staticObstacles ??
                    System.Array.Empty<RadarContact>()), new TestHazards(), new OfflineSession(TestPlayers.Human));
            _services.Add(service);
            return service;
        }

        private ShipNavigationPlan Plan(
            ShipNavigationService shipNavigationService,
            FakeAgent agent,
            Vector3 destination,
            IReadOnlyList<RadarContact> contacts = null)
        {
            shipNavigationService.Register(agent, agent.NavigationPosition);
            return shipNavigationService.Plan(
                agent,
                Vector3.right,
                destination,
                contacts ?? System.Array.Empty<RadarContact>(),
                0.5f,
                agent.NavigationRadius,
                _mapRange);
        }

        private void SetRangeValue(string fieldName, Vector2 value)
        {
            FieldInfo field = _mapRange.GetType().BaseType?.GetField(
                fieldName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null);
            field.SetValue(_mapRange, value);
        }

        private ShipMoveComponent CreateReadyComponent(
            GameObject gameObject,
            out RecordingShipNavigationService recordingShipNavigationService,
            bool isReady = true,
            bool ignoresMapObstacles = false,
            CombatModifiers modifiers = null,
            GunReach gunReach = null,
            bool usePursuit = false)
        {
            recordingShipNavigationService = new RecordingShipNavigationService();
            modifiers ??= new CombatModifiers();
            ShipMoveModel model = new ShipMoveModel(
                new FakeShipMoveData { IgnoresMapObstacles = ignoresMapObstacles }, modifiers);
            if (isReady)
            {
                model.FinishArrival();
            }

            ShipMoveComponent component = gameObject.AddComponent<ShipMoveComponent>();
            MethodInfo construct = typeof(ShipMoveComponent).GetMethod("Construct",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(construct, Is.Not.Null);
            construct.Invoke(component, new object[] { new FakeMapModel(_mapRange), null,
                recordingShipNavigationService, new IgnoredSpawnClearance(), null, null,
                gunReach ?? new GunReach(float.PositiveInfinity), model, modifiers,
                ShipType.Arquitens, Vector3.zero, TestPlayers.Human, ShipSpawnPose.Hyperspace, 1L,
                new EmpireAtWar.Services.Ships.ShipFacingSolveScheduler() });
            System.Type motionType = typeof(ShipMoveComponent).Assembly.GetType(
                "EmpireAtWar.Components.Ship.Movement.ShipMovementTweenPlayer");
            Assert.That(motionType, Is.Not.Null);
            object motion = System.Activator.CreateInstance(motionType,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                null, new object[] { gameObject.transform, gameObject.transform,
                    gameObject.AddComponent<LineRenderer>(), DG.Tweening.Ease.Linear, usePursuit }, null);
            SetPrivateField(component, "_motion", motion);
            SetPrivateField(component, "_enginePlumes",
                new ShipEnginePlumes(System.Array.Empty<TrailRenderer>(), 1f));
            return component;
        }

        private static TrailRenderer CreateEngineTrail(GameObject gameObject, float width)
        {
            var trail = new GameObject("Engine trail").AddComponent<TrailRenderer>();
            trail.transform.SetParent(gameObject.transform, false);
            trail.widthMultiplier = width;
            trail.emitting = false;
            return trail;
        }

        [Test]
        public void EngineTrails_ReachFourteenWidthsAtFullPaceUnlessLifetimeIsCapped()
        {
            GameObject ship = new GameObject("Trail length");
            try
            {
                TrailRenderer narrow = CreateEngineTrail(ship, 1f);
                TrailRenderer wide = CreateEngineTrail(ship, 100f);
                const float PACE = 20f;
                new ShipEnginePlumes(new[] { narrow, wide }, PACE);
                Assert.That(narrow.time * PACE, Is.EqualTo(14f * narrow.widthMultiplier).Within(0.001f),
                    "Trail length = pace × lifetime.");
                Assert.That(wide.time, Is.LessThan(14f * wide.widthMultiplier / PACE),
                    "Slow wide trails are capped so they reshape quickly in turns.");
                Assert.That(wide.time, Is.GreaterThanOrEqualTo(narrow.time));
                foreach (TrailRenderer trail in new[] { narrow, wide })
                {
                    Assert.That(trail.minVertexDistance, Is.GreaterThan(0f));
                    Assert.That(trail.minVertexDistance, Is.LessThan(PACE * trail.time));
                }
            }
            finally { Object.DestroyImmediate(ship); }
        }

        [Test]
        public void EngineTrails_StayHiddenDuringJumpAndStartFreshOnArrival()
        {
            GameObject ship = new GameObject("Trail arrival");
            try
            {
                ShipMoveComponent component = CreateReadyComponent(ship, out _, isReady: false);
                TrailRenderer trail = CreateEngineTrail(ship, 1f);
                trail.emitting = true; // e.g. a pooled hull that was flying before release
                var plumes = new ShipEnginePlumes(new[] { trail }, 10f);
                SetPrivateField(component, "_enginePlumes", plumes);
                plumes.Stop();
                Assert.That(trail.emitting, Is.False, "No trail points during the jump.");
                Assert.That(trail.enabled, Is.False, "Nothing is drawn during the jump.");
                Assert.That(trail.positionCount, Is.Zero);
                typeof(ShipMoveComponent).GetMethod("FinishHyperSpaceJump",
                    BindingFlags.Instance | BindingFlags.NonPublic).Invoke(component, null);
                Assert.That(trail.enabled, Is.True);
                Assert.That(trail.emitting, Is.True);
                Assert.That(trail.positionCount, Is.Zero, "The trail starts fresh at the landing point.");
            }
            finally { Object.DestroyImmediate(ship); }
        }

        private sealed class IgnoredSpawnClearance : IShipSpawnClearance
        {
            public float GetPlanarRadius(ShipType shipType) => 1f;

            public bool IsClear(PlayerId owner, ShipType shipType, Vector3 position) => true;

            public bool IsClear(ShipType shipType, Vector3 position, Quaternion rotation) => true;

            public void ReserveLanding(object ship, PlayerId owner, ShipType shipType, Vector3 position)
            {
            }

            public void ReserveLanding(object ship, ShipType shipType, Vector3 position, Quaternion rotation)
            {
            }

            public void ReleaseLanding(object ship)
            {
            }
        }

        private sealed class GunReach : IWeaponFacing
        {
            private readonly float _reach;
            public GunReach(float reach) => _reach = reach;
            public float GetFiringTurnAngle(IEntity target, Vector3 pivot, float? targetBearing = null) =>
                targetBearing.GetValueOrDefault();
            public bool IsWithinReach(float distance, float contactDistance, ShipClass targetClass) =>
                distance <= _reach;
        }

        private sealed class SpacingTarget : IEntity, IEntityTransformFacade, IHealthModelObserver
        {
            public long Id => 1;
            public PlayerId Owner => TestPlayers.Enemy;
            public IHealthModelObserver HealthModel => this;
            public Transform Transform { get; }
            public bool IsDestroyed { get; set; }
            public bool HasUnits => true;
            public SpacingTarget(Transform transform) => Transform = transform;
            public T GetFacade<T>() where T : IEntityFacade => (T)(IEntityFacade)this;
            public bool TryGetFacade<T>(out T facade) where T : IEntityFacade
            { facade = this is T value ? value : default; return facade != null; }
            public event System.Action OnDestroy { add { } remove { } }
            public event System.Action OnValueChanged { add { } remove { } }
            public IReadOnlyList<IReadOnlyHardPointModel> HardPointModels => System.Array.Empty<HardPointModel>();
            public float Hull => 1f;
            public ShipClass ShipClass => ShipClass.Capital;
            public bool HasLiveHardPoints => true;
            public float HullPercentage => 1f;
            public float Shields => 1f;
            public float ShieldPercentage => 1f;
            public bool IsLostShieldGenerator => false;
            public bool HasShields => true;
            public IHardPointModel[] GetShipUnits(HardPointType type) => System.Array.Empty<IHardPointModel>();
        }

        private static ShipMoveModel GetModel(ShipMoveComponent component)
        {
            PropertyInfo property = typeof(MonoComponent<ShipMoveModel>)
                .GetProperty("Model", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(property, Is.Not.Null);
            return (ShipMoveModel)property.GetValue(component);
        }

        private static void SetPrivateField(
            ShipMoveComponent component,
            string fieldName,
            object value)
        {
            FieldInfo field = typeof(ShipMoveComponent).GetField(
                fieldName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null);
            field.SetValue(component, value);
        }

        private static bool IsRouteClear(ShipRoute route, IReadOnlyList<RadarContact> contacts,
            float shipHeight, float heightTolerance, float clearance)
        {
            int cursor = 0;
            int count = Mathf.Max(1, Mathf.CeilToInt(route.Length / 0.25f));
            for (int i = 0; i <= count; i++)
            {
                Vector3 point = route.EvaluateDistance(route.Length * i / count, ref cursor, out _, out _);
                if (!ShipAvoidancePlanner.IsPointClear(point, contacts, shipHeight, heightTolerance,
                        Mathf.Max(0f, clearance - 0.001f))) return false;
            }
            return true;
        }

        private sealed class FakeAgent : IShipNavigationAgent
        {
            public Vector3 NavigationPosition { get; }
            public float NavigationHeight { get; }
            public ShipHullSpan NavigationHullSpan { get; }
            public float NavigationRadius { get; }
            public float NavigationSpeed { get; }
            public float NavigationCurrentSpeed { get; set; }
            public float NavigationRotationSpeed { get; }
            public bool IgnoresMapObstacles { get; set; }

            public FakeAgent(
                Vector3 position,
                float height,
                float radius,
                float speed,
                float rotationSpeed,
                ShipHullSpan? hullSpan = null)
            {
                NavigationPosition = position;
                NavigationHeight = height;
                NavigationRadius = radius;
                NavigationSpeed = speed;
                NavigationRotationSpeed = rotationSpeed;
                NavigationHullSpan = hullSpan ?? ShipHullSpan.Unbounded;
            }
        }

        private sealed class FakeMapObstacleContactProvider :
            IMapObstacleContactProvider
        {
            private readonly IReadOnlyList<RadarContact> _contacts;

            public string Id => nameof(FakeMapObstacleContactProvider);

            public int CopyCount { get; private set; }

            public FakeMapObstacleContactProvider(
                IReadOnlyList<RadarContact> contacts)
            {
                _contacts = contacts;
            }

            public void CopyContacts(List<RadarContact> destination)
            {
                CopyCount++;
                destination.Clear();
                for (int i = 0; i < _contacts.Count; i++)
                {
                    destination.Add(_contacts[i]);
                }
            }
        }

        private sealed class FakeMapModel : IMapModelObserver
        {
            public Vector2Range SizeRange { get; }

            public FakeMapModel(Vector2Range sizeRange)
            {
                SizeRange = sizeRange;
            }

            public Vector3 GetStationPosition(PlayerId owner)
            {
                return Vector3.zero;
            }
        }

        private sealed class FakeShipMoveData : IShipMoveData
        {
            public float Speed => 10f;
            public float Height => 0f;
            public float HullBottom => -1f;
            public float HullTop => 1f;
            public float RotationSpeed => 30f;
            public float TurnAcceleration => 30f;
            public float HyperSpaceDuration => 1f;
            public float BodyRotationMaxAngle => 10f;
            public float NavigationRadius => 5f;
            public bool IgnoresMapObstacles { get; set; }
        }

        private sealed class RecordingPlanRequester : IShipPlanRequester
        {
            private readonly int _index;
            private readonly List<int> _executed;

            public RecordingPlanRequester(int index, List<int> executed)
            {
                _index = index;
                _executed = executed;
            }

            public void ExecuteQueuedPlan() => _executed.Add(_index);
        }

        private sealed class RecordingShipNavigationService : IShipNavigationService
        {
            public string Id => nameof(RecordingShipNavigationService);
            public int PlanCallCount { get; private set; }
            public int StopCallCount { get; private set; }
            public int PendingCancellationCount { get; private set; }
            public Vector3 LastDestination { get; private set; }
            public bool IsDeferred { get; set; } = true;
            public bool IsStationary { get; set; }
            public bool IsClear { get; set; } = true;
            public bool ExecuteImmediately { get; set; } = true;
            public Queue<IShipPlanRequester> PendingPlans { get; } = new Queue<IShipPlanRequester>();
            // Routes through this point when set: a hop much longer than its straight distance (a turning loop).
            public Vector3? RouteVia { get; set; }
            // The planner's substitute when the requested goal is taken (a free ring slot elsewhere).
            public Vector3? MovedDestination { get; set; }

            public void Register(
                IShipNavigationAgent agent,
                Vector3 initialFinalPosition)
            {
            }

            public void Unregister(IShipNavigationAgent agent)
            {
            }

            public void Stop(IShipNavigationAgent agent)
            {
                StopCallCount++;
            }

            public void CancelPendingDestination(IShipNavigationAgent agent)
            {
                PendingCancellationCount++;
            }

            public bool IsPositionClear(Vector3 position, float navigationRadius, bool includeReservations = true)
            {
                return true;
            }

            public bool IsPositionClear(
                IShipNavigationAgent agent,
                Vector3 position,
                float navigationRadius)
            {
                return IsClear;
            }

            public bool IsReachable(Vector3 from, Vector3 to, float clearance, ShipHullSpan hullSpan,
                Vector2Range mapRange) => true;

            public void FillReachability(Vector3 from, Vector3[] positions, bool[] reachable, float clearance,
                ShipHullSpan hullSpan, Vector2Range mapRange) => System.Array.Fill(reachable, true);

            public bool TryFillReachability(Vector3 from, Vector3[] positions, bool[] reachable, float clearance,
                ShipHullSpan hullSpan, Vector2Range mapRange, bool forceRefresh)
            {
                FillReachability(from, positions, reachable, clearance, hullSpan, mapRange);
                return true;
            }

            public void RequestPlan(IShipPlanRequester requester)
            {
                if (ExecuteImmediately) requester.ExecuteQueuedPlan();
                else PendingPlans.Enqueue(requester);
            }

            public Vector3 LastForward { get; private set; }

            public ShipNavigationPlan Plan(
                IShipNavigationAgent agent,
                Vector3 forward,
                Vector3 requestedDestination,
                IReadOnlyList<RadarContact> obstacleContacts,
                float heightTolerance,
                float clearance,
                Vector2Range mapRange,
                bool preserveCourse = false,
                bool reserveAsPending = false)
            {
                PlanCallCount++;
                LastDestination = requestedDestination;
                LastForward = forward;
                if (MovedDestination.HasValue) requestedDestination = MovedDestination.Value;
                return new ShipNavigationPlan(
                    destination: requestedDestination,
                    detour: null,
                    route: RouteVia.HasValue
                        ? new ShipRoute(new[]
                        {
                            ShipRoutePiece.Line(agent.NavigationPosition, RouteVia.Value),
                            ShipRoutePiece.Line(RouteVia.Value, requestedDestination)
                        })
                        : new ShipRoute(new[] { ShipRoutePiece.Line(agent.NavigationPosition, requestedDestination) }),
                    turnDuration: 0f,
                    movementDuration: 0f,
                    isStationary: IsStationary,
                    isDeferred: IsDeferred);
            }
        }
    }
}
