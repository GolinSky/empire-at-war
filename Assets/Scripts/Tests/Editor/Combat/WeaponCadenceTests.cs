using System.Reflection;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Tests.Editor;
using NUnit.Framework;
using UnityEngine;
using Utilities.ScriptUtils.Time;

namespace EmpireAtWar.Tests.Weapon
{
    [Category("Combat")]
    public sealed class WeaponCadenceTests
    {
        private GameObject _mount;
        private WeaponHardPoint _weapon;
        private BoltShot _shot;
        private WeaponProfile _profile;
        private CombatModifiers _modifiers;
        private ITimer _reload;

        [SetUp]
        public void SetUp()
        {
            _mount = new GameObject("Cadence mount");
            _weapon = _mount.AddComponent<WeaponHardPoint>();
            _shot = _mount.AddComponent<BoltShot>();
            _profile = Profile(3, 0.2f, 4f, 450f, 172.9f);
            _modifiers = new CombatModifiers();
            _weapon.SetData(_profile, _profile.Range, 0f, null, null, _modifiers, null, null, null);
            _reload = (ITimer)typeof(WeaponHardPoint).GetField("_reloadTimer",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_weapon);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_mount);

        [TestCase(0.25f)]
        [TestCase(0.6f)]
        [TestCase(2f)]
        [TestCase(3f)]
        public void GenericFireDelay_ChangesRemainingReloadButNotShotSpacing(float multiplier)
        {
            _reload.ChangeDelay(2f).StartTimer();
            _modifiers.Add(new CombatStatModifier(1f, multiplier, 1f, 1f, 1f));

            Assert.That(_weapon.RefreshTiming(), Is.True);
            Assert.That(_reload.TimeLeft, Is.EqualTo(2f * multiplier).Within(0.001f));
            Assert.That(_weapon.DelayBetweenShots, Is.EqualTo(0.2f));
            Assert.That(_weapon.PendingShotIntervalRatio, Is.EqualTo(1f));
        }

        [Test]
        public void SharedAbilityModifier_RetimesReloadAndShotsUntilLastApplicationEnds()
        {
            var modifier = new CombatStatModifier(1f, 0.5f, 1f, 1f, 1f, shotIntervalMultiplier: 0.5f);
            var stackKey = new object();
            _reload.ChangeDelay(2f).StartTimer();
            CombatModifierHandle first = _modifiers.Add(modifier, stackKey);
            CombatModifierHandle second = _modifiers.Add(modifier, stackKey);

            Assert.That(_weapon.RefreshTiming(), Is.True);
            Assert.That(_reload.TimeLeft, Is.EqualTo(1f).Within(0.001f));
            Assert.That(_weapon.DelayBetweenShots, Is.EqualTo(0.1f));

            _modifiers.Remove(first);
            Assert.That(_weapon.RefreshTiming(), Is.False);
            _modifiers.Remove(second);
            Assert.That(_weapon.RefreshTiming(), Is.True);
            Assert.That(_weapon.DelayBetweenShots, Is.EqualTo(0.2f));
        }

        [Test]
        public void WeaponPower_ActivationAndExpiryRetimeRemainingWaits()
        {
            _reload.ChangeDelay(2f).StartTimer();
            _modifiers.SetWeaponPowerTiming(0.1f, 0.1f);

            Assert.That(_weapon.RefreshTiming(), Is.True);
            Assert.That(_reload.TimeLeft, Is.EqualTo(0.2f).Within(0.001f));
            Assert.That(_weapon.DelayBetweenShots, Is.EqualTo(0.02f).Within(0.00001f));
            Assert.That(_weapon.PendingShotIntervalRatio, Is.EqualTo(0.1f));
            Assert.That(_profile.Damage, Is.EqualTo(7f));
            Assert.That(_profile.ProjectileSpeed, Is.EqualTo(172.9f));
            Assert.That(_profile.ShotsPerSalvo, Is.EqualTo(3));

            _modifiers.SetWeaponPowerTiming(1f, 1f);
            Assert.That(_weapon.RefreshTiming(), Is.True);
            Assert.That(_reload.TimeLeft, Is.EqualTo(2f).Within(0.001f));
            Assert.That(_weapon.DelayBetweenShots, Is.EqualTo(0.2f));
            Assert.That(_weapon.PendingShotIntervalRatio, Is.EqualTo(10f));
            Assert.That(_weapon.RefreshTiming(), Is.False);
            Assert.That(_weapon.PendingShotIntervalRatio, Is.EqualTo(1f));
        }

