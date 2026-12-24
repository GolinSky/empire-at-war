using System.Reflection;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Tests.Editor;
using NUnit.Framework;
using UnityEngine;
using Utilities.ScriptUtils.Time;

namespace EmpireAtWar.Tests.Weapon
{
    [Category("Combat")]
    public sealed class WeaponSalvoPairTests
    {
        private const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;

        private GameObject _root;
        private BoltShot _shot;
        private WeaponHardPoint _leader;
        private WeaponHardPoint _follower;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("Paired mounts");
            _shot = _root.AddComponent<BoltShot>();
            _leader = CreateMount();
            _follower = CreateMount();
            typeof(WeaponHardPoint).GetField("salvoFollower", PRIVATE_INSTANCE).SetValue(_leader, _follower);
            Configure(_leader);
            Configure(_follower);
            FinishReload(_leader);
            FinishReload(_follower);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_root);

        [Test]
        public void ReadyPair_OnlyTheLeaderStarts()
        {
            Assert.That(_leader.CanStartSalvo, Is.True);
            Assert.That(_follower.CanStartSalvo, Is.False);
        }

        [Test]
        public void Follower_FiresAloneWhileTheLeaderReloads()
        {
            StartReload(_leader, 30f);

            Assert.That(_follower.CanStartSalvo, Is.True);
        }

        [Test]
        public void Leader_WaitsForAFollowerThatCannotFireRightBehindIt()
        {
            StartReload(_follower, WeaponHardPoint.SALVO_FOLLOW_DELAY * 2f);
            Assert.That(_leader.CanStartSalvo, Is.False);

            StartReload(_follower, WeaponHardPoint.SALVO_FOLLOW_DELAY * 0.5f);
            Assert.That(_leader.CanStartSalvo, Is.True, "The follower is ready by the time it has to fire.");
        }

        [Test]
        public void Leader_WaitsForAFollowerWithAQueuedShot()
        {
            _follower.HoldFire(WeaponHardPoint.SALVO_FOLLOW_DELAY);

            Assert.That(_follower.IsBusy, Is.True);
            Assert.That(_leader.CanStartSalvo, Is.False);
        }

        [Test]
        public void DestroyedLeader_FreesTheFollower()
        {
            Destroy(_leader);

            Assert.That(_follower.CanStartSalvo, Is.True);
        }

        [Test]
        public void DestroyedFollower_FreesTheLeader()
        {
            StartReload(_follower, 30f);
            Destroy(_follower);

            Assert.That(_leader.CanStartSalvo, Is.True);
        }

        [Test]
        public void UnpairedMount_AlwaysStarts()
        {
            WeaponHardPoint mount = CreateMount();
            Configure(mount);

            Assert.That(mount.CanStartSalvo, Is.True);
            Assert.That(mount.SalvoPartner, Is.Null);
        }

        private WeaponHardPoint CreateMount()
        {
            GameObject mount = new GameObject("Mount");
            mount.transform.SetParent(_root.transform);
            return mount.AddComponent<WeaponHardPoint>();
        }

        private void Configure(WeaponHardPoint mount) =>
            mount.SetData(new WeaponProfile(TestWeapons.LASER, "Test", TestWeaponFamilies.LASER, TestDamageTypes.LASER, 1f, 1, 0f, 30f,
                    100f, false, false, _shot, 100f, Color.white, Vector3.one, false, false, default, default, 0f),
                100f, 0f, null, null, new CombatModifiers(), null, null, null);

        private static void Destroy(WeaponHardPoint mount)
        {
            typeof(HardPoint).GetField("spawnDestroyedExplosion", PRIVATE_INSTANCE).SetValue(mount, false);
            mount.UpdateData(0f);
        }

        private static void StartReload(WeaponHardPoint mount, float seconds) =>
            ReloadTimer(mount).ChangeDelay(seconds).StartTimer();

        // Edit mode time can still be 0, so the timer's end is moved into the past.
        private static void FinishReload(WeaponHardPoint mount)
        {
            ITimer timer = ReloadTimer(mount);
            timer.GetType().GetField("_timer", PRIVATE_INSTANCE).SetValue(timer, float.NegativeInfinity);
        }

        private static ITimer ReloadTimer(WeaponHardPoint mount) =>
            (ITimer)typeof(WeaponHardPoint).GetField("_reloadTimer", PRIVATE_INSTANCE).GetValue(mount);
    }
}
