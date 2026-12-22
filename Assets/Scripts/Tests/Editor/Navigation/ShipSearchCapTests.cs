using System.Collections.Generic;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Platform.Diagnostics;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Movement
{
    // Plan Ship_Overlap_Fix_Plan, M6: at most MAX_SEARCHES_PER_TICK speed-plan searches per planning tick; the other due
    // ships fly on and are served in the order they came due.
    [Category("Navigation")]
    public sealed class ShipSearchCapTests
    {
        private const int CAP = ShipAvoidanceCoordinator.MAX_SEARCHES_PER_TICK;
        private const int WAITING = 5;
        private const int WALL_ID = 100000;
        private const float SPEED = 20f;
        // Lanes side by side: close enough to need a search, too far apart to be in each other's way.
        private const float LANE_SPACING = 100f;
        private const float HALF_LENGTH = 30f;
        private const float HALF_WIDTH = 10f;

        private readonly List<LaneShip> _ships = new List<LaneShip>();
        private readonly DebugStates _states = new DebugStates();
        private ShipAvoidanceCoordinator _coordinator;
        private bool _writeBattleLogFiles;
        private bool _detailedConsoleLogs;
        private int _tick;

        // The coordinator logs telemetry rows; outside a battle there is no file to write them to.
        [SetUp]
        public void SetUp()
        {
            _writeBattleLogFiles = DiagnosticsSwitches.WriteBattleLogFiles;
            _detailedConsoleLogs = DiagnosticsSwitches.DetailedConsoleLogs;
            DiagnosticsSwitches.Apply(false, _detailedConsoleLogs);
            _coordinator = new ShipAvoidanceCoordinator(new NoMapObstacles()) { DebugView = _states };
            _tick = 0;
        }

        [TearDown]
        public void TearDown()
        {
            _coordinator.Dispose();
            _ships.Clear();
            DiagnosticsSwitches.Apply(_writeBattleLogFiles, _detailedConsoleLogs);
        }

        [Test]
        public void UpToTheCap_EveryDueShipSearchesAtOnce()
        {
            AddShips(CAP);

            Assert.That(Tick(), Is.EqualTo(CAP), "Every ship is on a new route.");
            for (int i = 0; i < 2 * ShipAvoidanceCoordinator.STAGGER_SLICES; i++)
            {
                int searches = Tick();
                var expected = new List<int>();
                foreach (LaneShip ship in _ships)
                    if ((ship.Id + _tick) % ShipAvoidanceCoordinator.STAGGER_SLICES == 0) expected.Add(ship.Id);
                Assert.That(searches, Is.EqualTo(expected.Count));
                Assert.That(PlannedIds(), Is.EqualTo(expected), "Only the ships on their slice.");
                Assert.That(_coordinator.SearchesOwed, Is.EqualTo(0));
            }
        }

        // Larger hulls carry higher ids: the queue follows the wait and the id, not the planning order.
        [Test]
        public void OverTheCap_ShipsAreServedInTheOrderTheyCameDue()
        {
            int count = 3 * CAP + 2;
            AddShips(count);

            Assert.That(Tick(), Is.EqualTo(CAP));
            Assert.That(_coordinator.SearchesOwed, Is.EqualTo(count - CAP));
            for (int first = CAP; first < count; first += CAP)
            {
                Assert.That(Tick(), Is.EqualTo(CAP));
                var expected = new List<int>();
                for (int id = first; id < Mathf.Min(first + CAP, count); id++) expected.Add(id);
                Assert.That(PlannedIds(), Is.SupersetOf(expected));
            }
        }

        [Test]
        public void OverTheCap_NoShipStarves()
        {
            int count = 6 * CAP;
            AddShips(count);
            // Every ship searches within one round of the queue after its slice comes up.
            int longest = ShipAvoidanceCoordinator.STAGGER_SLICES + Mathf.CeilToInt(count / (float)CAP);
            // The first tick hands every ship a plan, searched or free: count from there.
            Assert.That(Tick(), Is.EqualTo(CAP));
            var lastPlanned = new int[count];
            for (int id = 0; id < count; id++) lastPlanned[id] = _tick;

            for (int i = 0; i < 5 * longest; i++)
            {
                Assert.That(Tick(), Is.LessThanOrEqualTo(CAP));
                foreach (int id in PlannedIds()) lastPlanned[id] = _tick;
                for (int id = 0; id < count; id++)
                    Assert.That(_tick - lastPlanned[id], Is.LessThanOrEqualTo(longest), "Ship " + id);
            }
        }

        // A hull stands across every lane: a ship that searches finds no safe timing, one that waits must not look like it.
        [Test]
        public void WaitingShipWithoutAPlan_FliesFreelyAtRouteSpeed_NotBlockedNorRerouted()
        {
            int count = CAP + WAITING;
            AddShips(count);
            _coordinator.Register(WALL_ID, new LaneShip(WALL_ID, new Vector3(0.5f * count * LANE_SPACING, 0f, 60f), 10f,
                count * LANE_SPACING, null));

            Tick();

            for (int id = 0; id < count; id++)
            {
                LaneShip ship = _ships[id];
                bool searched = id < CAP;
                Assert.That(_states.Ships[id].State,
                    Is.EqualTo(searched ? ShipAvoidanceDebugState.Blocked : ShipAvoidanceDebugState.Free), "Ship " + id);
                Assert.That(ship.Reroutes, Is.EqualTo(searched ? 1 : 0), "Ship " + id);
                Assert.That(ship.HasPlan, Is.False, "No plan caps its speed.");
                Assert.That(_coordinator.TryGetPlan(id, ship.Route, out ShipSpeedProfile reserved, out _), Is.True);
                reserved.Evaluate(1f, out float distance, out float speed);
                Assert.That(speed, Is.EqualTo(SPEED).Within(0.001f));
                Assert.That(distance, Is.EqualTo(SPEED).Within(0.001f));
            }

            // O1 repeats cost no search, so only the ships that waited search now.
            Assert.That(Tick(), Is.EqualTo(WAITING));
            for (int id = CAP; id < count; id++)
                Assert.That(_states.Ships[id].State, Is.EqualTo(ShipAvoidanceDebugState.Blocked), "Ship " + id);
        }

        [Test]
        public void NewRoutesOverTheCap_WaitingShipsDropTheOldPlanAtOnce()
        {
            int count = CAP + WAITING;
            AddShips(count);
            for (int i = 0; i < 2 * ShipAvoidanceCoordinator.STAGGER_SLICES; i++) Tick();
            foreach (LaneShip ship in _ships) ship.FlyNewRoute();

            Assert.That(Tick(), Is.EqualTo(CAP));

            foreach (LaneShip ship in _ships)
            {
                Assert.That(ship.PlannedTick, Is.EqualTo(_tick), "Ship " + ship.Id);
                Assert.That(ship.PlannedRevision, Is.EqualTo(ship.Revision), "Ship " + ship.Id);
                Assert.That(_coordinator.TryGetPlan(ship.Id, ship.Route, out _, out _), Is.True, "Ship " + ship.Id);
            }
        }

        // One planning tick; returns the searches it ran.
        private int Tick()
        {
            int before = _coordinator.Searches;
            _tick++;
            foreach (LaneShip ship in _ships) ship.Tick = _tick;
            // Twice the interval: float sums never land just short of the next planning tick.
            _coordinator.Tick(_tick * 2f * ShipAvoidanceCoordinator.SNAPSHOT_INTERVAL);
            return _coordinator.Searches - before;
        }

        // Ships given a plan (or told to fly freely) this tick, by id; a ship that keeps its plan is told nothing.
        private List<int> PlannedIds()
        {
            var ids = new List<int>();
            foreach (LaneShip ship in _ships)
                if (ship.PlannedTick == _tick) ids.Add(ship.Id);
            return ids;
        }

        private void AddShips(int count)
        {
            for (int id = 0; id < count; id++)
            {
                var start = new Vector3(id * LANE_SPACING, 0f, 0f);
                var ship = new LaneShip(id, start, HALF_LENGTH + 0.01f * id, HALF_WIDTH, LaneShip.Lane(start));
                _ships.Add(ship);
                _coordinator.Register(id, ship);
            }
        }

        private sealed class NoMapObstacles : IMapObstacleContactProvider
        {
            public float FloorHeight => float.NegativeInfinity;
            public void CopyContacts(List<ObstacleContact> destination) => destination.Clear();
        }

        private sealed class DebugStates : IShipAvoidanceDebugView
        {
            public readonly List<ShipAvoidanceDebugShip> Ships = new List<ShipAvoidanceDebugShip>();

            public void Draw(IReadOnlyList<ShipAvoidanceDebugShip> ships)
            {
                Ships.Clear();
                Ships.AddRange(ships);
            }

            public void Hide() { }
        }

        // Reports flying its lane north at route speed from its start; without a route it stands.
        private sealed class LaneShip : IShipAvoidanceAgent
        {
            private const float LANE_LENGTH = 5000f;

            public readonly int Id;

            public int Tick { get; set; }
            public int Revision { get; private set; }
            public ShipRoute Route { get; private set; }
            public int PlannedTick { get; private set; }
            public int PlannedRevision { get; private set; }
            public bool HasPlan { get; private set; }
            public int Reroutes { get; private set; }
            public Vector3 NavigationPosition { get; }
            public float NavigationHeight => 0f;
            public ShipHullSpan NavigationHullSpan => new ShipHullSpan(-10f, 10f);
            public ShipHullSpan NavigationBaseHullSpan => NavigationHullSpan;
            public ShipHullSpan SweptHullSpan => NavigationHullSpan;
            public float NavigationRadius => HullHalfLength;
            public float NavigationSpeed => SPEED;
            public float NavigationCurrentSpeed => Route != null ? SPEED : 0f;
            public float NavigationRotationSpeed => 90f;
            public bool IgnoresMapObstacles => false;
            public float HullHalfLength { get; }
            public float HullHalfWidth { get; }
            public float ClimbRate => 0f;
            public float HeightOffsetTarget => 0f;
            public int OrderGroup => 0;
            public long EntityId => Id;
            public ShipGroupFormation OrderFormation => default;

            public LaneShip(int id, Vector3 position, float halfLength, float halfWidth, ShipRoute route)
            {
                Id = id;
                NavigationPosition = position;
                HullHalfLength = halfLength;
                HullHalfWidth = halfWidth;
                Route = route;
            }

            public static ShipRoute Lane(Vector3 start) =>
                new ShipRoute(new[] { ShipRoutePiece.Line(start, start + Vector3.forward * LANE_LENGTH) });

            public void FlyNewRoute()
            {
                Revision++;
                Route = Lane(NavigationPosition);
            }

            public bool TryGetAvoidanceState(out ShipAvoidanceState state)
            {
                state = new ShipAvoidanceState(Revision, Route != null, Vector3.forward, NavigationCurrentSpeed, SPEED,
                    10f, Route, 0f);
                return true;
            }

            public void SetSpeedPlan(int revision, ShipSpeedProfile profile)
            {
                PlannedTick = Tick;
                PlannedRevision = revision;
                HasPlan = profile != null;
            }

            public void SetHeightOffsetTarget(float target) { }

            public void Reroute(int revision) => Reroutes++;
        }
    }
}
