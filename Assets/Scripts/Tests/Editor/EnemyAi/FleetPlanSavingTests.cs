using EmpireAtWar.Entities.EnemyFaction.Models.FleetPlan;
using EmpireAtWar.Entities.Units;
using EmpireAtWar.Models.Factions;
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
            saving.Track(Pick(ShipType.DHOmni), 10f);

            Assert.That(saving.TryGet(10f + FleetPlanSaving.TIMEOUT_SECONDS - 1f, out FleetPlanPick kept), Is.True);
            Assert.That(kept.Unit, Is.EqualTo(UnitTypeId.Ship(ShipType.DHOmni)));
            Assert.That(saving.TryGet(10f + FleetPlanSaving.TIMEOUT_SECONDS, out _), Is.False);
            Assert.That(saving.TryGet(11f, out _), Is.False, "A timed-out pick does not come back.");
        }

        [Test]
        public void TrackingTheSameUnitAgain_KeepsTheClock()
        {
            var saving = new FleetPlanSaving();
            saving.Track(Pick(ShipType.DHOmni), 0f);
            saving.Track(Pick(ShipType.DHOmni), FleetPlanSaving.TIMEOUT_SECONDS - 1f);

            Assert.That(saving.TryGet(FleetPlanSaving.TIMEOUT_SECONDS, out _), Is.False);
        }

        [Test]
        public void AnotherUnit_RestartsTheClock_AndClearEndsTheSaving()
        {
            var saving = new FleetPlanSaving();
            saving.Track(Pick(ShipType.DHOmni), 0f);
            saving.Track(Pick(ShipType.Providence), FleetPlanSaving.TIMEOUT_SECONDS - 1f);

            Assert.That(saving.TryGet(FleetPlanSaving.TIMEOUT_SECONDS, out FleetPlanPick kept), Is.True);
            Assert.That(kept.Unit, Is.EqualTo(UnitTypeId.Ship(ShipType.Providence)));
            saving.Clear();
            Assert.That(saving.TryGet(FleetPlanSaving.TIMEOUT_SECONDS, out _), Is.False);
        }
    }
}
