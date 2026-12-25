using System;
using System.Collections.Generic;
using System.Reflection;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Game.Content;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Health")]
    public sealed class HealthModelTests
    {
        private const float HULL = 1000f;
        private const float SHIELDS = 500f;
        private const float ESTIMATE_DAMAGE = 600f;

        private DamageMatrixData _matrix;

        [SetUp]
        public void SetUp()
        {
            // Turbolaser: 1x vs capital, 1x vs shields. Ion: 0.1x vs capital, 3x vs shields. Torpedo: 2x vs capital, pierces.
            // Precision strike: strikes the hull directly and ignores the structure scale, like the shipped row.
            _matrix = ScriptableObject.CreateInstance<DamageMatrixData>();
            JsonUtility.FromJsonOverwrite(@"{""damageTypes"":[
                {""damageType"":2,""damage"":{""capital"":1.0},""accuracy"":{""capital"":1.0},""vsShield"":1.0,""shieldPiercing"":false},
                {""damageType"":4,""damage"":{""capital"":0.1},""accuracy"":{""capital"":1.0},""vsShield"":3.0,""shieldPiercing"":false},
                {""damageType"":6,""damage"":{""capital"":2.0},""accuracy"":{""capital"":1.0},""vsShield"":1.0,""shieldPiercing"":true},
                {""damageType"":16,""damage"":{""capital"":1.0},""accuracy"":{""capital"":1.0},""vsShield"":0.0,""shieldPiercing"":true,""ignoresStructureScale"":true,""strikesHullDirectly"":true}
            ]}", _matrix);
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_matrix);
        }

        [Test]
        public void PointDefense_WhileCloakedPreservesMissileAndCanFireAfterDecloaking()
        {
            HealthModel model = CreateModel(SHIELDS, out _, out _, out _);
            CombatModifiers modifiers = new CombatModifiers();
            IncomingMissileRegistry missiles = new IncomingMissileRegistry();
            GameObject mountObject = new GameObject("PointDefense");
            try
            {
                const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
                HealthComponent health = mountObject.AddComponent<HealthComponent>();
                typeof(HealthComponent).GetMethod("Construct", PRIVATE_INSTANCE)
                    .Invoke(health, new object[] { model, modifiers, mountObject.transform, TestPlayers.Human });
                IncomingMissile missile = missiles.Launch(health, Vector3.forward, Vector3.forward, 100f);
                MissileInterceptorHardPoint mount = mountObject.AddComponent<MissileInterceptorHardPoint>();
                LineRenderer laser = mountObject.AddComponent<LineRenderer>();
                laser.positionCount = 2;
                laser.enabled = false;
                typeof(MissileInterceptorHardPoint).GetField("laser", PRIVATE_INSTANCE).SetValue(mount, laser);
                typeof(MissileInterceptorHardPoint).GetField("interceptChance", PRIVATE_INSTANCE).SetValue(mount, 1f);
                typeof(MissileInterceptorHardPoint).GetMethod("Construct", PRIVATE_INSTANCE)
                    .Invoke(mount, new object[] { missiles, health, modifiers });
                MethodInfo update = typeof(MissileInterceptorHardPoint).GetMethod("Update", PRIVATE_INSTANCE);
                object reloadTimer = typeof(MissileInterceptorHardPoint).GetField("_reloadTimer", PRIVATE_INSTANCE).GetValue(mount);
                reloadTimer.GetType().GetField("_timer", PRIVATE_INSTANCE).SetValue(reloadTimer, float.NegativeInfinity);

                modifiers.SetCloaked(true);
                update.Invoke(mount, null);
                Assert.That(missile.IsIntercepted, Is.False);
                Assert.That(laser.enabled, Is.False);

                modifiers.SetCloaked(false);
                update.Invoke(mount, null);
                Assert.That(missile.IsIntercepted, Is.True);
                Assert.That(laser.enabled, Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mountObject);
            }
        }

        [Test]
        public void PointDefense_RollsOncePerMissile()
        {
            HealthModel model = CreateModel(SHIELDS, out _, out _, out _);
            CombatModifiers modifiers = new CombatModifiers();
            IncomingMissileRegistry missiles = new IncomingMissileRegistry();
            GameObject mountObject = new GameObject("PointDefense");
            try
            {
                const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
                HealthComponent health = mountObject.AddComponent<HealthComponent>();
                typeof(HealthComponent).GetMethod("Construct", PRIVATE_INSTANCE)
                    .Invoke(health, new object[] { model, modifiers, mountObject.transform, TestPlayers.Human });
                IncomingMissile first = missiles.Launch(health, Vector3.forward, Vector3.forward, 100f);
                MissileInterceptorHardPoint mount = mountObject.AddComponent<MissileInterceptorHardPoint>();
                LineRenderer laser = mountObject.AddComponent<LineRenderer>();
                laser.positionCount = 2;
                laser.enabled = false;
                FieldInfo chance = typeof(MissileInterceptorHardPoint).GetField("interceptChance", PRIVATE_INSTANCE);
                typeof(MissileInterceptorHardPoint).GetField("laser", PRIVATE_INSTANCE).SetValue(mount, laser);
                chance.SetValue(mount, 0f);
                typeof(MissileInterceptorHardPoint).GetMethod("Construct", PRIVATE_INSTANCE)
                    .Invoke(mount, new object[] { missiles, health, modifiers });
                MethodInfo update = typeof(MissileInterceptorHardPoint).GetMethod("Update", PRIVATE_INSTANCE);
                object reloadTimer = typeof(MissileInterceptorHardPoint).GetField("_reloadTimer", PRIVATE_INSTANCE).GetValue(mount);
                FieldInfo timerEnd = reloadTimer.GetType().GetField("_timer", PRIVATE_INSTANCE);

                timerEnd.SetValue(reloadTimer, float.NegativeInfinity);
                update.Invoke(mount, null);
                Assert.That(first.IsIntercepted, Is.False);

                chance.SetValue(mount, 1f);
                timerEnd.SetValue(reloadTimer, float.NegativeInfinity);
                update.Invoke(mount, null);
                Assert.That(first.IsIntercepted, Is.False, "A mount must not roll twice on the same missile.");

                IncomingMissile second = missiles.Launch(health, Vector3.forward, Vector3.forward, 100f);
                update.Invoke(mount, null);
                Assert.That(second.IsIntercepted, Is.True, "A new missile still gets its own roll.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mountObject);
            }
        }

        [Test]
        public void InitializeHardPoints_UsesHealthPerHardPointType()
        {
            HealthModel model = CreateModel(SHIELDS, out HardPointModel weapon, out HardPointModel engine,
                out HardPointModel shieldGenerator);

            Assert.That(weapon.Health, Is.EqualTo(100f));
            Assert.That(engine.Health, Is.EqualTo(200f));
            Assert.That(shieldGenerator.Health, Is.EqualTo(150f));
            Assert.That(model.Hull, Is.EqualTo(HULL));
            Assert.That(model.HasUnits, Is.True);
        }

        [Test]
        public void PrecisionStrike_HitsHullWithoutDamagingShieldsOrHardpoints()
        {
            HealthModel model = CreateModel(SHIELDS, out HardPointModel weapon, out HardPointModel engine,
                out HardPointModel generator);
            model.ApplyDamage(400f, KnownDamageTypes.PRECISION_STRIKE, 0);

            Assert.That(model.Hull, Is.EqualTo(HULL - 400f));
            Assert.That(model.Shields, Is.EqualTo(SHIELDS));
            Assert.That(weapon.Health, Is.EqualTo(100f));
            Assert.That(engine.Health, Is.EqualTo(200f));
            Assert.That(generator.Health, Is.EqualTo(150f));
        }

        [TestCase(0f, 1000f, 0)]
        [TestCase(0.5f, 800f, 0)]
        [TestCase(3f, 0f, 1)]
        public void PrecisionStrike_RespectsDefensesAndRaisesDeathOnce(float damageTaken, float hull, int deaths)
        {
            var modifiers = new CombatModifiers();
            modifiers.Add(new CombatStatModifier(1f, 1f, 1f, 1f, damageTaken));
            var model = new HealthModel(new HealthDataStub(SHIELDS), _matrix, modifiers,
                new HardPointHealthBudget());
            int destroyed = 0;
            model.OnDestroy += () => destroyed++;

            model.ApplyDamage(400f, KnownDamageTypes.PRECISION_STRIKE, 0);

            Assert.That(model.Hull, Is.EqualTo(hull));
            Assert.That(model.Shields, Is.EqualTo(SHIELDS));
            Assert.That(destroyed, Is.EqualTo(deaths));
            if (deaths > 0)
            {
                model.ApplyDamage(400f, KnownDamageTypes.PRECISION_STRIKE, 0);
                Assert.That(destroyed, Is.EqualTo(1));
            }
        }

        [Test]
        public void CopyShipUnits_ReplacesBufferWithLiveUnitsThenInstalledWrecks()
        {
            const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
            CombatModifiers modifiers = new CombatModifiers();
            HealthModel model = new HealthModel(new HealthDataStub(SHIELDS), _matrix, modifiers,
                new HardPointHealthBudget());
            GameObject owner = new GameObject("ShipUnitsTest");
            try
            {
                HealthComponent health = owner.AddComponent<HealthComponent>();
                typeof(HealthComponent).GetMethod("Construct", PRIVATE_INSTANCE)
                    .Invoke(health, new object[] { model, modifiers, owner.transform, TestPlayers.Human });
                health.ShipUnits = new List<HardPoint>();
                for (int i = 0; i < 3; i++)
                {
                    GameObject child = new GameObject("Hardpoint");
                    child.transform.SetParent(owner.transform);
                    HardPoint point = child.AddComponent<HardPoint>();
                    typeof(HardPoint).GetField("spawnDestroyedExplosion", PRIVATE_INSTANCE).SetValue(point, false);
                    health.ShipUnits.Add(point);
                }

                typeof(HardPoint).GetField("unlockLevel", PRIVATE_INSTANCE).SetValue(health.ShipUnits[2], 2);
                health.Initialize();
                IHealthModelObserver observer = health;
                List<IHardPointTarget> units = new List<IHardPointTarget> { health.HardPoints[2] };
                model.HardPointModels[0].ApplyDamage(100f);

                observer.CopyShipUnits(units);
                Assert.That(units, Is.EqualTo(new[] { health.HardPoints[1] }));

                model.HardPointModels[1].ApplyDamage(100f);
                observer.CopyShipUnits(units);
                Assert.That(units, Is.EqualTo(new[] { health.HardPoints[0], health.HardPoints[1] }));
                health.Release();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(owner);
            }
        }

        [TestCase(0f, 100f)]
        [TestCase(500f, 500f)]
        public void InitializeHardPoints_UsesMountOverrideAndPreservesItThroughUpgrade(float healthOverride,
            float expectedHealth)
        {
            HealthModel model = CreateModel(SHIELDS, out _, out _, out _);
            var mount = new HardPointModel(HardPointType.Weapon, 0, healthOverride: healthOverride);
            model.InitializeHardPoints(new[] { mount });

            Assert.That(mount.Health, Is.EqualTo(expectedHealth));
            Assert.That(mount.MaxHealth, Is.EqualTo(expectedHealth));
            mount.ApplyDamage(50f);
            model.Upgrade(2, 1f, 1f, 1f);
            Assert.That(mount.Health, Is.EqualTo(expectedHealth));
            model.Restore(1f, 1f, new[] { .5f });
            Assert.That(mount.Health, Is.EqualTo(expectedHealth * .5f));
        }

        [Test]
        public void DamageFacadeNotifiesOnlyDamageAndSuppressesRestoreAndZeroDamage()
        {
            HealthModel model = CreateModel(SHIELDS, out _, out _, out _);
            GameObject owner = new GameObject("DamageFacadeTest");
            try
            {
                HealthComponent health = owner.AddComponent<HealthComponent>();
                typeof(HealthComponent).GetMethod("Construct", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(health, new object[] { model, new CombatModifiers(), owner.transform, TestPlayers.Human });
                HealthFacade facade = new HealthFacade(health, new OfflineSession(TestPlayers.Human));
                int damageEvents = 0;
                facade.Damaged += () => damageEvents++;

                model.Restore(0.5f, 0.5f, new[] { 1f, 1f, 1f });
                facade.ApplyDamage(0f, TestDamageTypes.TURBOLASER, 0);
                Assert.That(damageEvents, Is.Zero);
                facade.ApplyDamage(10f, TestDamageTypes.TURBOLASER, 0);

                Assert.That(damageEvents, Is.EqualTo(1));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(owner);
            }
        }

        [Test]
        public void ApplyDamage_ShieldsAbsorbNonPiercingHits()
        {
            HealthModel model = CreateModel(SHIELDS, out HardPointModel weapon, out _, out _);

            model.ApplyDamage(100f, TestDamageTypes.TURBOLASER, 0);

            Assert.That(model.Shields, Is.EqualTo(400f));
            Assert.That(model.Hull, Is.EqualTo(HULL));
            Assert.That(weapon.Health, Is.EqualTo(100f));
        }

        [Test]
        public void HullDamaged_RaisedWithHitIndexAndTypeOnlyWhenHullDrops()
        {
            HealthModel model = CreateModel(SHIELDS, out _, out _, out _);
            List<(int Index, DamageType Type)> hits = new List<(int, DamageType)>();
            model.HullDamaged += (index, type) => hits.Add((index, type));

            model.ApplyDamage(100f, TestDamageTypes.TURBOLASER, 0);
            Assert.That(hits, Is.Empty, "shield-only hit");

            model.ApplyDamage(40f, TestDamageTypes.PROTON_TORPEDO, 2);
            Assert.That(hits, Is.EqualTo(new[] { (2, TestDamageTypes.PROTON_TORPEDO) }));

            hits.Clear();
            model.Repair(1f);
            model.Restore(0.5f, 1f, new[] { 1f, 1f, 1f });
            Assert.That(hits, Is.Empty, "repair and restore");
        }

        [Test]
        public void HullDamaged_NotRaisedForKillingHit()
        {
            HealthModel model = CreateModel(0f, out _, out _, out _);
            int hits = 0;
            model.HullDamaged += (_, _) => hits++;

            model.ApplyDamage(HULL * 10f, KnownDamageTypes.PRECISION_STRIKE, 0);

            Assert.That(model.IsDestroyed, Is.True);
            Assert.That(hits, Is.Zero);
        }

        [Test]
        public void ApplyDamage_IonUsesShieldMultiplier()
        {
            HealthModel model = CreateModel(SHIELDS, out _, out _, out _);

            model.ApplyDamage(100f, TestDamageTypes.ION, 0);

            Assert.That(model.Shields, Is.EqualTo(200f));
        }

        [Test]
        public void ApplyDamage_PiercingHitsHardPointAndHullThroughShields()
        {
            HealthModel model = CreateModel(SHIELDS, out HardPointModel weapon, out _, out _);

            model.ApplyDamage(40f, TestDamageTypes.PROTON_TORPEDO, 0);

            Assert.That(model.Shields, Is.EqualTo(SHIELDS));
            Assert.That(weapon.Health, Is.EqualTo(20f));
            Assert.That(model.Hull, Is.EqualTo(HULL - 80f * 0.5f));
        }

        [Test]
        public void ApplyDamage_DestroyedHardPointSendsNinetyPercentToHullAndSpreadsNinetyPercent()
        {
            HealthModel model = CreateModel(0f, out HardPointModel weapon, out HardPointModel engine,
                out HardPointModel shieldGenerator);

            model.ApplyDamage(300f, TestDamageTypes.TURBOLASER, 0);
            model.ApplyDamage(100f, TestDamageTypes.TURBOLASER, 0);

            Assert.That(weapon.IsDestroyed, Is.True);
            Assert.That(engine.Health, Is.EqualTo(155f));
            Assert.That(shieldGenerator.Health, Is.EqualTo(105f));
            Assert.That(model.Hull, Is.EqualTo(HULL - 300f * 0.5f - 100f * HealthModel.DEAD_HARDPOINT_HULL_SHARE));
            Assert.That(model.IsDestroyed, Is.False);
        }

        [Test]
        public void ApplyDamage_DestroyedHardPointOnlyDamagesHullOnceAllAreDestroyed()
        {
            HealthModel model = CreateModel(0f, out _, out _, out _);
            model.ApplyDamage(100f, TestDamageTypes.TURBOLASER, 0);
            model.ApplyDamage(200f, TestDamageTypes.TURBOLASER, 1);
            model.ApplyDamage(150f, TestDamageTypes.TURBOLASER, 2);
            float hull = model.Hull;

            model.ApplyDamage(100f, TestDamageTypes.TURBOLASER, 0);

            Assert.That(model.Hull, Is.EqualTo(hull - 100f * 0.5f));
        }

        [Test]
        public void ApplyDamage_ShieldGeneratorLossDropsShields()
        {
            HealthModel model = CreateModel(SHIELDS, out _, out _, out HardPointModel shieldGenerator);

            model.ApplyDamage(100f, TestDamageTypes.PROTON_TORPEDO, 2);

            Assert.That(shieldGenerator.IsDestroyed, Is.True);
            Assert.That(model.IsLostShieldGenerator, Is.True);
            Assert.That(model.Shields, Is.EqualTo(0f));
        }

        [Test]
        public void ApplyDamage_ShipDiesOnlyWhenHullIsEmpty()
        {
            HealthModel model = CreateModel(0f, out _, out HardPointModel engine, out _);
            bool destroyed = false;
            model.OnDestroy += () => destroyed = true;

            model.ApplyDamage(HULL - 1f, TestDamageTypes.TURBOLASER, 1);
            Assert.That(destroyed, Is.False);

            model.ApplyDamage(1f, TestDamageTypes.TURBOLASER, 2);
            Assert.That(engine.IsDestroyed, Is.True);
            Assert.That(destroyed, Is.True);
            Assert.That(model.HasUnits, Is.False);
        }

        [Test]
        public void HasLiveHardPoints_FalseOnceEveryHardPointIsDestroyed()
        {
            HealthModel model = CreateModel(0f, out _, out _, out _);

            model.ApplyDamage(100f, TestDamageTypes.TURBOLASER, 0);
            model.ApplyDamage(200f, TestDamageTypes.TURBOLASER, 1);
            model.ApplyDamage(150f, TestDamageTypes.TURBOLASER, 2);

            Assert.That(model.HasLiveHardPoints, Is.False);
            Assert.That(model.HasUnits, Is.True);
        }

        [Test]
        public void Restore_AppliesSavedFractions()
        {
            HealthModel model = CreateModel(SHIELDS, out HardPointModel weapon, out HardPointModel engine,
                out HardPointModel shieldGenerator);

            model.Restore(0.25f, 0.5f, new[] { 0.5f, 0f, 1f });

            Assert.That(model.Hull, Is.EqualTo(HULL * 0.25f));
            Assert.That(model.Shields, Is.EqualTo(SHIELDS * 0.5f));
            Assert.That(weapon.Health, Is.EqualTo(50f));
            Assert.That(engine.IsDestroyed, Is.True);
            Assert.That(shieldGenerator.Health, Is.EqualTo(150f));
            Assert.That(model.IsLostShieldGenerator, Is.False);
        }

        [Test]
        public void Restore_DestroyedShieldGeneratorDropsShields()
        {
            HealthModel model = CreateModel(SHIELDS, out _, out _, out _);

            model.Restore(1f, 1f, new[] { 1f, 1f, 0f });

            Assert.That(model.IsLostShieldGenerator, Is.True);
            Assert.That(model.Shields, Is.Zero);
        }

        [Test]
        public void Restore_HardPointCountMismatch_Throws()
        {
            HealthModel model = CreateModel(SHIELDS, out _, out _, out _);

            Assert.Throws<InvalidOperationException>(() => model.Restore(1f, 1f, new[] { 1f }));
        }

        [Test]
        public void RegenerateShields_AfterDeath_DoesNotRestoreShieldsOrNotify()
        {
            HealthModel model = CreateModel(SHIELDS, out _, out _, out _);
            model.ApplyDamage(SHIELDS, TestDamageTypes.TURBOLASER, 0);
            model.ApplyDamage(HULL, TestDamageTypes.TURBOLASER, 1);
            int changes = 0;
            model.OnValueChanged += () => changes++;

            model.RegenerateShields(100f);

            Assert.That(model.IsDestroyed, Is.True);
            Assert.That(model.Shields, Is.Zero);
            Assert.That(changes, Is.Zero);
        }

        [Test]
        public void Construction_StartsAtTenPercentWithNoShields()
        {
            HealthModel model = CreateModel(SHIELDS, out HardPointModel weapon, out HardPointModel engine,
                out HardPointModel generator);
            model.SetConstructionProgress(0f);
            model.RegenerateShields(SHIELDS);

            Assert.That(model.MaxHull, Is.EqualTo(HULL * 0.1f).Within(0.001f));
            Assert.That(model.Hull, Is.EqualTo(model.MaxHull));
            Assert.That(weapon.MaxHealth, Is.EqualTo(10f).Within(0.001f));
            Assert.That(engine.MaxHealth, Is.EqualTo(20f).Within(0.001f));
            Assert.That(generator.MaxHealth, Is.EqualTo(15f).Within(0.001f));
            Assert.That(model.Shields, Is.Zero);
            Assert.That(model.AbsorbsDamage(TestDamageTypes.TURBOLASER), Is.False);
        }

        [Test]
        public void Construction_GrowthPreservesHullAndHardPointDamageUntilCompletion()
        {
            HealthModel model = CreateModel(SHIELDS, out HardPointModel weapon, out _, out _);
            model.SetConstructionProgress(0f);
            model.ApplyDamage(2f, TestDamageTypes.PROTON_TORPEDO, weapon.Id);
            model.SetConstructionProgress(0.5f);

            Assert.That(model.MaxHull, Is.EqualTo(550f).Within(0.001f));
            Assert.That(model.MaxHull - model.Hull, Is.EqualTo(2f).Within(0.001f));
            Assert.That(weapon.MaxHealth, Is.EqualTo(55f).Within(0.001f));
            Assert.That(weapon.MaxHealth - weapon.Health, Is.EqualTo(4f).Within(0.001f));
            Assert.That(model.Shields, Is.Zero);

            model.SetConstructionProgress(1f);
            Assert.That(model.Hull, Is.EqualTo(HULL - 2f).Within(0.001f));
            Assert.That(weapon.Health, Is.EqualTo(96f).Within(0.001f));
            Assert.That(model.Shields, Is.EqualTo(SHIELDS));
        }

        [Test]
        public void Construction_DoesNotRebuildDestroyedHardPointsOrShieldGenerator()
        {
            HealthModel model = CreateModel(SHIELDS, out HardPointModel weapon, out _, out HardPointModel generator);
            model.SetConstructionProgress(0f);
            model.ApplyDamage(10f, TestDamageTypes.TURBOLASER, weapon.Id);
            model.ApplyDamage(15f, TestDamageTypes.TURBOLASER, generator.Id);
            model.SetConstructionProgress(1f);

            Assert.That(model.IsDestroyed, Is.False);
            Assert.That(weapon.MaxHealth, Is.EqualTo(100f).Within(0.001f));
            Assert.That(weapon.Health, Is.Zero);
            Assert.That(generator.Health, Is.Zero);
            Assert.That(model.IsLostShieldGenerator, Is.True);
            Assert.That(model.Shields, Is.Zero);
        }

        [Test]
        public void Construction_RestoreBeforeHealthPreservesDamageAndCompletedShieldFraction()
        {
            HealthModel model = CreateModel(SHIELDS, out HardPointModel weapon, out _, out _);
            model.SetConstructionProgress(0.5f);
            model.Restore(0.8f, 1f, new[] { 0.5f, 1f, 1f });
            float missingHull = model.MaxHull - model.Hull;
            float missingWeapon = weapon.MaxHealth - weapon.Health;
            Assert.That(model.Shields, Is.Zero);
            model.SetConstructionProgress(1f);
            Assert.That(model.MaxHull - model.Hull, Is.EqualTo(missingHull).Within(0.001f));
            Assert.That(weapon.MaxHealth - weapon.Health, Is.EqualTo(missingWeapon).Within(0.001f));

            model.Restore(0.8f, 0.4f, new[] { 0.5f, 1f, 1f });
            model.SetConstructionProgress(1f);
            Assert.That(model.Shields, Is.EqualTo(SHIELDS * 0.4f));
        }

        [Test]
        public void HullBudget_WeightsInstalledMountsAndExcludesLockedMounts()
        {
            var mounts = new[]
            {
                new HardPointModel(HardPointType.Weapon, 0),
                new HardPointModel(HardPointType.Engines, 1),
                new HardPointModel(HardPointType.Weapon, 2, unlockLevel: 2)
            };
            float[] health = new HardPointHealthBudget().Calculate(10000f, ShipClass.Capital, mounts);

            Assert.That(health[0], Is.EqualTo(5400f).Within(0.01f));
            Assert.That(health[1], Is.EqualTo(8100f).Within(0.01f));
            Assert.That(health[2], Is.Zero);
        }

        [Test]
        public void HullBudget_ClassFloorProtectsSmallShipMounts()
        {
            var mounts = new HardPointModel[12];
            for (int i = 0; i < mounts.Length; i++)
                mounts[i] = new HardPointModel(HardPointType.Weapon, i);

            float[] health = new HardPointHealthBudget().Calculate(600f, ShipClass.Corvette, mounts);

            Assert.That(health, Is.All.EqualTo(100f));
        }

        [Test]
        public void HullBudget_ModifierChangePreservesMountHealthFractions()
        {
            var modifiers = new CombatModifiers();
            var model = new HealthModel(new HealthDataStub(0f, true), _matrix, modifiers, new HardPointHealthBudget());
            var mount = new HardPointModel(HardPointType.Weapon, 0);
            model.InitializeHardPoints(new[] { mount });
            mount.ApplyDamage(100f);
            float fraction = mount.HealthPercentage;
            modifiers.SetFleetCommand(true);
            model.RefreshStatModifiers();

            Assert.That(mount.MaxHealth, Is.EqualTo(model.MaxHull * 1.35f).Within(0.01f));
            Assert.That(mount.HealthPercentage, Is.EqualTo(fraction).Within(0.0001f));
            Assert.That(mount.Health / mount.MaxHealth, Is.EqualTo(fraction).Within(0.0001f));
            Assert.That(mount.HullDamageMultiplier, Is.EqualTo(1f));
        }

        [Test]
        public void HullBudget_UnitMultiplierScalesMountHealth()
        {
            var data = new HealthDataStub(0f, true) { HardPointBudgetMultiplier = 2f };
            var model = new HealthModel(data, _matrix, new CombatModifiers(), new HardPointHealthBudget());
            var mount = new HardPointModel(HardPointType.Weapon, 0);
            model.InitializeHardPoints(new[] { mount });

            Assert.That(mount.MaxHealth,
                Is.EqualTo(model.MaxHull * HardPointHealthBudget.DEFAULT_BUDGET_RATIO * 2f).Within(0.01f));
        }

        [Test]
        public void HullBudget_DestroyingAllMountsCannotLeaveHullAlive()
        {
            var model = new HealthModel(new HealthDataStub(0f, true), _matrix, new CombatModifiers(), new HardPointHealthBudget());
            var mounts = new[]
            {
                new HardPointModel(HardPointType.Weapon, 0),
                new HardPointModel(HardPointType.Engines, 1)
            };
            model.InitializeHardPoints(mounts);
            foreach (HardPointModel mount in mounts)
                model.ApplyDamage(mount.MaxHealth, TestDamageTypes.TURBOLASER, mount.Id);

            Assert.That(model.IsDestroyed, Is.True);
            Assert.That(model.Hull, Is.Zero);
        }

        [Test]
        public void HullBudget_CustomMountWeightRedistributesBudgetWithoutChangingTotal()
        {
            var mounts = new[]
            {
                new HardPointModel(HardPointType.Weapon, 0),
                new HardPointModel(HardPointType.Weapon, 1, healthWeight: 2f)
            };
            float[] health = new HardPointHealthBudget().Calculate(10000f, ShipClass.Capital, mounts);

            Assert.That(health[1], Is.EqualTo(health[0] * 2f).Within(0.01f));
            Assert.That(health[0] + health[1], Is.EqualTo(13500f).Within(0.01f));
        }

        [Test]
        public void HullBudget_UpgradeInstallsNewMountAndRedistributesAndRestoresHealth()
        {
            var model = new HealthModel(new HealthDataStub(0f, true), _matrix, new CombatModifiers(), new HardPointHealthBudget());
            var weapon = new HardPointModel(HardPointType.Weapon, 0);
            var lockedWeapon = new HardPointModel(HardPointType.Weapon, 1, unlockLevel: 2);
            model.InitializeHardPoints(new[] { weapon, lockedWeapon });
            model.ApplyDamage(100f, TestDamageTypes.TURBOLASER, weapon.Id);
            float hullFraction = model.HullPercentage;

            Assert.That(lockedWeapon.IsInstalled, Is.False);
            model.Upgrade(2, 1f, 1f, 1f, hardPointScale: 10f);

            Assert.That(lockedWeapon.IsInstalled, Is.True);
            Assert.That(weapon.MaxHealth, Is.EqualTo(675f).Within(0.01f));
            Assert.That(lockedWeapon.MaxHealth, Is.EqualTo(675f).Within(0.01f));
            Assert.That(weapon.Health, Is.EqualTo(weapon.MaxHealth));
            Assert.That(lockedWeapon.Health, Is.EqualTo(lockedWeapon.MaxHealth));
            Assert.That(model.HullPercentage, Is.EqualTo(hullFraction).Within(0.0001f));
        }

        [Test]
        public void HullBudget_ConstructionRecomputesFloorAndPreservesDamageAndLockedMounts()
        {
            var model = new HealthModel(new HealthDataStub(0f, true), _matrix, new CombatModifiers(), new HardPointHealthBudget());
            var weapon = new HardPointModel(HardPointType.Weapon, 0);
            var lockedWeapon = new HardPointModel(HardPointType.Weapon, 1, unlockLevel: 2);
            model.InitializeHardPoints(new[] { weapon, lockedWeapon });
            model.SetConstructionProgress(0f);
            Assert.That(weapon.MaxHealth, Is.EqualTo(250f));
            model.ApplyDamage(20f, TestDamageTypes.TURBOLASER, weapon.Id);
            model.SetConstructionProgress(1f);

            Assert.That(model.Hull, Is.EqualTo(HULL - 20f).Within(0.01f));
            Assert.That(weapon.MaxHealth, Is.EqualTo(HULL * 1.35f).Within(0.01f));
            Assert.That(weapon.MaxHealth - weapon.Health, Is.EqualTo(20f).Within(0.01f));
            Assert.That(lockedWeapon.IsInstalled, Is.False);
            Assert.That(lockedWeapon.MaxHealth, Is.Zero);
        }

        [Test]
        public void Repair_RestoresHullAndLiveHardPointsByFractionOfMaximum()
        {
            HealthModel model = CreateModel(0f, out HardPointModel weapon, out HardPointModel engine,
                out HardPointModel shieldGenerator);
            model.ApplyDamage(40f, TestDamageTypes.TURBOLASER, weapon.Id);
            model.ApplyDamage(10f, TestDamageTypes.TURBOLASER, engine.Id);
            int changes = 0;
            model.OnValueChanged += () => changes++;
            Assert.That(model.NeedsRepair, Is.True);

            model.Repair(0.01f);

            Assert.That(changes, Is.EqualTo(1));
            Assert.That(model.Hull, Is.EqualTo(HULL - 30f + HULL * 0.01f).Within(0.01f));
            Assert.That(weapon.Health, Is.EqualTo(60f + weapon.MaxHealth * 0.01f).Within(0.01f));
            Assert.That(engine.Health, Is.EqualTo(190f + engine.MaxHealth * 0.01f).Within(0.01f));
            Assert.That(shieldGenerator.Health, Is.EqualTo(shieldGenerator.MaxHealth));

            model.Repair(1f);

            Assert.That(model.Hull, Is.EqualTo(model.MaxHull));
            Assert.That(weapon.Health, Is.EqualTo(weapon.MaxHealth));
            Assert.That(engine.Health, Is.EqualTo(engine.MaxHealth));
            Assert.That(model.NeedsRepair, Is.False);
        }

        [Test]
        public void Repair_LeavesShieldsDestroyedAndLockedHardPointsAndLostGeneratorUntouched()
        {
            HealthModel model = new HealthModel(new HealthDataStub(SHIELDS), _matrix, new CombatModifiers(), new HardPointHealthBudget());
            var weapon = new HardPointModel(HardPointType.Weapon, 0);
            var generator = new HardPointModel(HardPointType.ShieldGenerator, 1);
            var locked = new HardPointModel(HardPointType.Weapon, 2, unlockLevel: 2);
            model.InitializeHardPoints(new[] { weapon, generator, locked });
            model.ApplyDamage(100f, TestDamageTypes.TURBOLASER, weapon.Id);
            float shields = model.Shields;
            model.ApplyDamage(10f, TestDamageTypes.PROTON_TORPEDO, weapon.Id);

            model.Repair(1f);

            Assert.That(model.Shields, Is.EqualTo(shields));
            Assert.That(model.Hull, Is.EqualTo(model.MaxHull));
            Assert.That(locked.IsInstalled, Is.False);
            Assert.That(locked.Health, Is.Zero);

            model.ApplyDamage(generator.MaxHealth, TestDamageTypes.PROTON_TORPEDO, generator.Id);
            Assert.That(generator.IsDestroyed, Is.True);
            Assert.That(model.IsLostShieldGenerator, Is.True);

            model.Repair(1f);

            Assert.That(generator.Health, Is.Zero);
            Assert.That(model.IsLostShieldGenerator, Is.True);
            Assert.That(model.Shields, Is.Zero);
            Assert.That(model.NeedsRepair, Is.False, "Destroyed hardpoints are never rebuilt, so they need no repair.");
        }

        [Test]
        public void Repair_DoesNothingOnADestroyedUnit()
        {
            HealthModel model = CreateModel(0f, out _, out _, out _);
            model.Kill();

            model.Repair(1f);

            Assert.That(model.Hull, Is.Zero);
            Assert.That(model.NeedsRepair, Is.False);
        }

        [Test]
        public void Repair_ReachingFullHull_KeepsDestroyedHardPointDestroyed()
        {
            HealthModel model = CreateModel(0f, out HardPointModel weapon, out _, out _);
            model.ApplyDamage(weapon.MaxHealth, TestDamageTypes.TURBOLASER, weapon.Id);
            Assert.That(weapon.IsDestroyed, Is.True);

            model.Repair(0.0001f);
            model.Repair(1f);
            model.Repair(1f);

            Assert.That(weapon.IsDestroyed, Is.True);
        }

        private HealthModel CreateModel(float shields, out HardPointModel weapon, out HardPointModel engine,
            out HardPointModel shieldGenerator)
        {
            HealthModel model = new HealthModel(new HealthDataStub(shields), _matrix, new CombatModifiers(), new HardPointHealthBudget());
            weapon = new HardPointModel(id: 0, hardPointType: HardPointType.Weapon);
            engine = new HardPointModel(id: 1, hardPointType: HardPointType.Engines);
            shieldGenerator = new HardPointModel(id: 2, hardPointType: HardPointType.ShieldGenerator);
            model.InitializeHardPoints(new[] { weapon, engine, shieldGenerator });
            return model;
        }

        [Test]
        public void ShieldSuppression_DropsShieldsWithoutDamagingGeneratorAndPreventsRefills()
        {
            CombatModifiers modifiers = new CombatModifiers();
            HealthModel model = new HealthModel(new HealthDataStub(SHIELDS), _matrix, modifiers, new HardPointHealthBudget());
            model.InitializeHardPoints(Array.Empty<HardPointModel>());
            model.SetShieldSuppressed(true);
            Assert.That(model.AbsorbsDamage(TestDamageTypes.TURBOLASER), Is.False);
            model.ApplyDamage(10f, TestDamageTypes.TURBOLASER, 0);
            Assert.That(model.Hull, Is.EqualTo(HULL - 10f));
            model.RegenerateShields(100f);
            model.Restore(1f, 1f, Array.Empty<float>());
            model.Upgrade(2, 1f, 2f, 1f);
            modifiers.SetFleetCommand(true);
            model.RefreshStatModifiers();
            Assert.That(model.Shields, Is.Zero);
            Assert.That(model.MaxShields, Is.EqualTo(SHIELDS * 2f * 1.1f).Within(0.001f));
            Assert.That(model.IsLostShieldGenerator, Is.False);
            model.SetShieldSuppressed(false);
            Assert.That(model.Shields, Is.Zero);
            model.RegenerateShields(25f);
            Assert.That(model.Shields, Is.EqualTo(25f));
        }

        [Test]
        public void ResearchHullRaise_KeepsHullPercentageOnRefresh()
        {
            var data = new HealthDataStub(0f);
            var modifiers = new CombatModifiers();
            var model = new HealthModel(data, _matrix, modifiers, new HardPointHealthBudget());
            model.InitializeHardPoints(Array.Empty<HardPointModel>());
            model.Restore(0.5f, 0f, Array.Empty<float>());

            data.HullScale = 2f;
            model.RefreshStatModifiers();

            Assert.That(model.MaxHull, Is.EqualTo(HULL * 2f).Within(0.001f));
            Assert.That(model.HullPercentage, Is.EqualTo(0.5f).Within(0.0001f));
        }

        [Test]
        public void IonPulseHit_EmptiesShieldsWithoutHullDamageOrBlockingRegeneration()
        {
            CombatModifiers modifiers = new CombatModifiers();
            HealthModel model = new HealthModel(new HealthDataStub(SHIELDS), _matrix, modifiers, new HardPointHealthBudget());
            GameObject owner = new GameObject("IonPulseShieldTest");
            try
            {
                const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
                HealthComponent health = owner.AddComponent<HealthComponent>();
                typeof(HealthComponent).GetMethod("Construct", PRIVATE_INSTANCE)
                    .Invoke(health, new object[] { model, modifiers, owner.transform, TestPlayers.Human });
                health.ShipUnits = new List<HardPoint>();
                health.Initialize();
                Assert.That(model.Shields, Is.EqualTo(SHIELDS));
                IonPulseAbility ability = new IonPulseAbility(new IonPulseSettings(), null, null, null, new AbilityEffectPool());

                typeof(IonPulseAbility).GetMethod("Disable", PRIVATE_INSTANCE)
                    .Invoke(ability, new object[] { modifiers });

                Assert.That(modifiers.IsIonDisabled, Is.True);
                Assert.That(model.Shields, Is.Zero);
                Assert.That(model.Hull, Is.EqualTo(HULL));
                Assert.That(model.IsLostShieldGenerator, Is.False);
                Assert.That(modifiers.IsShieldSuppressed, Is.False);
                Assert.That(health.IsShieldRecovering, Is.False);
                model.RegenerateShields(25f);
                Assert.That(model.Shields, Is.EqualTo(25f));
                health.Release();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(owner);
            }
        }

        [Test]
        public void ShieldSuppression_FinalExitStartsRecoveryDelayAndReentryCancelsRecovery()
        {
            CombatModifiers modifiers = new CombatModifiers();
            HealthModel model = new HealthModel(new HealthDataStub(SHIELDS), _matrix, modifiers, new HardPointHealthBudget());
            GameObject owner = new GameObject("ShieldRecoveryTest");
            try
            {
                const BindingFlags PRIVATE_INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic;
                HealthComponent health = owner.AddComponent<HealthComponent>();
                typeof(HealthComponent).GetMethod("Construct", PRIVATE_INSTANCE)
                    .Invoke(health, new object[] { model, modifiers, owner.transform, TestPlayers.Human });
                health.ShipUnits = new List<HardPoint>();
                health.Initialize();
                modifiers.AddShieldSuppression(3f);
                modifiers.AddShieldSuppression(2f);
                modifiers.RemoveShieldSuppression();
                Assert.That(model.IsShieldSuppressed, Is.True);
                Assert.That(health.IsShieldRecovering, Is.False);
                modifiers.RemoveShieldSuppression();
                Assert.That(model.IsShieldSuppressed, Is.False);
                Assert.That(health.IsShieldRecovering, Is.True);
                Assert.That(health.ShieldRegeneration, Is.Zero);
                var timer = (Utilities.ScriptUtils.Time.ITimer)typeof(HealthComponent)
                    .GetField("_shieldRecoveryTimer", PRIVATE_INSTANCE).GetValue(health);
                Assert.That(timer.TimeLeft, Is.EqualTo(3f).Within(0.1f));
                modifiers.AddShieldSuppression();
                Assert.That(health.IsShieldRecovering, Is.False);
                health.Release();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(owner);
            }
        }

        [TestCase(ShipClass.Capital, 0f, false)]
        [TestCase(ShipClass.Capital, 0f, true)]
        [TestCase(ShipClass.Capital, SHIELDS, false)]
        [TestCase(ShipClass.Structure, 0f, false)]
        [TestCase(ShipClass.Structure, 0f, true)]
        public void EstimateLoss_MatchesTheLossApplyDamageTakesAtTheMatrixStructureScale(ShipClass targetClass,
            float shields, bool fromStrikecraft)
        {
            UseStructureScales();
            var data = new HealthDataStub(shields) { ShipClass = targetClass };
            float scale = _matrix.GetStructureDamageScale(TestDamageTypes.TURBOLASER, targetClass, fromStrikecraft);
            Assert.That(scale, Is.GreaterThan(0f).And.LessThan(1f), "The test matrix must scale this hit.");

            (float estimated, float applied, float hullLoss) = EstimateAndApply(data, TestDamageTypes.TURBOLASER,
                fromStrikecraft, out HardPointModel weapon);

            Assert.That(estimated, Is.EqualTo(applied).Within(0.001f));
            // Turbolaser is 1x against shields and hull here, so the hull takes what the shields did not hold.
            Assert.That(hullLoss,
                Is.EqualTo((ESTIMATE_DAMAGE - shields) * scale * weapon.HullDamageMultiplier).Within(0.001f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EstimateLoss_StationTakingFullStructureDamage_IsNotScaled(bool fromStrikecraft)
        {
            UseStructureScales();
            var data = new HealthDataStub(0f) { ShipClass = ShipClass.Structure, TakesFullStructureDamage = true };
            Assert.That(_matrix.GetStructureDamageScale(TestDamageTypes.TURBOLASER, ShipClass.Structure, fromStrikecraft),
                Is.LessThan(1f), "Without the station flag the building scale would apply.");

            (float estimated, float applied, float hullLoss) = EstimateAndApply(data, TestDamageTypes.TURBOLASER,
                fromStrikecraft, out HardPointModel weapon);

            Assert.That(estimated, Is.EqualTo(applied).Within(0.001f));
            Assert.That(hullLoss, Is.EqualTo(ESTIMATE_DAMAGE * weapon.HullDamageMultiplier).Within(0.001f));
        }

        [Test]
        public void EstimateLoss_DamageTypeIgnoringTheStructureScale_IsNotScaled()
        {
            UseStructureScales();

            (float estimated, float applied, float hullLoss) = EstimateAndApply(new HealthDataStub(0f),
                TestDamageTypes.SUPERLASER, false, out HardPointModel weapon);

            Assert.That(estimated, Is.EqualTo(applied).Within(0.001f));
            Assert.That(hullLoss, Is.EqualTo(ESTIMATE_DAMAGE * weapon.HullDamageMultiplier).Within(0.001f));
        }

        // Every structure scale differs from 1 and from the others; Superlaser ignores the scale, like the shipped row.
        private void UseStructureScales() => JsonUtility.FromJsonOverwrite(@"{
            ""structureDamageScale"":0.25,""strikecraftStructureDamageScale"":0.5,
            ""buildingDamageScale"":0.4,""strikecraftBuildingDamageScale"":0.8,""damageTypes"":[
            {""damageType"":2,""damage"":{""capital"":1.0,""structure"":1.0},""vsShield"":1.0,""shieldPiercing"":false},
            {""damageType"":17,""damage"":{""capital"":1.0},""vsShield"":1.0,""shieldPiercing"":false,""ignoresStructureScale"":true}
        ]}", _matrix);

        // Estimates one hit on the unit's weapon hardpoint as weapons do, then applies the same hit to the model.
        private (float Estimated, float Applied, float HullLoss) EstimateAndApply(HealthDataStub data,
            DamageType damageType, bool fromStrikecraft, out HardPointModel weapon)
        {
            var modifiers = new CombatModifiers();
            var model = new HealthModel(data, _matrix, modifiers, new HardPointHealthBudget());
            weapon = new HardPointModel(id: 0, hardPointType: HardPointType.Weapon);
            model.InitializeHardPoints(new[] { weapon });
            GameObject owner = new GameObject("EstimateTarget");
            try
            {
                HealthComponent health = owner.AddComponent<HealthComponent>();
                typeof(HealthComponent).GetMethod("Construct", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(health, new object[] { model, modifiers, owner.transform, TestPlayers.Human });
                var aimPoint = new HardPointTargetStub();
                var target = new Entity(health, null, new List<IEntityFacade> { new CombatModifiersFacade(modifiers) },
                    PlayerId.None, 1, null);
                var group = new TargetGroup(health, null, aimPoint, target);

                float estimated = HealthLossEstimate.EstimateLoss(group, aimPoint, ESTIMATE_DAMAGE, damageType, _matrix,
                    fromStrikecraft);
                float shields = model.Shields;
                float hull = model.Hull;
                model.ApplyDamage(ESTIMATE_DAMAGE, damageType, weapon.Id, fromStrikecraft);

                float hullLoss = hull - model.Hull;
                return (estimated, shields - model.Shields + hullLoss, hullLoss);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(owner);
            }
        }

        private sealed class HealthDataStub : IHealthData
        {
            public ShipClass ShipClass { get; set; } = ShipClass.Capital;
            public bool TakesFullStructureDamage { get; set; }
            public float Hull => HULL * HullScale;
            public float HullScale { get; set; } = 1f;
            public float Shields { get; }
            public float ShieldRegenerateValue => 0f;
            public float ShieldRegenerateDelay => 0f;

            public bool UsesHullHardPointBudget { get; }
            public float HardPointBudgetMultiplier { get; set; } = 1f;
            public IReadOnlyList<HardPointHealth> HardPointHealth { get; } = new[]
            {
                CreateHealth(HardPointType.Weapon, 100f, 0.5f),
                CreateHealth(HardPointType.Engines, 200f, 1f),
                CreateHealth(HardPointType.ShieldGenerator, 150f, 1f),
            };

            public HealthDataStub(float shields, bool usesHullHardPointBudget = false)
            {
                Shields = shields;
                UsesHullHardPointBudget = usesHullHardPointBudget;
            }

            private static HardPointHealth CreateHealth(HardPointType type, float health, float hullMultiplier) =>
                JsonUtility.FromJson<HardPointHealth>(FormattableString.Invariant(
                    $"{{\"hardPointType\":{(int)type},\"health\":{health},\"hullDamageMultiplier\":{hullMultiplier}}}"));
        }

        private sealed class HardPointTargetStub : IHardPointTarget
        {
            public event Action OnHardPointHealthChanged { add { } remove { } }
            public event Action OnDestroyed { add { } remove { } }
            public HardPointType HardPointType => HardPointType.Weapon;
            public float HealthPercentage => 1f;
            public int Id => 0;
            public int Generation => 1;
            public bool IsDestroyed => false;
            public Vector3 Position => Vector3.zero;
            public Transform Transform => null;
            public Transform Pivot => null;
        }
    }
}
