using System;
using EmpireAtWar.Battle.Navigation;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Movement
{
    [Category("Navigation")]
    public sealed class ShipDestinationRegistryTests
    {
        [Test]
        public void PendingFinalPosition_RetainsActiveFinalPosition()
        {
            ShipDestinationRegistry registry = new ShipDestinationRegistry();
            int firstShip = registry.Register(
                () => new FormationPoint(-50f, 0f),
                5f,
                () => ShipHullSpan.Unbounded,
                ShipHullSpan.Unbounded,
                new FormationPoint(0f, 0f));
            registry.ReservePendingFinalPosition(
                firstShip,
                new FormationPoint(20f, 0f));

            Assert.That(
                registry.HasClearance(new FormationPoint(0f, 0f), 5f),
                Is.False);
            Assert.That(
                registry.HasClearance(new FormationPoint(20f, 0f), 5f),
                Is.False);
        }

        [Test]
        public void Stop_ReplacesFinalReservationWithCurrentPosition()
        {
            FormationPoint currentPosition = new FormationPoint(5f, 0f);
            ShipDestinationRegistry registry = new ShipDestinationRegistry();
            int ship = registry.Register(
                () => currentPosition,
                5f,
                () => ShipHullSpan.Unbounded,
                ShipHullSpan.Unbounded,
                new FormationPoint(40f, 0f));

            registry.Stop(ship);

            Assert.That(
                registry.HasClearance(new FormationPoint(40f, 0f), 5f),
                Is.True);
            Assert.That(
                registry.HasClearance(currentPosition, 5f),
                Is.False);
        }


        [Test]
        public void StopClearance_OfTwoShipsFlyingTogether_OnlyTheLaterOneIsRefused()
        {
            FormationPoint firstPosition = new FormationPoint(0f, 0f);
            FormationPoint secondPosition = new FormationPoint(4f, 0f);
            ShipDestinationRegistry registry = new ShipDestinationRegistry();
            int first = registry.Register(() => firstPosition, 5f, () => ShipHullSpan.Unbounded,
                ShipHullSpan.Unbounded, new FormationPoint(200f, 0f));
            int second = registry.Register(() => secondPosition, 5f, () => ShipHullSpan.Unbounded,
                ShipHullSpan.Unbounded, new FormationPoint(200f, 40f));

            Assert.That(registry.HasStopClearance(first, firstPosition, 5f), Is.True);
            Assert.That(registry.HasStopClearance(second, secondPosition, 5f), Is.False);

            registry.Stop(first);
            Assert.That(registry.HasStopClearance(second, secondPosition, 5f), Is.False,
                "The first ship now stands there.");

            secondPosition = new FormationPoint(20f, 0f);
            Assert.That(registry.HasStopClearance(second, secondPosition, 5f), Is.True);
        }

        // A ship with a slot elsewhere is leaving: another ship may take the spot it flies from (capitals ordered onto
        // each other's start stopped two radii short). Its slot still blocks; a standing ship blocks where it stands.
        [Test]
        public void OwnSlotClearance_LeavingShipsSpotIsClear_ItsSlotAndStandingShipsAreNot()
        {
            var leavingAt = new FormationPoint(0f, 0f);
            var standingAt = new FormationPoint(100f, 0f);
            var slot = new FormationPoint(200f, 0f);
            ShipDestinationRegistry registry = new ShipDestinationRegistry();
            registry.Register(() => leavingAt, 5f, () => ShipHullSpan.Unbounded, ShipHullSpan.Unbounded, slot);
            registry.Register(() => standingAt, 5f, () => ShipHullSpan.Unbounded, ShipHullSpan.Unbounded, standingAt);
            int ship = registry.Register(() => new FormationPoint(-300f, 0f), 5f, () => ShipHullSpan.Unbounded,
                ShipHullSpan.Unbounded, new FormationPoint(-300f, 0f));

            Assert.That(registry.HasClearance(ship, leavingAt, 5f), Is.True);
            Assert.That(registry.HasClearance(ship, slot, 5f), Is.False);
            Assert.That(registry.HasClearance(ship, standingAt, 5f), Is.False);
            Assert.That(registry.HasClearance(leavingAt, 5f), Is.False, "Any-ship clearance still counts every hull.");
            registry.BeginSpatialQueries();
            try
            {
                Assert.That(registry.HasClearance(ship, leavingAt, 5f), Is.True, "Spatial index.");
                Assert.That(registry.HasClearance(ship, standingAt, 5f), Is.False, "Spatial index.");
                Assert.That(registry.HasClearance(leavingAt, 5f), Is.False, "Spatial index.");
            }
            finally
            {
                registry.EndSpatialQueries();
            }
            Assert.DoesNotThrow(() => registry.CommitActiveFinalPosition(ship, leavingAt));
        }

        // Ships ordered on one frame are planned in turn: a standing ship whose order waits in the queue leaves its spot.
        // Once its order commits a slot, only that slot blocks; once stopped, it blocks where it stands again.
        [Test]
        public void OwnSlotClearance_StandingShipWithQueuedOrder_ItsSpotIsClearUntilPlanned()
        {
            var standingAt = new FormationPoint(0f, 0f);
            ShipDestinationRegistry registry = new ShipDestinationRegistry();
            int standing = registry.Register(() => standingAt, 5f, () => ShipHullSpan.Unbounded,
                ShipHullSpan.Unbounded, standingAt);
            int ship = registry.Register(() => new FormationPoint(-300f, 0f), 5f, () => ShipHullSpan.Unbounded,
                ShipHullSpan.Unbounded, new FormationPoint(-300f, 0f));
            Assert.That(registry.HasClearance(ship, standingAt, 5f), Is.False);

            registry.NoteQueuedOrder(standing);
            Assert.That(registry.HasClearance(ship, standingAt, 5f), Is.True);
            Assert.That(registry.HasClearance(standingAt, 5f), Is.False, "Any-ship clearance still counts every hull.");
            registry.BeginSpatialQueries();
            try
            {
                Assert.That(registry.HasClearance(ship, standingAt, 5f), Is.True, "Spatial index.");
            }
            finally
            {
                registry.EndSpatialQueries();
            }

            registry.Stop(standing);
            Assert.That(registry.HasClearance(ship, standingAt, 5f), Is.False);
        }

        [Test]
        public void StopClearance_StandingHullAndReservedSlot_BlockAnEarlierShipToo()
        {
            FormationPoint flyingPosition = new FormationPoint(0f, 0f);
            FormationPoint standingPosition = new FormationPoint(4f, 0f);
            ShipDestinationRegistry registry = new ShipDestinationRegistry();
            int flying = registry.Register(() => flyingPosition, 5f, () => ShipHullSpan.Unbounded,
                ShipHullSpan.Unbounded, new FormationPoint(200f, 0f));
            registry.Register(() => standingPosition, 5f, () => ShipHullSpan.Unbounded, ShipHullSpan.Unbounded,
                standingPosition);
            registry.Register(() => new FormationPoint(-300f, 0f), 5f, () => ShipHullSpan.Unbounded,
                ShipHullSpan.Unbounded, new FormationPoint(60f, 0f));

            Assert.That(registry.HasStopClearance(flying, flyingPosition, 5f), Is.False,
                "A later ship that stands still blocks.");
            Assert.That(registry.HasStopClearance(flying, new FormationPoint(58f, 0f), 5f), Is.False,
                "A later ship's reserved slot blocks.");
            Assert.That(registry.HasStopClearance(flying, new FormationPoint(30f, 0f), 5f), Is.True);
        }

        // Plan Ship_Overlap_Fix_Plan M3: the navigation circle of a wide hull is smaller than its half-diagonal.
        [Test]
        public void StopClearance_WideHullsWhoseCirclesAreClear_IsRefusedWhileTheirBoxesOverlap()
        {
            var registry = new ShipDestinationRegistry();
            var corner = new FormationPoint(170f, 170f);
            RegisterHull(registry, new FormationPoint(0f, 0f), Vector2.up, 100f, 100f, 100f);
            int asking = RegisterHull(registry, corner, Vector2.up, 100f, 100f, 100f);

            Assert.That(FormationLayout.HasClearance(corner, 100f, new FormationPoint(0f, 0f), 100f), Is.True);
            Assert.That(registry.HasStopClearance(asking, corner, 100f), Is.False);
            Assert.That(registry.HasStopClearance(asking, new FormationPoint(230f, 170f), 100f), Is.True);
        }

        [Test]
        public void StopClearance_LongThinHullBesideAHull_IsAllowedWhereItsCircleWasRefused()
        {
            var registry = new ShipDestinationRegistry();
            var beside = new FormationPoint(80f, 0f);
            RegisterHull(registry, new FormationPoint(0f, 0f), Vector2.up, 100f, 20f, 105f);
            Vector2 heading = Vector2.up;
            int asking = registry.Register(() => beside, 105f, () => ShipHullSpan.Unbounded, ShipHullSpan.Unbounded,
                beside, 100f, 20f, () => heading);

            Assert.That(FormationLayout.HasClearance(beside, 105f, new FormationPoint(0f, 0f), 105f), Is.False);
            Assert.That(registry.HasStopClearance(asking, beside, 105f), Is.True);
            Assert.That(registry.HasStopClearance(asking, new FormationPoint(41f, 0f), 105f), Is.False,
                "Free of the hull, but without room for a small turn.");

            heading = Vector2.right;
            Assert.That(registry.HasStopClearance(asking, beside, 105f), Is.False, "Its bow points into the hull.");
        }

        [Test]
        public void StopClearance_OnAnotherShipsSlot_CountsItsHullAtTheArrivalHeading()
        {
            var registry = new ShipDestinationRegistry();
            var slot = new FormationPoint(0f, 0f);
            var beside = new FormationPoint(80f, 0f);
            int asking = RegisterHull(registry, new FormationPoint(-900f, 0f), Vector2.up, 100f, 20f, 105f);
            int flying = RegisterHull(registry, new FormationPoint(0f, -900f), Vector2.right, 100f, 20f, 105f);

            registry.CommitActiveFinalPosition(flying, slot, arrivalHeading: Vector2.up);
            Assert.That(registry.HasStopClearance(asking, new FormationPoint(30f, 0f), 105f), Is.False);
            Assert.That(registry.HasStopClearance(asking, beside, 105f), Is.True);

            registry.CommitActiveFinalPosition(flying, slot, arrivalHeading: Vector2.right);
            Assert.That(registry.HasStopClearance(asking, beside, 105f), Is.False, "It arrives across the spot.");

            registry.CommitActiveFinalPosition(flying, slot);
            Assert.That(registry.HasStopClearance(asking, beside, 105f), Is.False,
                "Unknown arrival heading: the circle around the hull blocks.");

            registry.CommitActiveFinalPosition(flying, new FormationPoint(900f, 900f), arrivalHeading: Vector2.up);
            registry.ReservePendingFinalPosition(flying, slot);
            Assert.That(registry.HasStopClearance(asking, beside, 105f), Is.False,
                "A pending slot blocks with the circle around the hull.");
        }

        [Test]
        public void StopClearance_ShipTurnedOnItsSlot_CountsItsHullWhereItPointsNow()
        {
            var registry = new ShipDestinationRegistry();
            var slot = new FormationPoint(0f, 0f);
            Vector2 heading = Vector2.up;
            int standing = registry.Register(() => slot, 105f, () => ShipHullSpan.Unbounded, ShipHullSpan.Unbounded,
                slot, 100f, 20f, () => heading);
            registry.CommitActiveFinalPosition(standing, slot, arrivalHeading: Vector2.up);
            int asking = RegisterHull(registry, new FormationPoint(-900f, 0f), Vector2.up, 100f, 20f, 105f);

            Assert.That(registry.HasStopClearance(asking, new FormationPoint(80f, 0f), 105f), Is.True);

            heading = Vector2.right;
            Assert.That(registry.HasStopClearance(asking, new FormationPoint(80f, 0f), 105f), Is.False);
            Assert.That(registry.HasStopClearance(asking, new FormationPoint(0f, 140f), 105f), Is.True,
                "The arrival heading no longer counts.");
        }

        [Test]
        public void StopClearance_OfTwoHullsFlyingSideBySide_OnlyTheLaterOneIsRefused()
        {
            var registry = new ShipDestinationRegistry();
            var firstAt = new FormationPoint(0f, 0f);
            var secondAt = new FormationPoint(30f, 0f);
            int first = RegisterHull(registry, firstAt, Vector2.up, 100f, 20f, 105f);
            int second = RegisterHull(registry, secondAt, Vector2.up, 100f, 20f, 105f);
            registry.CommitActiveFinalPosition(first, new FormationPoint(0f, 900f), arrivalHeading: Vector2.up);
            registry.CommitActiveFinalPosition(second, new FormationPoint(300f, 900f), arrivalHeading: Vector2.up);

            Assert.That(registry.HasStopClearance(first, firstAt, 105f), Is.True);
            Assert.That(registry.HasStopClearance(second, secondAt, 105f), Is.False);
        }

        [Test]
        public void StopClearance_AgentWithoutAHullBox_KeepsItsNavigationCircle()
        {
            var registry = new ShipDestinationRegistry();
            RegisterHull(registry, new FormationPoint(0f, 0f), Vector2.up, 100f, 20f, 105f);
            int circle = registry.Register(() => new FormationPoint(-900f, 0f), 50f, () => ShipHullSpan.Unbounded,
                ShipHullSpan.Unbounded, new FormationPoint(-900f, 0f));
            int asking = RegisterHull(registry, new FormationPoint(900f, 0f), Vector2.up, 100f, 20f, 105f);

            Assert.That(registry.HasStopClearance(circle, new FormationPoint(65f, 0f), 50f), Is.False);
            Assert.That(registry.HasStopClearance(circle, new FormationPoint(75f, 0f), 50f), Is.True,
                "Its circle against the hull box.");
            Assert.That(registry.HasStopClearance(asking, new FormationPoint(-825f, 0f), 105f), Is.False);
            Assert.That(registry.HasStopClearance(asking, new FormationPoint(-815f, 0f), 105f), Is.True);
        }

        [Test]
        public void StopClearance_HullLiftedClear_DoesNotBlockUnderIt()
        {
            var registry = new ShipDestinationRegistry();
            var baseSpan = new ShipHullSpan(-10f, 10f);
            var liftedAt = new FormationPoint(0f, 0f);
            int lifted = registry.Register(() => liftedAt, 105f, () => new ShipHullSpan(100f, 120f), baseSpan,
                new FormationPoint(900f, 0f), 100f, 20f, () => Vector2.up);
            int asking = registry.Register(() => new FormationPoint(-900f, 0f), 105f, () => baseSpan, baseSpan,
                new FormationPoint(-900f, 0f), 100f, 20f, () => Vector2.up);

            Assert.That(registry.HasStopClearance(asking, liftedAt, 105f), Is.True);

            registry.CommitActiveFinalPosition(lifted, liftedAt, requireClearance: false, Vector2.up);
            Assert.That(registry.HasStopClearance(asking, liftedAt, 105f), Is.False, "Its slot is at base height.");
        }

        // A hull standing at the position until it commits a slot elsewhere.
        private static int RegisterHull(ShipDestinationRegistry registry, FormationPoint position, Vector2 heading,
            float halfLength, float halfWidth, float navigationRadius) =>
            registry.Register(() => position, navigationRadius, () => ShipHullSpan.Unbounded, ShipHullSpan.Unbounded,
                position, halfLength, halfWidth, () => heading);

        [Test]
        public void CancelPendingFinalPosition_PreservesActiveFinalPosition()
        {
            ShipDestinationRegistry registry = new ShipDestinationRegistry();
            int ship = registry.Register(
                () => new FormationPoint(-50f, 0f),
                5f,
                () => ShipHullSpan.Unbounded,
                ShipHullSpan.Unbounded,
                new FormationPoint(0f, 0f));
            registry.ReservePendingFinalPosition(
                ship,
                new FormationPoint(20f, 0f));

            registry.CancelPendingFinalPosition(ship);

            Assert.That(
                registry.HasClearance(new FormationPoint(0f, 0f), 5f),
                Is.False);
            Assert.That(
                registry.HasClearance(new FormationPoint(20f, 0f), 5f),
                Is.True);
        }

        [Test]
        public void Register_AllowsSpawnOverlappingNavigationRadius()
        {
            ShipDestinationRegistry registry = new ShipDestinationRegistry();
            registry.Register(
                () => new FormationPoint(-50f, 0f),
                5f,
                () => ShipHullSpan.Unbounded,
                ShipHullSpan.Unbounded,
                new FormationPoint(0f, 0f));

            Assert.DoesNotThrow(() => registry.Register(
                () => new FormationPoint(50f, 0f),
                5f,
                () => ShipHullSpan.Unbounded,
                ShipHullSpan.Unbounded,
                new FormationPoint(0f, 0f)));
        }

        [Test]
        public void Register_AllowsShipWhoseHullPassesOverOccupiedPosition()
        {
            ShipDestinationRegistry registry = new ShipDestinationRegistry();
            registry.Register(
                () => new FormationPoint(-50f, 0f),
                5f,
                () => new ShipHullSpan(-20f, -10f),
                new ShipHullSpan(-20f, -10f),
                new FormationPoint(0f, 0f));

            Assert.DoesNotThrow(() => registry.Register(
                () => new FormationPoint(50f, 0f),
                5f,
                () => new ShipHullSpan(-5f, 5f),
                new ShipHullSpan(-5f, 5f),
                new FormationPoint(0f, 0f)));
        }

        [Test]
        public void SpatialQueries_ReadCurrentPositionsOnceAndRestoreLiveQueriesAfterScope()
        {
            var registry = new ShipDestinationRegistry();
            var position = new FormationPoint(0f, 0f);
            int reads = 0;
            registry.Register(() => { reads++; return position; }, 2f,
                () => ShipHullSpan.Unbounded, ShipHullSpan.Unbounded, new FormationPoint(-100f, 0f));
            reads = 0;

            registry.BeginSpatialQueries();
            try
            {
                Assert.That(registry.HasClearance(position, 2f), Is.False);
                Assert.That(registry.HasClearance(new FormationPoint(20f, 0f), 2f), Is.True);
                Assert.That(reads, Is.EqualTo(1), "Candidate checks must reuse one occupancy snapshot.");
            }
            finally
            {
                registry.EndSpatialQueries();
            }

            position = new FormationPoint(20f, 0f);
            Assert.That(registry.HasClearance(position, 2f), Is.False);
            Assert.That(registry.HasClearance(new FormationPoint(0f, 0f), 2f), Is.True);
        }

        [Test]
        public void SpatialQueries_TrackReservationAndRegistrationMutations()
        {
            var registry = new ShipDestinationRegistry();
            int ship = registry.Register(() => new FormationPoint(-100f, 0f), 2f,
                () => ShipHullSpan.Unbounded, ShipHullSpan.Unbounded, new FormationPoint(0f, 0f));
            registry.ReservePendingFinalPosition(ship, new FormationPoint(20f, 0f));
            registry.BeginSpatialQueries();
            try
            {
                Assert.That(registry.HasClearance(new FormationPoint(0f, 0f), 2f), Is.False);
                Assert.That(registry.HasClearance(new FormationPoint(20f, 0f), 2f), Is.False);
                registry.CommitActiveFinalPosition(ship, new FormationPoint(40f, 0f));
                Assert.That(registry.HasClearance(new FormationPoint(0f, 0f), 2f), Is.True);
                Assert.That(registry.HasClearance(new FormationPoint(20f, 0f), 2f), Is.True);
                Assert.That(registry.HasClearance(new FormationPoint(40f, 0f), 2f), Is.False);
                registry.ReservePendingFinalPosition(ship, new FormationPoint(60f, 0f));
                Assert.That(registry.HasClearance(new FormationPoint(60f, 0f), 2f), Is.False);
                registry.CancelPendingFinalPosition(ship);
                Assert.That(registry.HasClearance(new FormationPoint(60f, 0f), 2f), Is.True);
                registry.Stop(ship);
                Assert.That(registry.HasClearance(new FormationPoint(40f, 0f), 2f), Is.True);
                Assert.That(registry.HasClearance(new FormationPoint(-100f, 0f), 2f), Is.False);
                registry.Unregister(ship);
                Assert.That(registry.HasClearance(new FormationPoint(-100f, 0f), 2f), Is.True);
                registry.Register(() => new FormationPoint(100f, 0f), 2f,
                    () => ShipHullSpan.Unbounded, ShipHullSpan.Unbounded, new FormationPoint(100f, 0f));
                Assert.That(registry.HasClearance(new FormationPoint(100f, 0f), 2f), Is.False);
            }
            finally
            {
                registry.EndSpatialQueries();
            }
        }

        [Test]
        public void SpatialQueries_IncludeLargeRadiiAndRespectHullHeightAndSelfExclusion()
        {
            var registry = new ShipDestinationRegistry();
            int large = registry.Register(() => new FormationPoint(-199f, 0f), 100f,
                () => new ShipHullSpan(-5f, 5f), new ShipHullSpan(-5f, 5f), new FormationPoint(-199f, 0f));
            int high = registry.Register(() => new FormationPoint(500f, 0f), 1f,
                () => new ShipHullSpan(10f, 20f), new ShipHullSpan(10f, 20f), new FormationPoint(500f, 0f));
            registry.BeginSpatialQueries();
            try
            {
                Assert.That(registry.HasClearance(new FormationPoint(-98f, 0f), 2f), Is.False);
                Assert.That(registry.HasClearance(new FormationPoint(0f, 0f), 110f), Is.False,
                    "A query radius larger than the largest indexed hull must expand cell coverage.");
                Assert.That(registry.HasClearance(high, new FormationPoint(-199f, 0f), 1f), Is.True);
                Assert.That(registry.HasClearance(large, new FormationPoint(-199f, 0f), 100f), Is.True);
            }
            finally
            {
                registry.EndSpatialQueries();
            }
        }

        [Test]
        public void SpatialQueries_DenseBucketSaturationIsConservativelyBlocked()
        {
            var registry = new ShipDestinationRegistry();
            for (int i = 0; i < 130; i++)
                registry.Register(() => new FormationPoint(0f, 0f), 1f,
                    () => new ShipHullSpan(-10f, -5f), new ShipHullSpan(-10f, -5f), new FormationPoint(0f, 0f));
            int high = registry.Register(() => new FormationPoint(100f, 0f), 1f,
                () => new ShipHullSpan(5f, 10f), new ShipHullSpan(5f, 10f), new FormationPoint(100f, 0f));
            registry.BeginSpatialQueries();
            try
            {
                Assert.That(registry.HasClearance(high, new FormationPoint(0f, 0f), 1f), Is.False);
                Assert.That(registry.SpatialQuerySaturations, Is.EqualTo(1));
            }
            finally
            {
                registry.EndSpatialQueries();
            }
            Assert.That(registry.HasClearance(high, new FormationPoint(0f, 0f), 1f), Is.True,
                "Ordinary clearance queries retain their uncapped live semantics.");
        }

        [Test]
        public void ReservationVersion_ChangesOnlyWithReservationMutationsAndNeverReadsPositions()
        {
            var registry = new ShipDestinationRegistry();
            var position = new FormationPoint(0f, 0f);
            int reads = 0;
            int ship = registry.Register(() => { reads++; return position; }, 2f,
                () => ShipHullSpan.Unbounded, ShipHullSpan.Unbounded, position);
            int registeredVersion = registry.ReservationVersion;
            reads = 0;
            position = new FormationPoint(10f, 0f);

            Assert.That(registry.ReservationVersion, Is.EqualTo(registeredVersion));
            Assert.That(reads, Is.Zero);
            registry.CommitActiveFinalPosition(ship, new FormationPoint(0f, 0f));
            registry.CancelPendingFinalPosition(ship);
            Assert.That(registry.ReservationVersion, Is.EqualTo(registeredVersion));

            registry.ReservePendingFinalPosition(ship, new FormationPoint(20f, 0f));
            Assert.That(registry.ReservationVersion, Is.EqualTo(registeredVersion + 1));
            registry.ReservePendingFinalPosition(ship, new FormationPoint(20f, 0f));
            Assert.That(registry.ReservationVersion, Is.EqualTo(registeredVersion + 1));
            registry.CancelPendingFinalPosition(ship);
            registry.CommitActiveFinalPosition(ship, new FormationPoint(30f, 0f));
            registry.Stop(ship);
            Assert.That(registry.ReservationVersion, Is.EqualTo(registeredVersion + 4));
            registry.Stop(ship);
            Assert.That(registry.ReservationVersion, Is.EqualTo(registeredVersion + 4));
            registry.Unregister(ship);
            Assert.That(registry.ReservationVersion, Is.EqualTo(registeredVersion + 5));
        }

        // Plan Ship_Height_Separation HS2: the hull where it is now counts at its live span; its slots at base height.
        [Test]
        public void StopClearance_FlyingHullLiftedClear_DoesNotBlockUnderIt_ButItsSlotStillBlocksAtBaseHeight()
        {
            var baseSpan = new ShipHullSpan(-10f, 10f);
            ShipHullSpan flyingSpan = new ShipHullSpan(100f, 120f);
            var flyingAt = new FormationPoint(0f, 0f);
            var flyingSlot = new FormationPoint(200f, 0f);
            var registry = new ShipDestinationRegistry();
            registry.Register(() => flyingAt, 5f, () => flyingSpan, baseSpan, flyingSlot);
            int asking = registry.Register(() => new FormationPoint(-300f, 0f), 5f, () => baseSpan, baseSpan,
                new FormationPoint(-300f, 0f));

            Assert.That(registry.HasStopClearance(asking, new FormationPoint(2f, 0f), 5f), Is.True,
                "The flying hull is lifted clear above.");
            Assert.That(registry.HasStopClearance(asking, new FormationPoint(198f, 0f), 5f), Is.False,
                "Its slot blocks at base height.");
            Assert.That(registry.HasClearance(asking, flyingSlot, 5f), Is.False);
            registry.BeginSpatialQueries();
            try
            {
                Assert.That(registry.HasClearance(asking, flyingSlot, 5f), Is.False, "Spatial index.");
            }
            finally
            {
                registry.EndSpatialQueries();
            }

            flyingSpan = new ShipHullSpan(-5f, 15f);
            Assert.That(registry.HasStopClearance(asking, new FormationPoint(2f, 0f), 5f), Is.False,
                "The flying hull overlaps the asking ship's height again.");
        }

        // A span that contains the other overlaps it (rule 19 of the old height plan).
        [Test]
        public void OwnSlotClearance_SlotWhoseSpanContainsTheAskingSpan_Blocks()
        {
            var slot = new FormationPoint(0f, 0f);
            var registry = new ShipDestinationRegistry();
            registry.Register(() => slot, 5f, () => new ShipHullSpan(-50f, 50f), new ShipHullSpan(-50f, 50f), slot);
            int asking = registry.Register(() => new FormationPoint(-300f, 0f), 5f, () => new ShipHullSpan(-5f, 5f),
                new ShipHullSpan(-5f, 5f), new FormationPoint(-300f, 0f));

            Assert.That(registry.HasClearance(asking, slot, 5f), Is.False);
            registry.BeginSpatialQueries();
            try
            {
                Assert.That(registry.HasClearance(asking, slot, 5f), Is.False, "Spatial index.");
            }
            finally
            {
                registry.EndSpatialQueries();
            }
        }
    }
}
