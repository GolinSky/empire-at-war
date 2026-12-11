using System.Collections.Generic;
using EmpireAtWar.Battle.Navigation;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Movement
{
    // Plan Ship_Speed_Planning_SIPP, O4: the Burst planner (ShipSpeedPlanBatch → ShipSpeedPlanJob) plans exactly what the
    // managed ShipSpeedPlanner plans on the same reservations and request: same pieces, failure, traffic and blockers.
    [Category("Navigation")]
    public sealed class ShipSpeedPlanJobTests
    {
        private const float SPEED = 20f;
        private const float ACCELERATION = 10f;
        private const float HALF_LENGTH = 30f;
        private const float HALF_WIDTH = 10f;
        private const float WINDOW = 60f;
        private const int OWN = 1;
        private const int OTHER = 2;
        private static readonly ShipHullSpan _layer = new ShipHullSpan(-10f, 10f);

        private ShipReservationTable _table;
        private ShipSpeedPlanBatch _batch;

        [SetUp]
        public void SetUp()
        {
            _table = new ShipReservationTable();
            _batch = new ShipSpeedPlanBatch();
        }

        [TearDown]
        public void TearDown() => _batch.Dispose();

        [Test]
        public void FreeRoute_Equal() => AssertEqual(Request(Line(Vector3.zero, Vector3.forward * 600f)));

        [Test]
        public void CrossingShip_Equal()
        {
            _table.ReserveMoving(OTHER, Cruise(new Vector3(-200f, 0f, 200f), new Vector3(800f, 0f, 200f), SPEED),
                HALF_LENGTH, HALF_WIDTH, _layer);
            AssertEqual(Request(Line(Vector3.zero, Vector3.forward * 600f)));
        }

        [Test]
        public void StandingShipOnTheRoute_BothFail_Equal()
        {
            _table.ReserveStanding(OTHER, new ShipHullBox(new Vector2(0f, 300f), Vector2.right, HALF_LENGTH, HALF_WIDTH),
                _layer);
            AssertEqual(Request(Line(Vector3.zero, Vector3.forward * 600f)));
        }

        [Test]
        public void ArcRoute_CrossingShip_Equal()
        {
            var arc = new ShipRoute(new[]
            {
                ShipRoutePiece.Line(Vector3.zero, Vector3.forward * 100f),
                ShipRoutePiece.Arc(Vector3.forward * 100f, Vector3.forward, 300f, 1f / 250f),
                ShipRoutePiece.Line(new Vector3(160f, 0f, 340f), new Vector3(600f, 0f, 500f))
            });
            _table.ReserveMoving(OTHER, Cruise(new Vector3(300f, 0f, -100f), new Vector3(100f, 0f, 700f), 15f),
                HALF_LENGTH, HALF_WIDTH, _layer);
            AssertEqual(Request(arc));
        }

        // Started at full speed with an oncoming ship close ahead: the brake-to-the-level-below fallback runs.
        [Test]
        public void FullSpeedStart_OncomingClose_Equal()
        {
            _table.ReserveMoving(OTHER, Cruise(new Vector3(0f, 0f, 260f), new Vector3(0f, 0f, -400f), SPEED), HALF_LENGTH,
                HALF_WIDTH, _layer);
            AssertEqual(Request(Line(Vector3.zero, Vector3.forward * 600f), SPEED));
        }

        // Held ships stand only for ships flying along them; an aged ship plans through them; aged plans are
        // sampled from their age.
        [TestCase(false)]
        [TestCase(true)]
        public void HeldAndAgedReservations_Equal(bool ignoreHeld)
        {
            _table.ReserveStanding(OTHER, new ShipHullBox(new Vector2(0f, 350f), Vector2.up, HALF_LENGTH, HALF_WIDTH),
                _layer, isHeld: true);
            _table.ReserveMoving(3, Cruise(new Vector3(-300f, 0f, 150f), new Vector3(500f, 0f, 150f), SPEED),
                HALF_LENGTH, HALF_WIDTH, _layer, age: 4f);
            AssertEqual(Request(Line(Vector3.zero, Vector3.forward * 600f), 8f, ignoreHeld));
        }

        private void AssertEqual(ShipSpeedRequest request)
        {
            var planner = new ShipSpeedPlanner(_table);
            ShipSpeedProfile managed = planner.Plan(request);
            var managedBlockers = new List<Vector2Int>(_table.LastBlockers);
            _batch.Clear();
            _batch.Sync(_table);
            int index = _batch.Add(request);
            _batch.Run();
            ShipSpeedProfile burst = _batch.Profile(index);

            Assert.That(burst == null, Is.EqualTo(managed == null), "Both plan, or both find no safe timing.");
            Assert.That(_batch.SawTraffic(index), Is.EqualTo(planner.LastSawTraffic));
            Assert.That(_batch.Blockers(index), Is.EqualTo(managedBlockers));
            if (managed == null)
            {
                Assert.That(_batch.Failure(index), Is.EqualTo(planner.LastFailure));
                return;
            }
            Assert.That(_batch.Expansions(index), Is.EqualTo(planner.LastExpansions));
            Assert.That(burst.StartSpeed, Is.EqualTo(managed.StartSpeed));
            Assert.That(burst.PieceCount, Is.EqualTo(managed.PieceCount));
            for (int i = 0; i < managed.PieceCount; i++)
            {
                ShipSpeedProfilePiece expected = managed.GetPiece(i);
                ShipSpeedProfilePiece actual = burst.GetPiece(i);
                Assert.That(actual.StartTime, Is.EqualTo(expected.StartTime), $"Piece {i} start.");
                Assert.That(actual.Duration, Is.EqualTo(expected.Duration), $"Piece {i} duration.");
                Assert.That(actual.Acceleration, Is.EqualTo(expected.Acceleration), $"Piece {i} acceleration.");
                Assert.That(actual.StartDistance, Is.EqualTo(expected.StartDistance), $"Piece {i} distance.");
            }
        }

        private static ShipSpeedRequest Request(ShipRoute route, float startSpeed = 0f, bool ignoreHeld = false) =>
            new ShipSpeedRequest(OWN, new ShipHullBox(Vector2.zero, Vector2.up, HALF_LENGTH, HALF_WIDTH), route, 0f,
                startSpeed, SPEED, ACCELERATION, HALF_LENGTH, HALF_WIDTH, _layer, WINDOW, ignoreHeld,
                SPEED * 0.2f);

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
