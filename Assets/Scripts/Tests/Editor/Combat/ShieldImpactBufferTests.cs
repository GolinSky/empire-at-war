using EmpireAtWar.ViewComponents.Health;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Weapon
{
    [Category("Combat")]
    public sealed class ShieldImpactBufferTests
    {
        private const float RADIUS = 4f;
        private const float FADE = 1.2f;
        private static readonly Vector3 UNIT_AXES = Vector3.one;

        [Test]
        public void Add_NearHit_RefreshesTheSpotWithoutRestartingIt()
        {
            var buffer = new ShieldImpactBuffer();
            buffer.Add(Vector3.zero, RADIUS, 1f, UNIT_AXES);
            buffer.Add(new Vector3(RADIUS * 0.5f, 0f, 0f), RADIUS * 2f, 1.5f, UNIT_AXES);

            Assert.That(buffer.Count, Is.EqualTo(1));
            Assert.That(buffer.GetStartTime(0), Is.EqualTo(1f));
            Assert.That(buffer.GetLastHitTime(0), Is.EqualTo(1.5f));
            Assert.That(buffer.GetRadius(0), Is.EqualTo(RADIUS * 2f));
            Assert.That(buffer.GetPosition(0), Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void Add_FarHit_TakesANewSlot()
        {
            var buffer = new ShieldImpactBuffer();
            buffer.Add(Vector3.zero, RADIUS, 1f, UNIT_AXES);
            buffer.Add(new Vector3(RADIUS * 2f, 0f, 0f), RADIUS, 1f, UNIT_AXES);

            Assert.That(buffer.Count, Is.EqualTo(2));
        }

        [Test]
        public void Add_MeasuresMergeDistanceInWorldUnits()
        {
            var buffer = new ShieldImpactBuffer();
            // 1 local unit on a shell scaled 10x is 10 world units: far for a radius-4 spot.
            buffer.Add(Vector3.zero, RADIUS, 1f, new Vector3(10f, 1f, 1f));
            buffer.Add(Vector3.right, RADIUS, 1f, new Vector3(10f, 1f, 1f));

            Assert.That(buffer.Count, Is.EqualTo(2));
        }

        [Test]
        public void Add_FullBuffer_MergesIntoTheNearestSpotInsteadOfEvicting()
        {
            var buffer = new ShieldImpactBuffer();
            for (int i = 0; i < ShieldImpactBuffer.CAPACITY; i++)
                buffer.Add(new Vector3(i * RADIUS * 10f, 0f, 0f), RADIUS, i, UNIT_AXES);

            buffer.Add(new Vector3(2f * RADIUS * 10f + 1f, 50f, 0f), RADIUS, 20f, UNIT_AXES);

            Assert.That(buffer.Count, Is.EqualTo(ShieldImpactBuffer.CAPACITY));
            for (int i = 0; i < ShieldImpactBuffer.CAPACITY; i++)
                Assert.That(buffer.GetStartTime(i), Is.EqualTo(i), "No spot is evicted or restarted.");
            Assert.That(buffer.GetLastHitTime(2), Is.EqualTo(20f));
        }

        [Test]
        public void Prune_DropsSpotsWhoseLastHitFaded()
        {
            var buffer = new ShieldImpactBuffer();
            buffer.Add(Vector3.zero, RADIUS, 0f, UNIT_AXES);
            buffer.Add(new Vector3(RADIUS * 10f, 0f, 0f), RADIUS, 1f, UNIT_AXES);

            buffer.Prune(FADE, FADE);

            Assert.That(buffer.Count, Is.EqualTo(1));
            Assert.That(buffer.GetStartTime(0), Is.EqualTo(1f));
        }

        [Test]
        public void RepeatedHits_KeepASpotAlivePastTheFade()
        {
            var buffer = new ShieldImpactBuffer();
            for (float now = 0f; now <= FADE * 3f; now += 0.2f)
            {
                buffer.Add(Vector3.zero, RADIUS, now, UNIT_AXES);
                buffer.Prune(now, FADE);
            }

            Assert.That(buffer.Count, Is.EqualTo(1));
            Assert.That(buffer.GetStartTime(0), Is.EqualTo(0f));
        }

        [Test]
        public void Clear_EmptiesTheBuffer()
        {
            var buffer = new ShieldImpactBuffer();
            buffer.Add(Vector3.zero, RADIUS, 0f, UNIT_AXES);
            buffer.Clear();

            Assert.That(buffer.Count, Is.Zero);
        }
    }
}
