using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>The fleet plan's saving target: kept across evaluations until cleared or timed out.</summary>
    [Category("EnemyAi")]
    public sealed class FleetPlanSavingTests
    {
        private static FleetPlanPick Pick(ShipType ship) =>
            new FleetPlanPick(FleetJob.CapitalCarrier, FleetJobGrade.Quality, UnitTypeId.Ship(ship), true);

        [Test]
        public void TrackedPick_IsKeptUntilTheTimeout()
        {
            var saving = new FleetPlanSaving();
            saving.Track(Pick(TestUnits.DH_OMNI), 10f);

            Assert.That(saving.TryGet(10f + FleetPlanSaving.TIMEOUT_SECONDS - 1f, out FleetPlanPick kept), Is.True);
            Assert.That(kept.Unit, Is.EqualTo(UnitTypeId.Ship(TestUnits.DH_OMNI)));
            Assert.That(saving.TryGet(10f + FleetPlanSaving.TIMEOUT_SECONDS, out _), Is.False);
            Assert.That(saving.TryGet(11f, out _), Is.False, "A timed-out pick does not come back.");
        }

        [Test]
        public void TrackingTheSameUnitAgain_KeepsTheClock()
        {
            var saving = new FleetPlanSaving();
            saving.Track(Pick(TestUnits.DH_OMNI), 0f);
            saving.Track(Pick(TestUnits.DH_OMNI), FleetPlanSaving.TIMEOUT_SECONDS - 1f);

            Assert.That(saving.TryGet(FleetPlanSaving.TIMEOUT_SECONDS, out _), Is.False);
        }

        [Test]
        public void AnotherUnit_RestartsTheClock_AndClearEndsTheSaving()
        {
            var saving = new FleetPlanSaving();
            saving.Track(Pick(TestUnits.DH_OMNI), 0f);
            saving.Track(Pick(TestUnits.PROVIDENCE), FleetPlanSaving.TIMEOUT_SECONDS - 1f);

            Assert.That(saving.TryGet(FleetPlanSaving.TIMEOUT_SECONDS, out FleetPlanPick kept), Is.True);
            Assert.That(kept.Unit, Is.EqualTo(UnitTypeId.Ship(TestUnits.PROVIDENCE)));
            saving.Clear();
            Assert.That(saving.TryGet(FleetPlanSaving.TIMEOUT_SECONDS, out _), Is.False);
        }

        // Battle 2026-12-05 23:03: a Xyston (25 slots) was dropped whenever the free room was short, and a fitting small
        // ship filled the cap again. A pick short of room is still saved for while it can fit at the cap.
        [TestCase(false, true, 25, 240, true, TestName = "ShortOfMoney_IsSavedFor")]
        [TestCase(true, false, 25, 240, true, TestName = "ShortOfRoom_IsSavedFor")]
        [TestCase(true, true, 25, 240, false, TestName = "AffordableAndFitting_IsBought")]
        [TestCase(false, false, 300, 240, false, TestName = "LargerThanTheCap_IsNeverSavedFor")]
        public void IsWaitedFor_SavesThroughMoneyAndRoomGaps(bool affordable, bool fits, int capacity, int limit,
            bool expected)
        {
            Assert.That(FleetPlanSaving.IsWaitedFor(affordable, fits, capacity, limit), Is.EqualTo(expected));
        }
    }
}
