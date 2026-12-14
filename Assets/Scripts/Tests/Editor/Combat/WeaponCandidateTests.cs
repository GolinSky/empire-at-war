using System;
using System.Collections.Generic;
using System.Reflection;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Services.Cheats;
using EmpireAtWar.Tests.Editor;
using EmpireAtWar.Utils;
using Utilities.ScriptUtils.Math;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Tests.Weapon
{
    [Category("Combat")]
    public sealed class WeaponCandidateTests
    {
        private const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;

        private readonly List<GameObject> _objects = new List<GameObject>();
        private CombatAttackCoordinator _coordinator;
        private WeaponComponent _weapon;
        private BoltShot _shot;
        private DebugRangeCircle _circle;

        [SetUp]
        public void SetUp()
        {
            _coordinator = new CombatAttackCoordinator();
            GameObject weaponObject = Track(new GameObject("Weapon"));
            _weapon = weaponObject.AddComponent<WeaponComponent>();
            _shot = weaponObject.AddComponent<BoltShot>();
            typeof(WeaponComponent).GetField("_attackCoordinator", PRIVATE_INSTANCE).SetValue(_weapon, _coordinator);
            typeof(WeaponComponent).GetField("_visionService", PRIVATE_INSTANCE)
                .SetValue(_weapon, new VisionService(TestPlayers.CreateDuel(), false, () => 0f));
            typeof(WeaponComponent).GetField("_viewTransform", PRIVATE_INSTANCE).SetValue(_weapon, weaponObject.transform);
        }

        [TearDown]
        public void TearDown()
        {
            if (_circle != null) _circle.Destroy();
            foreach (GameObject created in _objects)
                if (created != null) Object.DestroyImmediate(created);
            _objects.Clear();
            _coordinator.Dispose();
        }

        [TestCase(1)]
        [TestCase(174)]
        public void Tick_QueuesEveryReadyMountInOneFrame(int mountCount)
        {
            List<WeaponHardPoint> mounts = ConfigureMounts(mountCount);

            _weapon.Tick();

            TargetSelectionBatch batch = (TargetSelectionBatch)typeof(CombatAttackCoordinator)
                .GetField("_targetSelection", PRIVATE_INSTANCE).GetValue(_coordinator);
            Assert.That(batch.RequestCount, Is.EqualTo(mounts.Count));
        }

        [Test]
        public void NewContact_IdleMountsOpenWithinSpread_ReloadingMountIsNotDelayed()
        {
            List<WeaponHardPoint> mounts = ConfigureMounts(4);
            typeof(WeaponHardPoint).GetField("_turnEndTime", PRIVATE_INSTANCE)
                .SetValue(mounts[0], float.PositiveInfinity);
            Assert.That(mounts[0].IsBusy, Is.True);

            _weapon.AddTarget(Group(1), AttackType.Base);

            float[] retryAt = (float[])Field("_retryAt");
            Assert.That(retryAt[0], Is.Zero, "A busy mount fires the moment it is ready again.");
            for (int i = 1; i < retryAt.Length; i++)
                Assert.That(retryAt[i], Is.InRange(Time.time, Time.time + WeaponComponent.OPENING_SPREAD));
        }

        [Test]
        public void HardPointApproach_UsesPlanarMountRangeAndFocusedTarget()
        {
            List<WeaponHardPoint> mounts = ConfigureMounts(1);
            mounts[0].transform.position = Vector3.left * 10f;
            TargetGroup group = Group(2);
            group.Units[0].Transform.position = new Vector3(120f, 600f, 0f);
            group.Units[1].Transform.position = new Vector3(80f, 600f, 0f);
            TargetGroup focused = new TargetGroup(group.TargetHealth, new HealthFacadeStub(), group.Units[0],
                group.TargetEntity);

            Assert.That(_weapon.TryGetHardPointApproach(group, out Vector3 offset), Is.True);
            Assert.That(offset, Is.EqualTo(Vector3.zero));
            Assert.That(_weapon.TryGetHardPointApproach(focused, out offset), Is.True);
            Assert.That(offset.x, Is.EqualTo(35f).Within(0.001f));
            Assert.That(offset.y, Is.Zero);
            Assert.That(offset.z, Is.Zero);
        }

        [Test]
        public void NoEligibleTargets_DelaysOnlyThatMount()
        {
            List<WeaponHardPoint> mounts = ConfigureMounts(2);
            _weapon.CommitTargetSelection(mounts[0], _weapon.TargetVersion,
                new WeaponTargetSelectionJob.Result { CandidateIndex = -1, NearestDistance = float.PositiveInfinity },
                null, null, 0);

            _weapon.Tick();

            TargetSelectionBatch batch = (TargetSelectionBatch)typeof(CombatAttackCoordinator)
                .GetField("_targetSelection", PRIVATE_INSTANCE).GetValue(_coordinator);
            Assert.That(batch.RequestCount, Is.EqualTo(1));
        }

        [Test]
        public void ApplyTargetSelection_RebuiltCandidates_FallsBackBeforeReadingCapturedGroupIndex()
        {
            ConfigureMounts(1);
            TargetGroup group = Group(1);
            group.Units[0].Transform.position = Vector3.forward * 10f;
            _weapon.AddTarget(group, AttackType.Base);
            SkipOpeningSpread();
            _weapon.Tick();
            TargetSelectionBatch batch = (TargetSelectionBatch)typeof(CombatAttackCoordinator)
                .GetField("_targetSelection", PRIVATE_INSTANCE).GetValue(_coordinator);
            typeof(TargetSelectionBatch).GetMethod("CaptureTargetSelections", PRIVATE_INSTANCE).Invoke(batch, null);
            System.Collections.IList requests = (System.Collections.IList)typeof(TargetSelectionBatch)
                .GetField("_targetSelectionRequests", PRIVATE_INSTANCE).GetValue(batch);
            object capturedRequest = requests[0];
            Assert.That(_weapon.CandidateGroupCount, Is.EqualTo(1));

            ((HealthStub)group.TargetHealth).Destroy();
            Invoke("EnsureCandidates");
            Assert.That(_weapon.CandidateGroupCount, Is.Zero);

            Assert.DoesNotThrow(() => typeof(TargetSelectionBatch)
                .GetMethod("ApplyTargetSelection", PRIVATE_INSTANCE).Invoke(batch, new object[]
                {
                    capturedRequest, new WeaponTargetSelectionJob.Result { CandidateIndex = 0 }
                }));
            Assert.That(((float[])Field("_retryAt"))[0], Is.GreaterThan(Time.time));
            Assert.That(_coordinator.PendingSequences, Is.Zero);
        }

        [Test]
        public void CanAcquire_DestroyedTarget_DoesNotReadDestroyedTransform()
        {
            TargetGroup group = Group(1);
            ((HealthStub)group.TargetHealth).Destroy();
            Object.DestroyImmediate(group.Units[0].Transform.gameObject);

            bool canAcquire = (bool)typeof(WeaponComponent).GetMethod("CanAcquire", PRIVATE_INSTANCE)
                .Invoke(_weapon, new object[] { group });

            Assert.That(canAcquire, Is.False);
        }

        [Test]
        public void TurnedSalvo_DestroyedTarget_DoesNotReadDestroyedTransform()
        {
            WeaponHardPoint mount = ConfigureMounts(1)[0];
            TargetGroup group = Group(1);
            HardPointStub target = (HardPointStub)group.Units[0];
            target.Transform.position = Vector3.right * 10f;
            typeof(WeaponComponent).GetMethod("Engage", PRIVATE_INSTANCE)
                .Invoke(_weapon, new object[] { mount, group, target });
            System.Collections.IList salvos = (System.Collections.IList)Field("_turningSalvos");
            Assert.That(salvos.Count, Is.EqualTo(1));
            object salvo = salvos[0];
            salvo.GetType().GetField("FireTime").SetValue(salvo, float.NegativeInfinity);
            salvos[0] = salvo;
            ((HealthStub)group.TargetHealth).Destroy();
            Object.DestroyImmediate(target.Transform.gameObject);

            Assert.DoesNotThrow(() => Invoke("FireTurnedSalvos"));
            Assert.That(_coordinator.PendingSequences, Is.Zero);
            Assert.That(salvos.Count, Is.Zero);
        }

        [Test]
        public void TurnedSalvo_DoesNotFireAtRespawnedTarget()
        {
            WeaponHardPoint mount = ConfigureMounts(1)[0];
            TargetGroup group = Group(1);
            HardPointStub target = (HardPointStub)group.Units[0];
            target.Transform.position = Vector3.right * 10f;
            typeof(WeaponComponent).GetMethod("Engage", PRIVATE_INSTANCE)
                .Invoke(_weapon, new object[] { mount, group, target });
            System.Collections.IList salvos = (System.Collections.IList)Field("_turningSalvos");
            Assert.That(salvos.Count, Is.EqualTo(1));
            object salvo = salvos[0];
            salvo.GetType().GetField("FireTime").SetValue(salvo, float.NegativeInfinity);
            salvos[0] = salvo;
            target.Generation++;

            Assert.DoesNotThrow(() => Invoke("FireTurnedSalvos"));
            Assert.That(_coordinator.PendingSequences, Is.Zero);
            Assert.That(salvos.Count, Is.Zero);
        }

        [Test]
        public void Torpedo_RejectedShotDoesNotConsumeAttackRun()
        {
            ConfigureMounts(0);
            FighterTorpedoHardPoint mount = Track(new GameObject("Torpedo")).AddComponent<FighterTorpedoHardPoint>();
            CombatModifiers modifiers = new CombatModifiers();
            modifiers.SetCloaked(true);
            mount.SetData(Profile(), 100f, 0f, _weapon, _coordinator, modifiers, null, null, null);
            typeof(FighterTorpedoHardPoint).GetField("_attackRuns", PRIVATE_INSTANCE)
                .SetValue(mount, new AttackRunStub());
            TargetGroup group = Group(1);

            mount.Attack(group, group.Units[0]);

            Assert.That(typeof(FighterTorpedoHardPoint).GetField("_firedRun", PRIVATE_INSTANCE).GetValue(mount), Is.Zero);
            Assert.That(mount.CanEngage(ShipClass.Fighter), Is.False);
            Assert.That(mount.CanEngage(ShipClass.Capital), Is.True);
        }

        [Test]
        public void Torpedo_CanStartSalvoOnlyOnFreshAttackRun()
        {
            FighterTorpedoHardPoint mount = Track(new GameObject("Torpedo")).AddComponent<FighterTorpedoHardPoint>();
            AttackRunCounter runs = new AttackRunCounter();
            typeof(FighterTorpedoHardPoint).GetField("_attackRuns", PRIVATE_INSTANCE).SetValue(mount, runs);

            Assert.That(mount.CanStartSalvo, Is.False, "No attack run outside an engagement.");

            runs.Run = 1;
            Assert.That(mount.CanStartSalvo, Is.True);

            typeof(FighterTorpedoHardPoint).GetField("_firedRun", PRIVATE_INSTANCE).SetValue(mount, 1);
            Assert.That(mount.CanStartSalvo, Is.False, "The run already fired its torpedo.");

            runs.Run = 2;
            Assert.That(mount.CanStartSalvo, Is.True);
        }

        [TestCase(DamageType.Ion)]
        [TestCase(DamageType.IonCannon)]
        public void IonMount_DoesNotAcquireStrikecraft(DamageType damageType)
        {
            WeaponHardPoint mount = Track(new GameObject("Ion")).AddComponent<WeaponHardPoint>();
            mount.SetData(Profile(damageType), 100f, 0f, null, null, new CombatModifiers(), null, null, null);
            Assert.That(mount.CanEngage(ShipClass.Fighter), Is.False);
            Assert.That(mount.CanEngage(ShipClass.Bomber), Is.False);
            Assert.That(mount.CanEngage(ShipClass.Interceptor), Is.False);
            Assert.That(mount.CanEngage(ShipClass.Capital), Is.True);
        }

        [Test]
        public void GetFiringTurnAngle_FrigateUsesMainBatteryAndRecoversAfterDamage()
        {
            List<WeaponHardPoint> mounts = ConfigureMounts(2);
            WeaponHardPoint main = mounts[0];
            WeaponHardPoint secondary = mounts[1];
            main.transform.SetParent(_weapon.transform);
            secondary.transform.SetParent(_weapon.transform);
            SetYawArc(main, -10f, 10f);
            SetYawArc(secondary, 69f, 99f);
            typeof(WeaponComponent).GetField("_attackerClass", PRIVATE_INSTANCE).SetValue(_weapon, ShipClass.Frigate);
            typeof(WeaponReach).GetField("_facingWeights", PRIVATE_INSTANCE).SetValue(_weapon.Reach, new[] { 1, 100 });
            typeof(WeaponHardPoint).GetField("mainBattery", PRIVATE_INSTANCE).SetValue(main, true);
            typeof(HardPoint).GetField("spawnDestroyedExplosion", PRIVATE_INSTANCE).SetValue(main, false);
            CombatModifiers modifiers = (CombatModifiers)Field("_modifiers");
            TargetGroup group = Group(1);
            group.Units[0].Transform.position = Vector3.forward * 50f;

            Assert.That(_weapon.GetFiringTurnAngle(group.TargetEntity, Vector3.zero), Is.Zero);

            main.UpdateData(0f);
            Assert.That(_weapon.GetFiringTurnAngle(group.TargetEntity, Vector3.zero), Is.EqualTo(-70f));

            modifiers.SetMainBatteries(true, 0.5f);
            Assert.That(_weapon.GetFiringTurnAngle(group.TargetEntity, Vector3.zero), Is.Zero);

            main.UpdateData(1f);
            Assert.That(_weapon.GetFiringTurnAngle(group.TargetEntity, Vector3.zero), Is.Zero);
            modifiers.SetMainBatteries(false, 1f);
            Assert.That(_weapon.GetFiringTurnAngle(group.TargetEntity, Vector3.zero), Is.Zero);
        }

        [Test]
        public void MainBatteryReaches_MeasuresAftMainsBowOnNotAtTheCurrentBroadsideHeading()
        {
            List<WeaponHardPoint> mounts = ConfigureMounts(2);
            WeaponHardPoint main = mounts[0];
            WeaponHardPoint secondary = mounts[1];
            main.transform.SetParent(_weapon.transform);
            secondary.transform.SetParent(_weapon.transform);
            main.transform.localPosition = Vector3.back * 40f;
            typeof(WeaponHardPoint).GetField("mainBattery", PRIVATE_INSTANCE).SetValue(main, true);
            typeof(HardPoint).GetField("spawnDestroyedExplosion", PRIVATE_INSTANCE).SetValue(main, false);
            // Turned abeam, the aft main already reaches the target; bow-on it sits 40 units further away.
            _weapon.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            TargetGroup group = Group(1);
            group.Units[0].Transform.position = Vector3.forward * 80f;

            Assert.That(_weapon.MainBatteryReaches(group.TargetEntity, 0f, 1f, false), Is.False);
            Assert.That(_weapon.MainBatteryReaches(group.TargetEntity, 0f, 1.25f, false), Is.True);

            group.Units[0].Transform.position = Vector3.forward * 50f;
            Assert.That(_weapon.MainBatteryReaches(group.TargetEntity, 0f, 1f, false), Is.True);

            group.Units[0].Transform.position = Vector3.forward * 80f;
            main.UpdateData(0f);
            Assert.That(_weapon.MainBatteryReaches(group.TargetEntity, 0f, 1f, false), Is.True,
                "Without a live main battery the secondaries' reach decides.");
        }

        [Test]
        public void MainBatteryReaches_NeedsEveryBearingMainInRange_AndSkipsMainsThatCannotHelp()
        {
            const float CONTACT_DISTANCE = 30f;
            List<WeaponHardPoint> mounts = ConfigureMounts(4);
            WeaponHardPoint forward = mounts[0];
            WeaponHardPoint aft = mounts[1];
            WeaponHardPoint stern = mounts[2];
            WeaponHardPoint farAft = mounts[3];
            foreach (WeaponHardPoint mount in mounts)
            {
                mount.transform.SetParent(_weapon.transform);
                typeof(WeaponHardPoint).GetField("mainBattery", PRIVATE_INSTANCE).SetValue(mount, true);
                typeof(HardPoint).GetField("spawnDestroyedExplosion", PRIVATE_INSTANCE).SetValue(mount, false);
            }
            forward.transform.localPosition = Vector3.forward * 20f;
            aft.transform.localPosition = Vector3.back * 40f;
            // Rear-facing arc: bow-on it can never bear, so closing in cannot help it.
            stern.transform.localPosition = Vector3.back * 60f;
            SetYawArc(stern, 135f, 180f);
            // So far aft that even hull to hull it stays out of range: closing in cannot help it either.
            farAft.transform.localPosition = Vector3.back * 250f;
            TargetGroup group = Group(1);
            group.Units[0].Transform.position = Vector3.forward * 90f;

            Assert.That(_weapon.MainBatteryReaches(group.TargetEntity, CONTACT_DISTANCE, 1f, false), Is.False,
                "The forward main reaches but the aft main is still short: keep closing.");

            group.Units[0].Transform.position = Vector3.forward * 55f;
            Assert.That(_weapon.MainBatteryReaches(group.TargetEntity, CONTACT_DISTANCE, 1f, false), Is.True,
                "Both mains that can reach do; the stern and far-aft mains do not block the hold.");
        }

        [Test]
        public void MainBatteryReaches_WhileHolding_NeedsHalfTheBearingMainWeightInRange()
        {
            const float CONTACT_DISTANCE = 30f;
            List<WeaponHardPoint> mounts = ConfigureMounts(3);
            foreach (WeaponHardPoint mount in mounts)
            {
                mount.transform.SetParent(_weapon.transform);
                typeof(WeaponHardPoint).GetField("mainBattery", PRIVATE_INSTANCE).SetValue(mount, true);
                typeof(HardPoint).GetField("spawnDestroyedExplosion", PRIVATE_INSTANCE).SetValue(mount, false);
            }
            mounts[0].transform.localPosition = Vector3.forward * 20f;
            mounts[1].transform.localPosition = Vector3.back * 40f;
            mounts[2].transform.localPosition = Vector3.back * 40f;
            TargetGroup group = Group(1);
            // The forward main reaches; both aft mains are short but would reach hull to hull.
            group.Units[0].Transform.position = Vector3.forward * 90f;
            FieldInfo weights = typeof(WeaponReach).GetField("_facingWeights", PRIVATE_INSTANCE);

            weights.SetValue(_weapon.Reach, new[] { 2, 1, 1 });
            Assert.That(_weapon.MainBatteryReaches(group.TargetEntity, CONTACT_DISTANCE, 1f, false), Is.False,
                "A ship not yet holding still needs every bearing main in range.");
            Assert.That(_weapon.MainBatteryReaches(group.TargetEntity, CONTACT_DISTANCE, 1f, true), Is.True,
                "Half of the bearing main weight in reach keeps a holding ship holding.");

            weights.SetValue(_weapon.Reach, new[] { 1, 1, 1 });
            Assert.That(_weapon.MainBatteryReaches(group.TargetEntity, CONTACT_DISTANCE, 1f, true), Is.False,
                "Below half of the bearing main weight, a holding ship closes in again.");
        }

        // Battle 2026-12-05: a Mandator stopped at hull contact with a station; its aft mains stayed short even there,
        // so it never counted as in reach and side-stepped around the station, turning in place for every retry.
        [Test]
        public void MainBatteryReaches_WhenEveryMainStaysShortEvenAtContact_DoesNotHoldTheShipBack()
        {
            const float CONTACT_DISTANCE = 30f;
            List<WeaponHardPoint> mounts = ConfigureMounts(2);
            foreach (WeaponHardPoint mount in mounts)
            {
                mount.transform.SetParent(_weapon.transform);
                mount.transform.localPosition = Vector3.back * 150f;
                typeof(WeaponHardPoint).GetField("mainBattery", PRIVATE_INSTANCE).SetValue(mount, true);
                typeof(HardPoint).GetField("spawnDestroyedExplosion", PRIVATE_INSTANCE).SetValue(mount, false);
            }
            TargetGroup group = Group(1);
            group.Units[0].Transform.position = Vector3.forward * 40f;

            Assert.That(_weapon.MainBatteryReaches(group.TargetEntity, CONTACT_DISTANCE, 1f, false), Is.True,
                "Closing in cannot bring these mains into range, so they must not keep the ship approaching.");
        }

        // Battle 2026-12-14: Mediator and Nebula (no main battery) stopped at the edge of reach with under half their
        // guns in range and turned broadside to pull the aft mounts in.
        [Test]
        public void MainBatteryReaches_WithoutMains_ClosesUntilHalfTheGunWeightReachesBowOn()
        {
            List<WeaponHardPoint> mounts = ConfigureMounts(3);
            foreach (WeaponHardPoint mount in mounts)
            {
                mount.transform.SetParent(_weapon.transform);
            }
            mounts[0].transform.localPosition = Vector3.forward * 20f;
            mounts[1].transform.localPosition = Vector3.back * 18f;
            mounts[2].transform.localPosition = Vector3.back * 18f;
            // Turned abeam every mount is in range; bow-on the two aft mounts sit 18 units further away.
            _weapon.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            TargetGroup group = Group(1);
            group.Units[0].Transform.position = Vector3.forward * 95f;
            FieldInfo weights = typeof(WeaponReach).GetField("_facingWeights", PRIVATE_INSTANCE);

            Assert.That(_weapon.MainBatteryReaches(group.TargetEntity, 0f, 1f, false), Is.False,
                "A third of the gun weight reaches bow-on: keep closing.");
            Assert.That(_weapon.MainBatteryReaches(group.TargetEntity, 0f, 1f, true), Is.True,
                "A third of the gun weight keeps a holding ship holding.");

            weights.SetValue(_weapon.Reach, new[] { 2, 1, 1 });
            Assert.That(_weapon.MainBatteryReaches(group.TargetEntity, 0f, 1f, false), Is.True,
                "Half of the gun weight reaches bow-on.");

            weights.SetValue(_weapon.Reach, new[] { 1, 1, 1 });
            group.Units[0].Transform.position = Vector3.forward * 81f;
            Assert.That(_weapon.MainBatteryReaches(group.TargetEntity, 0f, 1f, false), Is.True,
                "Close enough for the aft mounts bow-on.");
        }

        [Test]
        public void MainBatteryReaches_WithoutMains_GunsShortFromTheStopPointDoNotKeepTheShipClosing()
        {
            List<WeaponHardPoint> mounts = ConfigureMounts(3);
            foreach (WeaponHardPoint mount in mounts)
            {
                mount.transform.SetParent(_weapon.transform);
            }
            mounts[0].transform.localPosition = Vector3.forward * 20f;
            // So far aft that they stay short even from the stop point (0.8 of the engagement range).
            mounts[1].transform.localPosition = Vector3.back * 60f;
            mounts[2].transform.localPosition = Vector3.back * 60f;
            TargetGroup group = Group(1);
            group.Units[0].Transform.position = Vector3.forward * 95f;

            Assert.That(_weapon.MainBatteryReaches(group.TargetEntity, 0f, 1f, false), Is.True,
                "Only the forward mount can reach from the stop point, and it does.");
        }

        private List<WeaponHardPoint> ConfigureMounts(int count, TargetPreference preference = TargetPreference.Any)
        {
            CombatModifiers modifiers = new CombatModifiers();
            typeof(WeaponComponent).GetField("_modifiers", PRIVATE_INSTANCE).SetValue(_weapon, modifiers);
            WeaponModel model = new WeaponModel(new Dictionary<(DamageType, ShipClass), float>());
            Dictionary<ShipClass, float> engagementRanges = new Dictionary<ShipClass, float>();
            foreach (ShipClass shipClass in (ShipClass[])Enum.GetValues(typeof(ShipClass)))
            {
                engagementRanges.Add(shipClass, 100f);
            }
            model.SetRanges(100f, engagementRanges);
            typeof(WeaponComponent).BaseType.GetMethod("SetModel", PRIVATE_INSTANCE)
                .Invoke(_weapon, new object[] { model });
            _circle = new DebugRangeCircle(new RangeDebugModel(), new SelectionModel(), null, "TestRange", Color.red, 0);
            typeof(WeaponComponent).GetField("_attackRangeCircle", PRIVATE_INSTANCE).SetValue(_weapon, _circle);
            typeof(WeaponComponent).GetField("_viewTransform", PRIVATE_INSTANCE).SetValue(_weapon, _weapon.transform);
            List<WeaponHardPoint> mounts = new List<WeaponHardPoint>();
            for (int i = 0; i < count; i++)
            {
                WeaponHardPoint mount = Track(new GameObject("Mount")).AddComponent<WeaponHardPoint>();
                SetYawArc(mount, -180f, 180f);
                mount.SetData(Profile(preference: preference), 100f, 0f, _weapon, _coordinator, modifiers,
                    null, null, null);
                object timer = typeof(WeaponHardPoint).GetField("_reloadTimer", PRIVATE_INSTANCE).GetValue(mount);
                timer.GetType().GetField("_timer", PRIVATE_INSTANCE).SetValue(timer, float.NegativeInfinity);
                mounts.Add(mount);
            }
            typeof(WeaponComponent).GetField("hardPoints", PRIVATE_INSTANCE).SetValue(_weapon, mounts);
            typeof(WeaponComponent).GetField("_retryAt", PRIVATE_INSTANCE).SetValue(_weapon, new float[count]);
            typeof(WeaponComponent).GetField("_engagedGroups", PRIVATE_INSTANCE)
                .SetValue(_weapon, new TargetGroup[count]);
            int[] facingWeights = new int[count];
            for (int i = 0; i < count; i++) facingWeights[i] = 1;
            typeof(WeaponReach).GetField("_facingWeights", PRIVATE_INSTANCE).SetValue(_weapon.Reach, facingWeights);
            _coordinator.Register(_weapon);
            return mounts;
        }

        // Idle mounts wait a random part of the opening spread after a target change; tests fire at once.
        private void SkipOpeningSpread()
        {
            float[] retryAt = (float[])Field("_retryAt");
            Array.Clear(retryAt, 0, retryAt.Length);
            // The first tick's ships-near refresh is a target change too and would spread the mounts again.
            typeof(WeaponComponent).GetField("_groupSortAt", PRIVATE_INSTANCE)
                .SetValue(_weapon, float.PositiveInfinity);
        }

        private static void SetYawArc(WeaponHardPoint mount, float min, float max)
        {
            FloatRange arc = new FloatRange();
            typeof(Range<float>).GetProperty("Min").GetSetMethod(true).Invoke(arc, new object[] { min });
            typeof(Range<float>).GetProperty("Max").GetSetMethod(true).Invoke(arc, new object[] { max });
            mount.SetData(arc);
        }

        private WeaponProfile Profile(DamageType damageType = DamageType.Laser,
            TargetPreference preference = TargetPreference.Any) =>
            new WeaponProfile(WeaponType.Laser, "Test", WeaponFamily.Laser, damageType, 1f, 1, 0f, 1f, 100f,
                false, false, _shot, 100f, Color.white, Vector3.one, false, false, default, default, 45f, preference);

        private sealed class AttackRunStub : IFighterAttackRunObserver
        {
            public int GetAttackRun(int fighterIndex) => 1;
        }

        private sealed class AttackRunCounter : IFighterAttackRunObserver
        {
            public int Run;
            public int GetAttackRun(int fighterIndex) => Run;
        }

        [Test]
        public void HeavyGuns_SkipStrikecraftWhileFightingShipsUnlessOrdered()
        {
            WeaponHardPoint heavy = ConfigureMounts(1, TargetPreference.Ships)[0];
            WeaponHardPoint laser = Track(new GameObject("Laser")).AddComponent<WeaponHardPoint>();
            laser.SetData(Profile(preference: TargetPreference.Strikecraft), 100f, 0f, _weapon, _coordinator,
                (CombatModifiers)Field("_modifiers"), null, null, null);
            TargetGroup ship = Group(1);
            TargetGroup squadron = Group(1, ShipClass.Bomber);
            squadron.Units[0].Transform.position = Vector3.forward * 10f;
            // Well beyond the 100-unit weapon range.
            ship.Units[0].Transform.position = Vector3.forward * 1000f;
            _weapon.AddTarget(squadron, AttackType.Base);
            _weapon.AddTarget(ship, AttackType.Base);
            Invoke("RefreshShipsNear");
            Assert.That(_weapon.IgnoresStrikecraft(heavy), Is.False, "No ship near: heavy guns still fall back.");

            ship.Units[0].Transform.position = Vector3.forward * 50f;
            Invoke("RefreshShipsNear");
            Assert.That(_weapon.IgnoresStrikecraft(heavy), Is.True, "A ship near keeps heavy guns on ships.");
            Assert.That(_weapon.IgnoresStrikecraft(laser), Is.False, "Lasers stay on strikecraft.");

            ship.Units[0].Transform.position = Vector3.forward * 1000f;
            Invoke("RefreshShipsNear");
            _weapon.AddTarget(ship, AttackType.MainTarget);
            Assert.That(_weapon.IgnoresStrikecraft(heavy), Is.True, "Fighting a ship keeps heavy guns on ships.");

            _weapon.AddTarget(squadron, AttackType.MainTarget);
            ship.Units[0].Transform.position = Vector3.forward * 50f;
            Invoke("RefreshShipsNear");
            Assert.That(_weapon.IgnoresStrikecraft(heavy), Is.True, "An automatic squadron pick does not open heavy guns.");
            Assert.That(_weapon.GetSelectionPreference(heavy), Is.EqualTo(TargetPreference.Ships));

            _weapon.AddTarget(squadron, AttackType.OrderedTarget);
            Assert.That(_weapon.IgnoresStrikecraft(heavy), Is.False, "A direct order on strikecraft opens every gun.");
            Assert.That(_weapon.GetSelectionPreference(heavy), Is.EqualTo(TargetPreference.Any));
            Assert.That(_weapon.GetSelectionPreference(laser), Is.EqualTo(TargetPreference.Strikecraft));

            _weapon.ResetTarget();
            Assert.That(_weapon.IgnoresStrikecraft(heavy), Is.True);
        }

        // 2026-11-27 Player.log: an ordered main target destroyed before the candidate rebuild left the order flag set
        // with no main target, so every target selection batch threw in IsStrikecraftOrdered.
        [Test]
        public void DestroyedOrderedMainTarget_ClearsTheOrder()
        {
            WeaponHardPoint heavy = ConfigureMounts(1, TargetPreference.Ships)[0];
            TargetGroup squadron = Group(1, ShipClass.Bomber);
            squadron.Units[0].Transform.position = Vector3.forward * 10f;
            _weapon.AddTarget(squadron, AttackType.OrderedTarget);
            Assert.That(_weapon.GetSelectionPreference(heavy), Is.EqualTo(TargetPreference.Any));

            ((HealthStub)squadron.TargetHealth).Destroy();
            Invoke("EnsureCandidates");

            Assert.That(_weapon.GetSelectionPreference(heavy), Is.EqualTo(TargetPreference.Ships));
            Assert.That(_weapon.IgnoresStrikecraft(heavy), Is.False);
        }

        // One throwing request must not stay queued: it was re-run every frame and froze target selection for every
        // weapon until the match ended. The exception itself still surfaces.
        [Test]
        public void TargetSelectionBatch_ThrowingRequest_IsNotReplayed()
        {
            ConfigureMounts(1, TargetPreference.Ships);
            TargetGroup group = Group(1);
            group.Units[0].Transform.position = Vector3.forward * 10f;
            _weapon.AddTarget(group, AttackType.Base);
            // Corrupt state on purpose: an order flag with no main target makes the selection read throw.
            typeof(WeaponTargets).GetField("_mainIsOrdered", PRIVATE_INSTANCE).SetValue(_weapon.Targets, true);
            SkipOpeningSpread();
            _weapon.Tick();
            TargetSelectionBatch batch = (TargetSelectionBatch)typeof(CombatAttackCoordinator)
                .GetField("_targetSelection", PRIVATE_INSTANCE).GetValue(_coordinator);
            Assert.That(batch.RequestCount, Is.EqualTo(1));

            Assert.Throws<NullReferenceException>(() => batch.Process());

            Assert.That(batch.RequestCount, Is.Zero, "The failed request is dropped; the weapon queues a new one.");
        }

        // Spread fire puts a group holding more than an even share of the ship's guns in the doomed tier: guns take it
        // only when nothing else of their preference is in reach (WeaponTargetSelectionJob.MatchesPass).
        [Test]
        public void SpreadFire_GroupOverItsShareOfTheShipsGunsIsSkippedLikeADoomedOne()
        {
            ConfigureMounts(4);
            TargetGroup crowded = Group(1);
            TargetGroup open = Group(1);
            TargetGroup far = Group(1);
            _weapon.AddTarget(crowded, AttackType.Base);
            _weapon.AddTarget(open, AttackType.Base);
            _weapon.AddTarget(far, AttackType.Base);
            TargetGroup[] engaged = (TargetGroup[])Field("_engagedGroups");
            // 4 guns over 3 enemies: a share is 2 guns. Three guns already fire at one enemy.
            engaged[0] = crowded;
            engaged[1] = crowded;
            engaged[2] = crowded;
            MethodInfo isDoomed = typeof(WeaponComponent).GetMethod("IsDoomed", PRIVATE_INSTANCE);
            bool IsDoomed(TargetGroup group) => (bool)isDoomed.Invoke(_weapon, new object[] { group });

            Assert.That(IsDoomed(crowded), Is.False, "Without spread fire every gun may join one target.");
            _weapon.SetSpreadFire(true);
            Assert.That(IsDoomed(crowded), Is.True);
            Assert.That(IsDoomed(open), Is.False);

            engaged[2] = open;
            Assert.That(IsDoomed(crowded), Is.False, "An even share is not crowded.");

            _weapon.AddTarget(crowded, AttackType.MainTarget);
            engaged[2] = crowded;
            Assert.That(IsDoomed(crowded), Is.False, "A main target is never skipped.");
            _weapon.SetSpreadFire(false);
        }

        [Test]
        public void AddBaseTarget_SplicesNewestContactAfterMainLikeARebuild()
        {
            TargetGroup first = Group(2);
            TargetGroup main = Group(2);
            TargetGroup newest = Group(3);
            _weapon.AddTarget(first, AttackType.Base);
            _weapon.AddTarget(main, AttackType.MainTarget);
            Invoke("EnsureCandidates");

            _weapon.AddTarget(newest, AttackType.Base);
            List<(TargetGroup, IHardPointTarget)> spliced = Candidates();
            Invoke("RebuildCandidates");

            Assert.That(spliced, Is.EqualTo(Candidates()));
            Assert.That(spliced[2].Item1, Is.SameAs(newest));
        }

        [Test]
        public void MainTargetSwitches_KeepRebuildOrderWithoutRebuilding()
        {
            TargetGroup first = Group(2);
            TargetGroup second = Group(3);
            TargetGroup newMain = Group(2);
            _weapon.AddTarget(first, AttackType.Base);
            _weapon.AddTarget(second, AttackType.Base);
            Invoke("EnsureCandidates");

            // A new main target, then a listed group as main, then no main.
            _weapon.AddTarget(newMain, AttackType.MainTarget);
            AssertMatchesRebuild();
            _weapon.AddTarget(first, AttackType.MainTarget);
            AssertMatchesRebuild();
            _weapon.ResetTarget();
            AssertMatchesRebuild();
        }

        [Test]
        public void ListedGroups_SortNearestFirstBehindTheMainTarget()
        {
            TargetGroup far = Group(1);
            TargetGroup near = Group(2);
            TargetGroup main = Group(1);
            far.Units[0].Transform.position = new Vector3(0f, 0f, 50f);
            near.Units[0].Transform.position = new Vector3(0f, 0f, 10f);
            main.Units[0].Transform.position = new Vector3(0f, 0f, 90f);
            _weapon.AddTarget(far, AttackType.Base);
            _weapon.AddTarget(near, AttackType.Base);
            _weapon.AddTarget(main, AttackType.MainTarget);
            Invoke("EnsureCandidates");

            Invoke("SortListedGroupsByDistance");

            Assert.That(_weapon.Candidates.Groups, Is.EqualTo(new[] { main, near, far, main }));
            AssertMatchesRebuild();
        }

        [Test]
        public void ListedGroups_DestroyedTargetSortsLastWithoutReadingItsTransform()
        {
            TargetGroup dead = Group(1);
            TargetGroup far = Group(1);
            TargetGroup near = Group(1);
            far.Units[0].Transform.position = new Vector3(0f, 0f, 50f);
            near.Units[0].Transform.position = new Vector3(0f, 0f, 10f);
            _weapon.AddTarget(far, AttackType.Base);
            _weapon.AddTarget(dead, AttackType.Base);
            _weapon.AddTarget(near, AttackType.Base);
            Invoke("EnsureCandidates");
            ((HealthStub)dead.TargetHealth).Destroy();
            Object.DestroyImmediate(dead.Units[0].Transform.gameObject);

            Assert.DoesNotThrow(() => Invoke("SortListedGroupsByDistance"));
            Assert.That(_weapon.Candidates.Groups, Is.EqualTo(new[] { near, far, dead }));
        }

        private void AssertMatchesRebuild()
        {
            Assert.That(IsDirty(), Is.False);
            List<(TargetGroup, IHardPointTarget)> switched = Candidates();
            Invoke("RebuildCandidates");
            Assert.That(switched, Is.EqualTo(Candidates()));
        }

        [Test]
        public void TargetDestroyed_RebuildsOnlyOnceHalfTheGroupsAreDead()
        {
            HealthStub[] healths = new HealthStub[4];
            for (int i = 0; i < healths.Length; i++)
            {
                healths[i] = new HealthStub(Units(1));
                _weapon.AddTarget(new TargetGroup(healths[i], null, HardPointType.Any, null), AttackType.Base);
            }

            Assert.That(IsDirty(), Is.False);
            healths[0].Destroy();
            Assert.That(IsDirty(), Is.False);
            healths[1].Destroy();
            Assert.That(IsDirty(), Is.True);
        }

        [Test]
        public void RespawnedTarget_IsListedAgainAfterItsGroupDied()
        {
            HealthStub health = new HealthStub(Units(1));
            HealthFacadeStub facade = new HealthFacadeStub();
            _weapon.AddTarget(new TargetGroup(health, facade, HardPointType.Any, null), AttackType.Base);
            _weapon.AddTarget(Group(1), AttackType.Base);
            _weapon.AddTarget(Group(1), AttackType.Base);

            health.Destroy();
            health.Respawn();

            Assert.That(_weapon.HasTarget(facade), Is.False);
            TargetGroup respawned = new TargetGroup(health, facade, HardPointType.Any, null);
            _weapon.AddTarget(respawned, AttackType.Base);
            Assert.That(_weapon.Targets.Listed.Contains(respawned), Is.True);
        }

        // Online clients build every target with one shared no-damage facade; each target must still be listed.
        [Test]
        public void TargetsSharingAHealthFacade_AreAllListed()
        {
            HealthFacadeStub shared = new HealthFacadeStub();
            TargetGroup first = new TargetGroup(new HealthStub(Units(1)), shared, HardPointType.Any, null);
            TargetGroup second = new TargetGroup(new HealthStub(Units(1)), shared, HardPointType.Any, null);
            _weapon.AddTarget(first, AttackType.Base);
            _weapon.AddTarget(second, AttackType.Base);

            List<TargetGroup> listed = _weapon.Targets.Listed;
            Assert.That(listed, Has.Member(first).And.Member(second));
        }

        private TargetGroup Group(int units, ShipClass shipClass = ShipClass.Capital)
        {
            HealthStub health = new HealthStub(Units(units), shipClass);
            return new TargetGroup(health, new HealthFacadeStub(), HardPointType.Any,
                new EntityStub(health, health.GetShipUnits(HardPointType.Any)[0].Transform));
        }

        private sealed class EntityStub : IEntity
        {
            private readonly IEntityTransformFacade _transform;
            public EntityStub(IHealthModelObserver health, Transform transform)
            {
                Status = health;
                _transform = new EntityTransformFacade(transform);
            }
            public long Id => 1;
            public IEntityStatus Status { get; }
            public PlayerId Owner => default;

            public TFacade GetFacade<TFacade>() where TFacade : IEntityFacade =>
                EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out TFacade healthFacade) ? healthFacade :
                _transform is TFacade facade ? facade : throw new InvalidOperationException("Missing fixture facade.");

            public bool TryGetFacade<TFacade>(out TFacade facade) where TFacade : IEntityFacade
            { if (EmpireAtWar.Tests.Editor.TestHealthFacade.TryGet(Status, out facade)) return true;

                facade = default;
                return false;
            }
        }

        private IHardPointTarget[] Units(int count)
        {
            IHardPointTarget[] units = new IHardPointTarget[count];
            for (int i = 0; i < count; i++)
                units[i] = new HardPointStub(Track(new GameObject("Unit")).transform);
            return units;
        }

        private List<(TargetGroup, IHardPointTarget)> Candidates()
        {
            int count = _weapon.CandidateCount;
            int[] slots = _weapon.CandidateSlots;
            int[] groupIndices = _weapon.CandidateGroupIndices;
            List<TargetGroup> groups = _weapon.Candidates.Groups;
            List<(TargetGroup, IHardPointTarget)> candidates = new List<(TargetGroup, IHardPointTarget)>();
            for (int i = 0; i < count; i++)
                candidates.Add((groups[groupIndices[i]], _coordinator.TargetUnits.GetUnit(slots[i])));
            return candidates;
        }

        private bool IsDirty() => _weapon.Candidates.IsDirty;

        private object Field(string name) => typeof(WeaponComponent).GetField(name, PRIVATE_INSTANCE).GetValue(_weapon);

        private void Invoke(string method) =>
            typeof(WeaponComponent).GetMethod(method, PRIVATE_INSTANCE).Invoke(_weapon, null);

        private GameObject Track(GameObject created)
        {
            _objects.Add(created);
            return created;
        }

        private sealed class HealthStub : IHealthModelObserver
        {
            private readonly IHardPointTarget[] _units;

            public HealthStub(IHardPointTarget[] units, ShipClass shipClass = ShipClass.Capital)
            {
                _units = units;
                ShipClass = shipClass;
            }

            public event Action OnDestroy;
            public event Action OnValueChanged { add { } remove { } }
            public ShipClass ShipClass { get; }
            public IReadOnlyList<IReadOnlyHardPointModel> HardPointModels => Array.Empty<HardPointModel>();
            public float Hull => 100f;
            public float HullPercentage => 1f;
            public float Shields => 0f;
            public float ShieldPercentage => 0f;
            public bool IsDestroyed { get; private set; }
            public bool IsLostShieldGenerator => false;
            public bool HasUnits => true;
            public bool HasLiveHardPoints => true;
            public bool HasShields => false;
            public PlayerId Owner => default;
            public IHardPointTarget[] GetShipUnits(HardPointType type) => _units;

            public void Destroy()
            {
                IsDestroyed = true;
                OnDestroy?.Invoke();
            }

            public void Respawn() => IsDestroyed = false;
        }

        private sealed class HealthFacadeStub : IDamageableFacade
        {
            public void ApplyDamage(float damage, DamageType damageType, int id) { }
        }

        private sealed class HardPointStub : IHardPointTarget
        {
            public HardPointStub(Transform transform) => Transform = transform;

            public event Action OnHardPointHealthChanged { add { } remove { } }
            public event Action OnDestroyed { add { } remove { } }
            public HardPointType HardPointType => HardPointType.Weapon;
            public float HealthPercentage => 1f;
            public int Id => 0;
            public int Generation { get; set; }
            public bool IsDestroyed => false;
            public Vector3 Position => Transform.position;
            public Transform Transform { get; }
            public Transform Pivot => Transform;
        }
    }
}
