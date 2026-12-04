using System.Collections.Generic;
using System.Reflection;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Platform.Networking;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Squadrons")]
    public sealed class HangarModelTests
    {
        private const float INITIAL_DELAY = 4f;
        private const float LAUNCH_INTERVAL = 8f;

        [TestCase(false)]
        [TestCase(true)]
        public void Upgrade_RepairsHangarAndResumesReserveLaunches(bool individualBay)
        {
            var root = new GameObject("Hangar repair test");
            var data = new TestHangarData(new HangarBay(SquadronType.Delta7, 3, 1));
            var health = new HealthModel(data, null, new CombatModifiers(), new HardPointHealthBudget());
            var hardPointModel = new HardPointModel(HardPointType.Hangar, 0);
            health.InitializeHardPoints(new[] { hardPointModel });
            var adapter = new HardPointAdapter(new HardPointViewStub(root.transform), hardPointModel, root.transform);
            var component = root.AddComponent<HangarComponent>();
            try
            {
                var healthComponent = root.AddComponent<HealthComponent>();
                SetField(healthComponent, "_hardPointAdapters", new[] { adapter });
                var hardPoint = root.AddComponent<HardPoint>();
                SetField(component, "hangarHardPoint", hardPoint);
                if (individualBay) SetField(component, "bayHardPoints", new[] { hardPoint });
                var model = new HangarModel(data);
                typeof(HangarComponent).GetMethod("Construct", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(component, new object[] { data, healthComponent, model, null, null, default(PlayerId), 0L,
                        new OfflineSession(TestPlayers.Human), null,
                        new HangarAirWing(model, data, default(PlayerId), 0L) });
                component.Initialize();
                Assert.That(model.TryLaunch(INITIAL_DELAY, out _), Is.True);
                hardPointModel.ApplyDamage(hardPointModel.MaxHealth);
                model.SquadronLost(0);
                Assert.That(model.TryLaunch(LAUNCH_INTERVAL, out _), Is.False);

                health.Upgrade(2, 1f, 1f, 1f);

                Assert.That(model.IsOperational, Is.True);
                Assert.That(model.GetReserve(0), Is.EqualTo(2));
                Assert.That(model.GetActive(0), Is.Zero);
                Assert.That(model.Cooldown, Is.EqualTo(LAUNCH_INTERVAL));
                Assert.That(model.TryLaunch(LAUNCH_INTERVAL, out _), Is.True);
                Assert.That(model.GetReserve(0), Is.EqualTo(1));
                component.Release();
                hardPointModel.SetHealth(100f, 1f);
                Assert.That(model.IsOperational, Is.False, "Released hangars must stop observing repairs.");
            }
            finally
            {
                component.Release();
                adapter.Dispose();
                Object.DestroyImmediate(root);
            }
        }

        [TestCase(false, false, true)]
        [TestCase(true, false, false)]
        [TestCase(true, true, true)]
        public void ReplacementRequest_UsesLaunchBudgetOnlyOnAuthority(bool authority, bool launchBudgetOpen,
            bool canRequest)
        {
            var root = new GameObject("Replacement request test");
            try
            {
                var data = new TestHangarData(new HangarBay(SquadronType.Delta7, 3, 1));
                var model = new HangarModel(data);
                Assert.That(model.TryLaunch(INITIAL_DELAY, out _), Is.True);
                model.SquadronLost(0);
                var component = root.AddComponent<HangarComponent>();
                ISquadronLaunchSlots launchSlots = launchBudgetOpen
                    ? new SquadronLaunchSlots(new BattleClock(new SkirmishStateModel()))
                    : new ClosedSquadronLaunchSlots();
                typeof(HangarComponent).GetMethod("Construct", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(component, new object[] { data, null, model, null, launchSlots, TestPlayers.Human, 0L,
                        new OnlineSession(authority, TestPlayers.Human), null,
                        new HangarAirWing(model, data, TestPlayers.Human, 0L) });

                Assert.That(component.CanRequestReplacement, Is.EqualTo(canRequest));
                if (!authority)
                {
                    Assert.That(component.TryLaunchReplacement(), Is.False);
                    Assert.That(model.GetReserve(0), Is.EqualTo(2));
                }
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void SetField(object target, string name, object value) =>
            target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);

        private sealed class HardPointViewStub : IHardPoint
        {
            public bool IsDestroyed => false;
            public int Id => 0;
            public HardPointType HardPointType => HardPointType.Hangar;
            public Vector3 Position => Transform.position;
            public Transform Transform { get; }
            public HardPointViewStub(Transform transform) => Transform = transform;
            public bool TryGetWeaponType(out WeaponType weaponType)
            {
                weaponType = default;
                return false;
            }
            public bool TryGetWeaponProfile(out WeaponProfile profile)
            {
                profile = null;
                return false;
            }
            public void UpdateData(float healthPercentage) { }
        }

        [Test]
        public void TryLaunch_WaitsForInitialDelay()
        {
            HangarModel model = CreateModel(reserve: 3, maxActive: 2);

            Assert.That(model.TryLaunch(INITIAL_DELAY - 0.1f, out _), Is.False);
            Assert.That(model.TryLaunch(0.2f, out int bay), Is.True);
            Assert.That(bay, Is.EqualTo(0));
            Assert.That(model.GetReserve(0), Is.EqualTo(2));
            Assert.That(model.GetActive(0), Is.EqualTo(1));
        }

        [Test]
        public void AdvanceCooldown_RunsTimerWithoutLaunching()
        {
            HangarModel model = CreateModel(reserve: 3, maxActive: 2);

            model.AdvanceCooldown(INITIAL_DELAY);

            Assert.That(model.GetActive(0), Is.EqualTo(0));
            Assert.That(model.TryLaunch(0f, out _), Is.True);
        }

        [Test]
        public void TryLaunch_StopsAtMaxActive()
        {
            HangarModel model = CreateModel(reserve: 5, maxActive: 2);

            Assert.That(model.TryLaunch(INITIAL_DELAY, out _), Is.True);
            Assert.That(model.TryLaunch(LAUNCH_INTERVAL, out _), Is.True);
            Assert.That(model.TryLaunch(LAUNCH_INTERVAL, out _), Is.False);
            Assert.That(model.GetActive(0), Is.EqualTo(2));
            Assert.That(model.GetReserve(0), Is.EqualTo(3));
        }

        [Test]
        public void SquadronLost_FastLauncherWaitsFiveSecondsFromTheLostLaunch()
        {
            var model = new HangarModel(new TestHangarData(new HangarBay(SquadronType.Delta7, 2, 1))
            {
                HangarLaunchInterval = 1f
            });
            model.TryLaunch(INITIAL_DELAY, out _);
            model.AdvanceCooldown(1f);

            model.SquadronLost(0);

            Assert.That(model.TryLaunch(3.9f, out _), Is.False);
            Assert.That(model.TryLaunch(0.2f, out _), Is.True);
            Assert.That(model.GetReserve(0), Is.EqualTo(0));
        }

        [Test]
        public void SquadronLost_LongLivedSquadronIsReplacedWithoutRestartingElapsedTimer()
        {
            HangarModel model = CreateModel(reserve: 2, maxActive: 1);
            model.TryLaunch(INITIAL_DELAY, out _);
            model.AdvanceCooldown(LAUNCH_INTERVAL);

            model.SquadronLost(0);

            Assert.That(model.TryLaunch(0f, out _), Is.True);
        }

        [Test]
        public void SquadronLost_DoesNotDelayAnotherBaysScheduledLaunch()
        {
            var model = new HangarModel(new TestHangarData(
                new HangarBay(SquadronType.XWing, 2, 1),
                new HangarBay(SquadronType.YWing, 2, 1)));
            Assert.That(model.TryLaunch(INITIAL_DELAY, out _), Is.True);
            model.AdvanceCooldown(LAUNCH_INTERVAL - 1f);

            model.SquadronLost(0);

            Assert.That(model.Cooldown, Is.EqualTo(1f));
            Assert.That(model.TryLaunch(1f, out int bay), Is.True);
            Assert.That(bay, Is.EqualTo(1));
        }

        [Test]
        public void TwoSlotBay_WaitsUntilOldestLaunchLeavesFiveSecondWindow()
        {
            var model = new HangarModel(new TestHangarData(new HangarBay(SquadronType.Delta7, 5, 2))
            {
                HangarLaunchInterval = 1f
            });
            Assert.That(model.TryLaunch(INITIAL_DELAY, out _), Is.True);
            Assert.That(model.TryLaunch(1f, out _), Is.True);

            model.SquadronLost(0);

            Assert.That(model.TryLaunch(3.9f, out _), Is.False);
            Assert.That(model.TryLaunch(0.2f, out _), Is.True);
        }

        [Test]
        public void AbilityLaunches_IgnoreTheRelaunchCooldown()
        {
            HangarModel model = CreateModel(reserve: 3, maxActive: 1);
            model.TryLaunch(INITIAL_DELAY, out _);
            model.SquadronLost(0);

            Assert.That(model.TryLaunchImmediately(out _), Is.True);
            model.SquadronLost(0);
            Assert.That(model.TryLaunchReplacement(out _), Is.True);
        }

        [Test]
        public void TryLaunch_EmptyReserveLaunchesNothing()
        {
            HangarModel model = CreateModel(reserve: 1, maxActive: 2);
            model.TryLaunch(INITIAL_DELAY, out _);
            model.SquadronLost(0);

            Assert.That(model.TryLaunch(LAUNCH_INTERVAL * 10f, out _), Is.False);
        }

        [Test]
        public void Shutdown_StopsLaunching()
        {
            HangarModel model = CreateModel(reserve: 4, maxActive: 2);

            model.Shutdown();

            Assert.That(model.TryLaunch(INITIAL_DELAY * 10f, out _), Is.False);
            Assert.That(model.IsOperational, Is.False);
        }

        [Test]
        public void DisableBay_StopsOnlyItsLaunches()
        {
            var model = new HangarModel(new TestHangarData(
                new HangarBay(SquadronType.XWing, 3, 1),
                new HangarBay(SquadronType.YWing, 3, 1),
                new HangarBay(SquadronType.AWing, 3, 1)));

            model.DisableBay(0);
            Assert.That(model.TryLaunch(INITIAL_DELAY, out int bay), Is.True);
            Assert.That(bay, Is.EqualTo(1));
            Assert.That(model.GetReserve(0), Is.EqualTo(3));
            model.DisableBay(1);
            Assert.That(model.TryLaunch(LAUNCH_INTERVAL, out bay), Is.True);
            Assert.That(bay, Is.EqualTo(2));
            Assert.That(model.IsOperational, Is.True);
        }

        [Test]
        public void DisableBay_AllDestroyedStopsLaunchingAndReplacement()
        {
            var model = new HangarModel(new TestHangarData(
                new HangarBay(SquadronType.XWing, 3, 1),
                new HangarBay(SquadronType.YWing, 3, 1)));
            model.TryLaunch(INITIAL_DELAY, out _);

            model.DisableBay(0);
            model.DisableBay(1);
            model.SquadronLost(0);

            Assert.That(model.TryLaunch(LAUNCH_INTERVAL, out _), Is.False);
            Assert.That(model.IsOperational, Is.False);
            Assert.That(model.GetReserve(0), Is.EqualTo(2));
            Assert.That(model.GetReserve(1), Is.EqualTo(3));
        }

        private static HangarModel CreateModel(int reserve, int maxActive) =>
            new HangarModel(new TestHangarData(new HangarBay(SquadronType.Delta7, reserve, maxActive)));

        [Test]
        public void PendingLaunchCount_UsesFreeSlotsAndStockOfOperationalBays()
        {
            var model = new HangarModel(new TestHangarData(
                new HangarBay(SquadronType.XWing, 6, 2),
                new HangarBay(SquadronType.YWing, 1, 2),
                new HangarBay(SquadronType.TIEFighter, 0, 0)));
            Assert.That(model.PendingLaunchCount, Is.EqualTo(3));

            model.TryLaunchImmediately(out _);
            Assert.That(model.PendingLaunchCount, Is.EqualTo(2));
            model.DisableBay(0);
            Assert.That(model.PendingLaunchCount, Is.EqualTo(1));
            model.TryLaunchImmediately(out _);
            Assert.That(model.PendingLaunchCount, Is.Zero);
            model.SquadronLost(1);
            Assert.That(model.PendingLaunchCount, Is.Zero, "An exhausted bay cannot fill its free slot.");

            model.EnableBay(0);
            Assert.That(model.PendingLaunchCount, Is.EqualTo(1));
            model.Shutdown();
            Assert.That(model.PendingLaunchCount, Is.Zero);
        }

        [Test]
        public void PendingLaunchCount_RestoredOverCapWingDoesNotSubtractOtherBays()
        {
            var model = new HangarModel(new TestHangarData(
                new HangarBay(SquadronType.XWing, 3, 1),
                new HangarBay(SquadronType.YWing, 3, 1)));
            model.AdoptLaunched(0);
            model.AdoptLaunched(0);
            Assert.That(model.PendingLaunchCount, Is.EqualTo(1));
        }

        [Test]
        public void Restore_LoadsReserveAndTimer_AdoptedSquadronsHoldTheirBay()
        {
            HangarModel model = CreateModel(reserve: 5, maxActive: 1);

            model.Restore(new[] { 2 }, 1f);
            model.AdoptLaunched(0);

            Assert.That(model.GetReserve(0), Is.EqualTo(2));
            Assert.That(model.Cooldown, Is.EqualTo(1f));
            Assert.That(model.TryLaunch(1f, out _), Is.False, "The bay's one active slot is taken by the adopted squadron.");
            model.SquadronLost(0);
            Assert.That(model.TryLaunch(3.9f, out _), Is.False, "An adopted squadron counts as just launched.");
            Assert.That(model.TryLaunch(0.2f, out int bay), Is.True);
            Assert.That(bay, Is.EqualTo(0));
            Assert.That(model.GetReserve(0), Is.EqualTo(1));
        }

        [Test]
        public void Restore_BayCountMismatch_Throws()
        {
            HangarModel model = CreateModel(reserve: 5, maxActive: 1);

            Assert.Throws<System.InvalidOperationException>(() => model.Restore(new[] { 1, 1 }, 0f));
        }

        [Test]
        public void HangarMaxActiveZero_DisablesAllLaunchesAndPendingCount()
        {
            var data = new TestHangarData(
                new HangarBay(SquadronType.XWing, 4, 2),
                new HangarBay(SquadronType.YWing, 2, 1))
            {
                HangarMaxActive = 0
            };
            var model = new HangarModel(data);

            Assert.That(model.PendingLaunchCount, Is.Zero);
            Assert.That(model.CanLaunchImmediately, Is.False);
            Assert.That(model.TryLaunch(INITIAL_DELAY, out _), Is.False);
            Assert.That(model.TryLaunchImmediately(out _), Is.False);
            Assert.That(model.CanLaunchReplacement, Is.False);
        }

        [Test]
        public void HangarMaxActiveOne_RotatesBaysOneAtATimeAsSquadronsDie()
        {
            var data = new TestHangarData(
                new HangarBay(SquadronType.Vulture, 4, 2),
                new HangarBay(SquadronType.DroidBomber, 2, 1),
                new HangarBay(SquadronType.Belbullab22, 2, 1))
            {
                HangarMaxActive = 1
            };
            var model = new HangarModel(data);

            Assert.That(model.PendingLaunchCount, Is.EqualTo(1));
            Assert.That(model.TryLaunch(INITIAL_DELAY, out int bay0), Is.True);
            Assert.That(bay0, Is.EqualTo(0));
            Assert.That(model.PendingLaunchCount, Is.Zero);
            Assert.That(model.TryLaunch(LAUNCH_INTERVAL, out _), Is.False);

            model.SquadronLost(0);
            Assert.That(model.PendingLaunchCount, Is.EqualTo(1));
            Assert.That(model.TryLaunch(LAUNCH_INTERVAL, out int bay1), Is.True);
            Assert.That(bay1, Is.EqualTo(1));
            Assert.That(model.TryLaunch(LAUNCH_INTERVAL, out _), Is.False);

            model.SquadronLost(1);
            Assert.That(model.TryLaunch(LAUNCH_INTERVAL, out int bay2), Is.True);
            Assert.That(bay2, Is.EqualTo(2));
        }

        private sealed class TestHangarData : IHangarData, IHealthData
        {
            public ShipClass ShipClass => ShipClass.Structure;
            public float Hull => 1000f;
            public float Shields => 0f;
            public float ShieldRegenerateValue => 0f;
            public float ShieldRegenerateDelay => 0f;
            public bool UsesHullHardPointBudget => false;
            public IReadOnlyList<HardPointHealth> HardPointHealth { get; } = new[]
            {
                JsonUtility.FromJson<HardPointHealth>($"{{\"hardPointType\":{(int)HardPointType.Hangar},\"health\":100,\"hullDamageMultiplier\":1}}")
            };
            public IReadOnlyList<HangarBay> HangarBays { get; }
            public int HangarMaxActive { get; set; } = -1;
            public float HangarInitialDelay => INITIAL_DELAY;
            public float HangarLaunchInterval { get; set; } = LAUNCH_INTERVAL;

            public TestHangarData(params HangarBay[] bays) => HangarBays = new List<HangarBay>(bays);
        }
    }
}
