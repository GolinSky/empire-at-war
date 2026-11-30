using EmpireAtWar.Entities.EnemyFaction.Models;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    [TestFixture, Category("EnemyAi")]
    public sealed class EnemyAllySiegeLatchTests
    {
        private const long STATION = 7;
        private const long OTHER = 9;

        [TestCase(AllySiegeEvidence.Orders)]
        [TestCase(AllySiegeEvidence.Damage)]
        public void OrdersOrFire_LatchAtOnce(AllySiegeEvidence evidence)
        {
            var latch = new EnemyAllySiegeLatch();
            latch.Observe(STATION, evidence, 2, 1000f, 0f);

            Assert.That(latch.Resolve(0f), Is.EqualTo(STATION));
            Assert.That(latch.Evidence, Is.EqualTo(evidence));
            Assert.That(latch.HumanShips, Is.EqualTo(2));
        }

        [Test]
        public void Fight_LatchesOnlyOnceSustained()
        {
            var latch = new EnemyAllySiegeLatch();
            float sustained = EnemyAllySiegeLatch.SUSTAINED_FIGHT_SECONDS;
            latch.Observe(STATION, AllySiegeEvidence.Fight, 1, 1000f, 0f);
            Assert.That(latch.Resolve(0f), Is.EqualTo(0L));
            latch.Observe(STATION, AllySiegeEvidence.Fight, 1, 1000f, sustained * 0.5f);
            Assert.That(latch.Resolve(sustained * 0.5f), Is.EqualTo(0L));
            latch.Observe(STATION, AllySiegeEvidence.Fight, 1, 1000f, sustained);
            Assert.That(latch.Resolve(sustained), Is.EqualTo(STATION));
            Assert.That(latch.Evidence, Is.EqualTo(AllySiegeEvidence.Fight));
        }

        [Test]
        public void Fight_ABreakRestartsTheClock()
        {
            var latch = new EnemyAllySiegeLatch();
            float sustained = EnemyAllySiegeLatch.SUSTAINED_FIGHT_SECONDS;
            latch.Observe(STATION, AllySiegeEvidence.Fight, 1, 1000f, 0f);
            latch.Resolve(0f);
            latch.Observe(STATION, AllySiegeEvidence.None, 0, 1000f, sustained * 0.5f);
            latch.Resolve(sustained * 0.5f);
            latch.Observe(STATION, AllySiegeEvidence.Fight, 1, 1000f, sustained);

            Assert.That(latch.Resolve(sustained), Is.EqualTo(0L));
        }

        [Test]
        public void Siege_HoldsThroughQuietUntilLeaveTime()
        {
            var latch = new EnemyAllySiegeLatch();
            float leave = EnemyAllySiegeLatch.LEAVE_SECONDS;
            latch.Observe(STATION, AllySiegeEvidence.Damage, 3, 1000f, 0f);
            latch.Resolve(0f);

            latch.Observe(STATION, AllySiegeEvidence.None, 0, 1000f, leave * 0.9f);
            Assert.That(latch.Resolve(leave * 0.9f), Is.EqualTo(STATION));
            latch.Observe(STATION, AllySiegeEvidence.None, 0, 1000f, leave);
            Assert.That(latch.Resolve(leave), Is.EqualTo(0L));
        }

        [Test]
        public void Siege_EndsAtOnceWhenTheStationIsGone()
        {
            var latch = new EnemyAllySiegeLatch();
            latch.Observe(STATION, AllySiegeEvidence.Orders, 1, 1000f, 0f);
            latch.Resolve(0f);

            Assert.That(latch.Resolve(1f), Is.EqualTo(0L), "The station was not observed: destroyed.");
        }

        [Test]
        public void Siege_StaysOnItsStationWhileANearerOneShowsEvidence()
        {
            var latch = new EnemyAllySiegeLatch();
            latch.Observe(STATION, AllySiegeEvidence.Orders, 1, 2000f, 0f);
            latch.Resolve(0f);

            latch.Observe(STATION, AllySiegeEvidence.None, 0, 2000f, 5f);
            latch.Observe(OTHER, AllySiegeEvidence.Damage, 1, 500f, 5f);
            Assert.That(latch.Resolve(5f), Is.EqualTo(STATION));
        }

        [Test]
        public void NewSiege_PicksTheNearestStationWithEvidence()
        {
            var latch = new EnemyAllySiegeLatch();
            latch.Observe(STATION, AllySiegeEvidence.Orders, 1, 2000f, 0f);
            latch.Observe(OTHER, AllySiegeEvidence.Damage, 1, 500f, 0f);

            Assert.That(latch.Resolve(0f), Is.EqualTo(OTHER));
        }
    }
}
