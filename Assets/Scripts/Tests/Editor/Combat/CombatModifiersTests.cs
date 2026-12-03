using System;
using EmpireAtWar.Battle.Entities;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Combat")]
    public sealed class CombatModifiersTests
    {
        [Test]
        public void HazardSuppression_StacksWithoutBlockingSquadronRespawn()
        {
            CombatModifiers modifiers = new CombatModifiers();
            modifiers.AddAbilitySuppression();
            modifiers.AddAbilitySuppression();
            modifiers.AddShieldSuppression(3f);
            modifiers.AddShieldSuppression(2f);
            Assert.That(modifiers.HasTemporaryEffects, Is.False);
            Assert.That(modifiers.IsIonDisabled, Is.False);
            modifiers.RemoveAbilitySuppression();
            modifiers.RemoveShieldSuppression();
            Assert.That(modifiers.AbilitiesSuppressed, Is.True);
            Assert.That(modifiers.IsShieldSuppressed, Is.True);
            modifiers.RemoveAbilitySuppression();
            modifiers.RemoveShieldSuppression();
            Assert.That(modifiers.AbilitiesSuppressed, Is.False);
            Assert.That(modifiers.IsShieldSuppressed, Is.False);
            Assert.That(modifiers.ShieldRecoveryDelay, Is.EqualTo(3f));
            modifiers.AddShieldSuppression(1f);
            Assert.That(modifiers.ShieldRecoveryDelay, Is.EqualTo(1f));
            modifiers.SetIonDisabled(true);
            Assert.That(modifiers.AbilitiesSuppressed, Is.True);
        }

        [Test]
        public void EmptyModifiers_AreNeutral()
        {
            CombatModifiers modifiers = new CombatModifiers();
            Assert.That(modifiers.DamageMultiplier, Is.EqualTo(1f));
            Assert.That(modifiers.FireDelayMultiplier, Is.EqualTo(1f));
            Assert.That(modifiers.SpeedMultiplier, Is.EqualTo(1f));
            Assert.That(modifiers.ShieldRegenMultiplier, Is.EqualTo(1f));
            Assert.That(modifiers.DamageTakenMultiplier, Is.EqualTo(1f));
        }

        [Test]
        public void HasTemporaryEffects_TracksRemovableEffects_ButNotFleetCommand()
        {
            CombatModifiers modifiers = new CombatModifiers();
            CombatStatModifier boost = new CombatStatModifier(2f, 1f, 1f, 1f, 1f);
            Assert.That(modifiers.HasTemporaryEffects, Is.False);

            modifiers.SetFleetCommand(true);
            Assert.That(modifiers.HasTemporaryEffects, Is.False);

            CombatModifierHandle applied = modifiers.Add(boost);
            modifiers.AddIonPulseDisable();
            modifiers.SetCloaked(true);
            Assert.That(modifiers.HasTemporaryEffects, Is.True);

            modifiers.Remove(applied);
            modifiers.RemoveIonPulseDisable();
            Assert.That(modifiers.HasTemporaryEffects, Is.True);
            modifiers.SetCloaked(false);
            Assert.That(modifiers.HasTemporaryEffects, Is.False);
        }

        [Test]
        public void StackedModifiers_UseProducts_AndRemoveRestoresValues()
        {
            CombatModifiers modifiers = new CombatModifiers();
            CombatStatModifier first = new CombatStatModifier(2f, 0.5f, 1.5f, 2f, 0.8f);
            CombatStatModifier second = new CombatStatModifier(1.25f, 0.8f, 0.5f, 1.5f, 0f);

            CombatModifierHandle firstApplied = modifiers.Add(first);
            CombatModifierHandle secondApplied = modifiers.Add(second);
            Assert.That(modifiers.DamageMultiplier, Is.EqualTo(2.5f));
            Assert.That(modifiers.FireDelayMultiplier, Is.EqualTo(0.4f));
            Assert.That(modifiers.SpeedMultiplier, Is.EqualTo(0.75f));
            Assert.That(modifiers.ShieldRegenMultiplier, Is.EqualTo(3f));
            Assert.That(modifiers.DamageTakenMultiplier, Is.Zero);

            modifiers.Remove(secondApplied);
            Assert.That(modifiers.SpeedMultiplier, Is.EqualTo(1.5f));
            modifiers.Remove(firstApplied);
            Assert.That(modifiers.DamageMultiplier, Is.EqualTo(1f));
            Assert.That(modifiers.FireDelayMultiplier, Is.EqualTo(1f));
            Assert.That(modifiers.SpeedMultiplier, Is.EqualTo(1f));
            Assert.That(modifiers.ShieldRegenMultiplier, Is.EqualTo(1f));
            Assert.That(modifiers.DamageTakenMultiplier, Is.EqualTo(1f));
        }

        [Test]
        public void IdenticalModifiers_RemoveOnlyTheirOwnApplication()
        {
            CombatModifiers modifiers = new CombatModifiers();
            CombatStatModifier boost = new CombatStatModifier(2f, 1f, 1f, 1f, 1f);
            CombatModifierHandle first = modifiers.Add(boost);
            modifiers.Add(boost);

            modifiers.Remove(first);
            Assert.That(modifiers.DamageMultiplier, Is.EqualTo(2f));
            Assert.Throws<InvalidOperationException>(() => modifiers.Remove(first));
            Assert.That(modifiers.DamageMultiplier, Is.EqualTo(2f));
        }

        [Test]
        public void SensorJammingAndFocusFire_RaiseChanged()
        {
            CombatModifiers modifiers = new CombatModifiers();
            int changes = 0;
            modifiers.Changed += () => changes++;

            modifiers.AddSensorJamming(0.8f);
            modifiers.RemoveSensorJamming();
            modifiers.SetFocusFire(null, 1.5f);
            modifiers.ClearFocusFire();

            Assert.That(changes, Is.EqualTo(4));
        }

        [Test]
        public void IsFireDelayModified_TracksFireDelayMultiplier()
        {
            CombatModifiers modifiers = new CombatModifiers();
            Assert.That(modifiers.IsFireDelayModified(), Is.False);

            CombatModifierHandle applied = modifiers.Add(new CombatStatModifier(1f, 0.25f, 1f, 1f, 1f));
            Assert.That(modifiers.IsFireDelayModified(), Is.True);

            modifiers.Remove(applied);
            Assert.That(modifiers.IsFireDelayModified(), Is.False);
        }

        [Test]
        public void Add_SameStackKey_CountsOnceUntilEveryApplicationIsRemoved()
        {
            CombatModifiers modifiers = new CombatModifiers();
            object aura = new object();
            var modifier = new CombatStatModifier(1f, 0.6f, 1f, 1f, 1f);

            CombatModifierHandle first = modifiers.Add(modifier, aura);
            CombatModifierHandle second = modifiers.Add(modifier, aura);
            Assert.That(modifiers.FireDelayMultiplier, Is.EqualTo(0.6f).Within(0.0001f));

            modifiers.Remove(first);
            Assert.That(modifiers.FireDelayMultiplier, Is.EqualTo(0.6f).Within(0.0001f));

            modifiers.Remove(second);
            Assert.That(modifiers.FireDelayMultiplier, Is.EqualTo(1f));
        }
    }
}
