using EmpireAtWar.Components.Combat;
using EmpireAtWar.Components.Ship.Health;
using EmpireAtWar.Tests.Weapon;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Health")]
    public sealed class ShieldComponentBoostTests
    {
        private static readonly CombatStatModifier SHIELD_BOOST = new CombatStatModifier(1f, 1f, 1f, 4f, 1f);
        private static readonly CombatStatModifier SHIELD_DRAIN = new CombatStatModifier(1f, 1f, 1f, 0.5f, 1f);

        [Test]
        public void RaisedShieldRegeneration_BoostsTheShell_UntilTheAbilityEnds()
        {
            var view = new RecordingShieldView();
            var modifiers = new CombatModifiers();
            var shield = new ShieldComponent(new BoltTestRig.VisualHealth { HasShields = true }, modifiers, view);
            shield.Initialize();
            Assert.That(view.Boosted, Is.False);

            CombatModifierHandle boost = modifiers.Add(SHIELD_BOOST);
            Assert.That(view.Boosted, Is.True);

            modifiers.Remove(boost);
            Assert.That(view.Boosted, Is.False);
        }

        [Test]
        public void LoweredShieldRegeneration_DoesNotBoostTheShell()
        {
            var view = new RecordingShieldView();
            var modifiers = new CombatModifiers();
            var shield = new ShieldComponent(new BoltTestRig.VisualHealth { HasShields = true }, modifiers, view);
            shield.Initialize();

            modifiers.Add(SHIELD_DRAIN);

            Assert.That(view.Boosted, Is.False);
        }

        [Test]
        public void AbilityRunningAtInitialize_BoostsAtOnce_AndDisposeClearsIt()
        {
            var view = new RecordingShieldView();
            var modifiers = new CombatModifiers();
            modifiers.Add(SHIELD_BOOST);
            var shield = new ShieldComponent(new BoltTestRig.VisualHealth { HasShields = true }, modifiers, view);

            shield.Initialize();
            Assert.That(view.Boosted, Is.True);

            shield.Dispose();
            Assert.That(view.Boosted, Is.False);
            modifiers.Add(SHIELD_BOOST);
            Assert.That(view.Boosted, Is.False, "A disposed shield no longer follows the modifiers.");
        }

        private sealed class RecordingShieldView : IShieldView
        {
            public bool Boosted { get; private set; }
            public void SetActive(bool active) { }
            public Vector3 GetSurfacePosition(Vector3 origin, Vector3 target) => target;
            public void ShowImpact(Vector3 position, float damage) { }
            public void SetBoosted(bool boosted) => Boosted = boosted;
        }
    }
}
