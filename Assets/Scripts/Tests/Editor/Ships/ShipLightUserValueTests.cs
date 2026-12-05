using EmpireAtWar.Battle.Entities;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Ships")]
    public sealed class ShipLightUserValueTests
    {
        private const float NOW = 125.37f;

        [Test]
        public void ZeroValue_IsSettledOn()
        {
            Assert.That(ShipLightUserValue.IsOff(ShipLightUserValue.SETTLED_ON), Is.False);
            Assert.That(ShipLightUserValue.GetProgress(ShipLightUserValue.SETTLED_ON, NOW), Is.EqualTo(1f));
        }

        [Test]
        public void SettledOff_IsOffAndComplete()
        {
            uint value = ShipLightUserValue.Settled(true);

            Assert.That(ShipLightUserValue.IsOff(value), Is.True);
            Assert.That(ShipLightUserValue.GetProgress(value, NOW), Is.EqualTo(1f));
            Assert.That(ShipLightUserValue.GetStartTicks(value), Is.Zero);
        }

        [Test]
        public void Transition_ProgressesOverItsDurationThenHolds()
        {
            uint value = ShipLightUserValue.Start(true, NOW, 1f);
            float duration = ShipLightUserValue.BLINK_OUT_SECONDS;

            Assert.That(ShipLightUserValue.IsOff(value), Is.True);
            Assert.That(ShipLightUserValue.GetProgress(value, NOW), Is.EqualTo(0f).Within(0.02f));
            Assert.That(ShipLightUserValue.GetProgress(value, NOW + duration * 0.5f), Is.EqualTo(0.5f).Within(0.02f));
            Assert.That(ShipLightUserValue.GetProgress(value, NOW + duration * 3f), Is.EqualTo(1f));
        }

        [Test]
        public void Reversal_BackDatesSoTheLitShareIsKept()
        {
            uint blinkOut = ShipLightUserValue.Start(true, NOW, 1f);
            float later = NOW + ShipLightUserValue.BLINK_OUT_SECONDS * 0.3f;
            float outProgress = ShipLightUserValue.GetProgress(blinkOut, later);

            uint blinkOn = ShipLightUserValue.Start(false, later, outProgress);

            // Blink-out darkens cells with hash < p; blink-on lights cells with hash > 1 - q. Same set when q = 1 - p.
            Assert.That(ShipLightUserValue.IsOff(blinkOn), Is.False);
            Assert.That(ShipLightUserValue.GetProgress(blinkOn, later), Is.EqualTo(1f - outProgress).Within(0.03f));
        }

        [Test]
        public void Encodings_NeverTouchTheHullDamageBits()
        {
            for (float now = 0f; now < 20000f; now += 97.3f)
            {
                Assert.That(ShipLightUserValue.Start(true, now, 0.4f) & ShipLightUserValue.DAMAGE_MASK, Is.Zero);
                Assert.That(ShipLightUserValue.Start(false, now, 1f) & ShipLightUserValue.DAMAGE_MASK, Is.Zero);
            }

            Assert.That(ShipLightUserValue.Settled(true) & ShipLightUserValue.DAMAGE_MASK, Is.Zero);
        }

        [Test]
        public void RealTransition_NeverUsesTheSettledTick()
        {
            // Time 0 and a back-dated start before the level began both map to tick 0 or wrap; neither may read settled.
            Assert.That(ShipLightUserValue.GetStartTicks(ShipLightUserValue.Start(true, 0f, 1f)), Is.Not.Zero);
            Assert.That(ShipLightUserValue.GetStartTicks(ShipLightUserValue.Start(false, 0.2f, 0f)), Is.Not.Zero);
        }

        [Test]
        public void StartTicks_RoundTripAcrossBothTickFields()
        {
            const float SECONDS = 12345.67f;
            uint value = ShipLightUserValue.Start(false, SECONDS, 1f);

            uint expected = (uint)UnityEngine.Mathf.FloorToInt(SECONDS * ShipLightUserValue.TICKS_PER_SECOND) &
                            ShipLightUserValue.TICK_MASK;
            Assert.That(ShipLightUserValue.GetStartTicks(value), Is.EqualTo(expected));
        }
    }
}