        [TestCase(TestWeaponFamilies.MISSILE)]
        [TestCase(TestWeaponFamilies.TORPEDO)]
        [TestCase(TestWeaponFamilies.ION_TORPEDO)]
        [TestCase(TestWeaponFamilies.FIGHTER_MISSILE)]
        [TestCase(TestWeaponFamilies.FIGHTER_TORPEDO)]
        public void LauncherCadence_UsesFullSalvoAndIgnoresWeaponPower(WeaponFamily family)
        {
            WeaponProfile launcher = Profile(3, 0.2f, 4f, 450f, 172.9f, family);
            _weapon.SetData(launcher, launcher.Range, 0f, null, null, _modifiers, null, null, null);
            _reload.ChangeDelay(2f).StartTimer();

            _modifiers.SetWeaponPowerTiming(0.5f, 0.5f);
            Assert.That(_weapon.RefreshTiming(), Is.False);
            Assert.That(_reload.TimeLeft, Is.EqualTo(2f).Within(0.001f));
            Assert.That(_weapon.DelayBetweenShots, Is.EqualTo(0.2f));

            _modifiers.SetFullSalvo(0.5f, 3f);
            Assert.That(_weapon.RefreshTiming(), Is.True);
            Assert.That(_reload.TimeLeft, Is.EqualTo(1f).Within(0.001f));
            Assert.That(_weapon.DelayBetweenShots, Is.EqualTo(0.1f));

            _modifiers.SetFullSalvo(1f, 1f);
            Assert.That(_weapon.RefreshTiming(), Is.True);
            Assert.That(_reload.TimeLeft, Is.EqualTo(2f).Within(0.001f));
            Assert.That(_weapon.DelayBetweenShots, Is.EqualTo(0.2f));
        }

        [Test]
        public void StackedCadenceChanges_RetimeBothChannelsAndIgnoreUnrelatedEffects()
        {
            typeof(WeaponHardPoint).GetField("mainBattery", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(_weapon, true);
            _reload.ChangeDelay(2f).StartTimer();
            _modifiers.SetFullSalvo(0.4f, 0.5f);
            _modifiers.SetMainBatteries(true, 0.5f);
            _modifiers.SetWeaponPowerTiming(1f, 0.1f);
            Assert.That(_weapon.RefreshTiming(), Is.True);
            Assert.That(_reload.TimeLeft, Is.EqualTo(0.5f).Within(0.001f));
            Assert.That(_weapon.DelayBetweenShots, Is.EqualTo(0.005f).Within(0.00001f));

            _modifiers.SetFleetCommand(true);
            Assert.That(_weapon.RefreshTiming(), Is.False);
            Assert.That(_weapon.PendingShotIntervalRatio, Is.EqualTo(1f));
            Assert.That(_reload.TimeLeft, Is.EqualTo(0.5f).Within(0.001f));
            _modifiers.SetWeaponPowerTiming(1f, 1f);
            Assert.That(_weapon.RefreshTiming(), Is.True);
            Assert.That(_weapon.DelayBetweenShots, Is.EqualTo(0.05f).Within(0.00001f));
            Assert.That(_reload.TimeLeft, Is.EqualTo(0.5f).Within(0.001f));
        }

        [TestCase(3, 0.2f, 4f, 450f, 172.9f, 6, 24)]
        [TestCase(4, 0.25f, 10f, 550f, 45.5f, 12, 56)]
        [TestCase(3, 2f, 1f, 100f, 100f, 6, 12)]
        public void VisualStock_UsesSlowerOfReloadAndBurst(int shots, float interval, float reload,
            float range, float speed, int baseline, int boosted)
        {
            WeaponProfile profile = Profile(shots, interval, reload, range, speed);
            Assert.That(ShotVisualSizing.ExpectedShotsInFlight(profile), Is.EqualTo(baseline));
            Assert.That(ShotVisualSizing.ExpectedShotsInFlight(profile, 1f, 1f), Is.EqualTo(baseline));
            Assert.That(ShotVisualSizing.ExpectedShotsInFlight(profile, 0.1f, 0.1f), Is.EqualTo(boosted));
        }

        private WeaponProfile Profile(int shots, float interval, float reload, float range, float speed,
            WeaponFamily family = TestWeaponFamilies.LASER) =>
            new WeaponProfile(TestWeapons.LASER, "Cadence", family, TestDamageTypes.LASER,
                7f, shots, interval, reload, range, false, false, _shot, speed, Color.white,
                Vector3.one, false, false, default, default, 0f, traits: TestWeaponFamilies.GetTraits(family));
    }
}
