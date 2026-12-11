using EmpireAtWar.Battle.EnemyAi;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    [TestFixture, Category("EnemyAi")]
    public sealed class EnemyStationPressureTrackerTests
    {
        [Test]
        public void DamageWithoutVisibleAttackerLatchesAndReleasesAfterQuietPeriod()
        {
            var tracker = new EnemyStationPressureTracker();
            tracker.Update(1, 1000f, 1000f, 0f);
            tracker.Update(1, 996f, 1000f, 1f);
            Assert.That(tracker.HasPressure, Is.False);
            tracker.Update(1, 994f, 1000f, 4f);
            Assert.That(tracker.HasPressure, Is.True);
            tracker.Update(1, 993f, 1000f, 20f);
            tracker.Update(1, 993f, 1000f, 33f);
            Assert.That(tracker.HasPressure, Is.True);
            tracker.Update(1, 993f, 1000f, 34f);
            Assert.That(tracker.HasPressure, Is.False);
        }

        [Test]
        public void IsolatedLargeHitDoesNotRecallFleet()
        {
            var tracker = new EnemyStationPressureTracker();
            tracker.Update(1, 1000f, 1000f, 0f);
            tracker.Update(1, 400f, 1000f, 1f);
            tracker.Update(1, 400f, 1000f, 4f);
            Assert.That(tracker.HasPressure, Is.False);
            Assert.That(tracker.IsStationCritical, Is.False);
        }

        [Test]
        public void BurstAndRepeatedGroupObservationsDoNotCountAsSustainedDamage()
        {
            var tracker = new EnemyStationPressureTracker();
            tracker.Update(1, 1000f, 1000f, 0f);
            tracker.Update(1, 990f, 1000f, 1f);
            tracker.Update(1, 990f, 1000f, 1f);
            tracker.Update(1, 980f, 1000f, 2f);
            tracker.Update(1, 980f, 1000f, 4f);
            Assert.That(tracker.HasPressure, Is.False);
        }

        [Test]
        public void SustainedDamageRefreshesPressureUntilThirtySecondsAfterLastQualifyingLoss()
        {
            var tracker = new EnemyStationPressureTracker();
            tracker.Update(1, 1000f, 1000f, 0f, 2);
            tracker.Update(1, 996f, 1000f, 27f);
            tracker.Update(1, 992f, 1000f, 30f);
            Assert.That(tracker.HasPressure, Is.True);
            tracker.Update(1, 992f, 1000f, 59f);
            Assert.That(tracker.HasPressure, Is.True);
            tracker.Update(1, 992f, 1000f, 60f);
            Assert.That(tracker.HasPressure, Is.False);
        }

        [Test]
        public void RepeatedGroupObservationAtSameTimePreservesLossRateAndBearing()
        {
            var tracker = new EnemyStationPressureTracker();
            tracker.Update(1, 1000f, 1000f, 0f);
            tracker.Update(1, 900f, 1000f, 1f, 2);
            tracker.ObserveThreatPosition(100f, 0f, 300f);
            float timeToLoss = tracker.EstimatedTimeToLossSeconds;
            tracker.Update(1, 900f, 1000f, 1f);
            Assert.That(tracker.HasPressure, Is.True);
            Assert.That(tracker.HasThreatPosition, Is.True);
            Assert.That(tracker.EstimatedTimeToLossSeconds, Is.EqualTo(timeToLoss));
            Assert.That(tracker.IsStationCritical, Is.True);
        }

        [Test]
        public void StrippedShieldsWithLongTimeToLoss_AreNotCritical()
        {
            // Durability far below half, losing slowly: a siege, not a station about to fall (W36).
            var tracker = new EnemyStationPressureTracker();
            tracker.Update(1, 300f, 1000f, 0f, 2);
            tracker.Update(1, 299f, 1000f, 1f, 2);
            Assert.That(tracker.HasPressure, Is.True);
            Assert.That(tracker.DurabilityFraction, Is.LessThan(0.5f));
            Assert.That(tracker.IsStationCritical, Is.False);
        }

        [Test]
        public void Critical_FollowsTheDefenderArrivalTime()
        {
            var tracker = new EnemyStationPressureTracker();
            tracker.Update(1, 1000f, 1000f, 0f, 2);
            tracker.Update(1, 900f, 1000f, 1f, 2);
            float timeToLoss = tracker.EstimatedTimeToLossSeconds;

            tracker.DefenderArrivalSeconds = timeToLoss;
            Assert.That(tracker.IsStationCritical, Is.True, "Falls before twice the defender's arrival.");
            Assert.That(tracker.CriticalCause, Is.EqualTo("arrival"));

            tracker.DefenderArrivalSeconds = timeToLoss * 0.25f;
            Assert.That(tracker.IsStationCritical, Is.False, "A defender arrives well before the loss.");
            Assert.That(tracker.CriticalCause, Is.EqualTo("none"));
        }

        // D6 (user 2026-12-09): battle 20261208_162443, a station 103–376 s from loss read as critical because the
        // arrival time included the AI's own build queue.
        [TestCase(100f, 150f, true)]
        [TestCase(250f, 150f, false)]
        public void Critical_IsCappedAtTheCriticalMaximum(float timeToLoss, float arrival, bool critical)
        {
            EnemyStationPressureTracker tracker = Losing(timeToLoss);

            tracker.DefenderArrivalSeconds = arrival;

            Assert.That(tracker.CriticalTimeToLossSeconds,
                Is.EqualTo(EnemyStationPressureTracker.CRITICAL_MAX_SECONDS), "Twice the arrival is past the cap.");
            Assert.That(tracker.IsStationCritical, Is.EqualTo(critical));
        }

        [Test]
        public void Critical_WithoutAKnownDefenderKeepsTheFallback()
        {
            EnemyStationPressureTracker soon = Losing(100f);
            EnemyStationPressureTracker later = Losing(150f);

            Assert.That(soon.IsStationCritical, Is.True);
            Assert.That(soon.CriticalCause, Is.EqualTo("fallback"));
            Assert.That(later.CriticalTimeToLossSeconds, Is.LessThan(EnemyStationPressureTracker.CRITICAL_MAX_SECONDS));
            Assert.That(later.IsStationCritical, Is.False, "The fallback stays below the cap.");
        }

        [Test]
        public void NewStationClearsPriorDamageAndKnownThreat()
        {
            var tracker = new EnemyStationPressureTracker();
            tracker.Update(1, 100f, 1000f, 0f, 2);
            tracker.ObserveThreatPosition(100f, 0f, 300f);
            tracker.Update(3, 1000f, 1000f, 1f);
            Assert.That(tracker.HasPressure, Is.False);
            Assert.That(tracker.HasThreatPosition, Is.False);
            Assert.That(tracker.EstimatedTimeToLossSeconds, Is.EqualTo(float.PositiveInfinity));
        }

        [Test]
        public void SmallLossesOutsideDamageWindowDoNotAccumulateIntoSiege()
        {
            var tracker = new EnemyStationPressureTracker();
            tracker.Update(1, 1000f, 1000f, 0f);
            tracker.Update(1, 997f, 1000f, 1f);
            tracker.Update(1, 994f, 1000f, 7f);
            Assert.That(tracker.HasPressure, Is.False);
        }

        // J1 (battle 20261211_095512): the fleet sat at home ~20 min at a defense advantage of 6.24; the defense holds
        // once the advantage stays at the hold line for a minute.
        [Test]
        public void DefenseHolds_ArmsOnlyAfterTheHoldTimeAtTheHoldAdvantage()
        {
            EnemyStationPressureTracker tracker = Besieged(0f);
            tracker.DefenseAdvantage = EnemyStationPressureTracker.DEFENSE_HOLDS_ADVANTAGE;
            tracker.NoteDefense(0f);
            Pressure(tracker, EnemyStationPressureTracker.DEFENSE_HOLDS_SECONDS - 1f);
            tracker.NoteDefense(EnemyStationPressureTracker.DEFENSE_HOLDS_SECONDS - 1f);
            Assert.That(tracker.DefenseHolds, Is.False, "Not yet a full minute at the hold advantage.");

            Pressure(tracker, EnemyStationPressureTracker.DEFENSE_HOLDS_SECONDS);
            tracker.NoteDefense(EnemyStationPressureTracker.DEFENSE_HOLDS_SECONDS);
            Assert.That(tracker.DefenseHolds, Is.True);
        }

        [Test]
        public void DefenseHolds_ADipBelowTheHoldAdvantageRestartsTheHoldTime()
        {
            EnemyStationPressureTracker tracker = Besieged(0f);
            tracker.DefenseAdvantage = 6f;
            tracker.NoteDefense(0f);
            Pressure(tracker, 30f);
            tracker.DefenseAdvantage = EnemyStationPressureTracker.DEFENSE_HOLDS_ADVANTAGE - 0.1f;
            tracker.NoteDefense(30f);
            tracker.DefenseAdvantage = 6f;
            Pressure(tracker, 31f);
            tracker.NoteDefense(31f);
            Pressure(tracker, 61f);
            tracker.NoteDefense(61f);

            Assert.That(tracker.DefenseHolds, Is.False, "The minute counts from the dip, not from the first sample.");
            Pressure(tracker, 31f + EnemyStationPressureTracker.DEFENSE_HOLDS_SECONDS);
            tracker.NoteDefense(31f + EnemyStationPressureTracker.DEFENSE_HOLDS_SECONDS);
            Assert.That(tracker.DefenseHolds, Is.True);
        }

        [Test]
        public void DefenseHolds_EndsBelowTheBreakAdvantageAndRearmsOnlyAfterAnotherHoldTime()
        {
            EnemyStationPressureTracker tracker = Holding(out float now);
            tracker.DefenseAdvantage = (EnemyStationPressureTracker.DEFENSE_BREAKS_ADVANTAGE +
                EnemyStationPressureTracker.DEFENSE_HOLDS_ADVANTAGE) * 0.5f;
            Pressure(tracker, ++now);
            tracker.NoteDefense(now);
            Assert.That(tracker.DefenseHolds, Is.True, "Between the break and the hold advantage the defense still holds.");

            tracker.DefenseAdvantage = EnemyStationPressureTracker.DEFENSE_BREAKS_ADVANTAGE - 0.1f;
            Pressure(tracker, ++now);
            tracker.NoteDefense(now);
            Assert.That(tracker.DefenseHolds, Is.False);

            float rearm = ++now;
            tracker.DefenseAdvantage = 6f;
            Pressure(tracker, rearm);
            tracker.NoteDefense(rearm);
            Pressure(tracker, rearm + EnemyStationPressureTracker.DEFENSE_HOLDS_SECONDS - 1f);
            tracker.NoteDefense(rearm + EnemyStationPressureTracker.DEFENSE_HOLDS_SECONDS - 1f);
            Assert.That(tracker.DefenseHolds, Is.False, "A broken defense needs another full minute.");
            Pressure(tracker, rearm + EnemyStationPressureTracker.DEFENSE_HOLDS_SECONDS);
            tracker.NoteDefense(rearm + EnemyStationPressureTracker.DEFENSE_HOLDS_SECONDS);
            Assert.That(tracker.DefenseHolds, Is.True);
        }

        [Test]
        public void DefenseHolds_EndsWhenTheStationTurnsCritical()
        {
            EnemyStationPressureTracker tracker = Holding(out float now);
            // Loses a tenth of its durability in a second: time-to-loss far below the critical fallback.
            tracker.Update(1, 900f, 1000f, now + 1f, 2);
            Assert.That(tracker.IsStationCritical, Is.True);

            tracker.NoteDefense(now + 1f);

            Assert.That(tracker.DefenseHolds, Is.False);
        }

        [Test]
        public void DefenseHolds_EndsWithThePressure()
        {
            EnemyStationPressureTracker tracker = Holding(out float now);
            tracker.Update(1, 1000f, 1000f, now + 31f);
            Assert.That(tracker.HasPressure, Is.False);

            tracker.NoteDefense(now + 31f);

            Assert.That(tracker.DefenseHolds, Is.False);
        }

        /// <summary>A station under a visible attacker without losses, from <paramref name="time"/>.</summary>
// J2 (battle 20261211_095512): one stationPressure row on pressure on, on pressure off, and at most every
        // PRESSURE_ROW_SECONDS in between.
        [Test]
        public void PressureRow_IsDueOnOnAndOffAndAtMostEveryRowIntervalInBetween()
        {
            var tracker = new EnemyStationPressureTracker();
            Assert.That(tracker.TryTakePressureRow(0f), Is.False, "No pressure, no row.");

            Pressure(tracker, 1f);
            Assert.That(tracker.TryTakePressureRow(1f), Is.True, "Pressure on.");
            Assert.That(tracker.PressureCause, Is.EqualTo("visibleThreat"));
            Pressure(tracker, 2f);
            Assert.That(tracker.TryTakePressureRow(2f), Is.False);
            float due = 1f + EnemyStationPressureTracker.PRESSURE_ROW_SECONDS;
            Pressure(tracker, due - 1f);
            Assert.That(tracker.TryTakePressureRow(due - 1f), Is.False, "Not before the row interval.");
            Pressure(tracker, due);
            Assert.That(tracker.TryTakePressureRow(due), Is.True, "Once per row interval while it lasts.");
            Assert.That(tracker.TryTakePressureRow(due), Is.False);

            tracker.Update(1, 1000f, 1000f, due + 30f);
            Assert.That(tracker.HasPressure, Is.False);
            Assert.That(tracker.TryTakePressureRow(due + 30f), Is.True, "Pressure off.");
            Assert.That(tracker.TryTakePressureRow(due + 100f), Is.False);
        }

        private static EnemyStationPressureTracker Besieged(float time)
        {
            var tracker = new EnemyStationPressureTracker();
            Pressure(tracker, time);
            Assert.That(tracker.HasPressure, Is.True);
            Assert.That(tracker.IsStationCritical, Is.False);
            return tracker;
        }

        private static void Pressure(EnemyStationPressureTracker tracker, float time) =>
            tracker.Update(1, 1000f, 1000f, time, 2);

        /// <summary>A besieged station whose defense holds at <paramref name="now"/>.</summary>
        private static EnemyStationPressureTracker Holding(out float now)
        {
            EnemyStationPressureTracker tracker = Besieged(0f);
            tracker.DefenseAdvantage = 6f;
            tracker.NoteDefense(0f);
            now = EnemyStationPressureTracker.DEFENSE_HOLDS_SECONDS;
            Pressure(tracker, now);
            tracker.NoteDefense(now);
            Assert.That(tracker.DefenseHolds, Is.True);
            return tracker;
        }

        /// <summary>A station under a visible attacker, losing at a rate that leaves it <paramref name="timeToLoss"/> s.</summary>
        private static EnemyStationPressureTracker Losing(float timeToLoss)
        {
            const float MAXIMUM = 1000f;
            var tracker = new EnemyStationPressureTracker();
            tracker.Update(1, MAXIMUM, MAXIMUM, 0f, 2);
            tracker.Update(1, MAXIMUM * timeToLoss / (timeToLoss + 1f), MAXIMUM, 1f, 2);
            Assert.That(tracker.HasPressure, Is.True);
            Assert.That(tracker.EstimatedTimeToLossSeconds, Is.EqualTo(timeToLoss).Within(0.5f));
            return tracker;
        }
    }
}
