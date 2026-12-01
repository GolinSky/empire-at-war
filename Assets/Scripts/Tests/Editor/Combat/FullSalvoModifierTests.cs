using EmpireAtWar.Components.Combat;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Combat")]
    public sealed class FullSalvoModifierTests
    {
        [Test]
        public void FullSalvo_ChangesLauncherAndGunCadenceUntilReset()
        {
            var modifiers = new CombatModifiers();
            modifiers.SetFullSalvo(2f / 3f, 3f);

            Assert.That(1f / modifiers.GetFullSalvoFireDelayMultiplier(true), Is.EqualTo(1.5f).Within(0.0001f));
            Assert.That(modifiers.GetFullSalvoFireDelayMultiplier(false), Is.EqualTo(3f));
            Assert.That(modifiers.HasTemporaryEffects, Is.True);

            modifiers.SetFullSalvo(1f, 1f);

            Assert.That(modifiers.GetFullSalvoFireDelayMultiplier(true), Is.EqualTo(1f));
            Assert.That(modifiers.GetFullSalvoFireDelayMultiplier(false), Is.EqualTo(1f));
            Assert.That(modifiers.HasTemporaryEffects, Is.False);
        }
    }
}
