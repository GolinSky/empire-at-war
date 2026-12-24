using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Editor.BattleSimulator;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Simulation")]
    public sealed class BattleSimulationTests
    {
        private DamageMatrixData _matrix;

        [SetUp]
        public void SetUp()
        {
            _matrix = ScriptableObject.CreateInstance<DamageMatrixData>();
            JsonUtility.FromJsonOverwrite(@"{""damageTypes"":[
                {""damageType"":2,""damage"":{""capital"":1,""fighter"":1,""structure"":1},""accuracy"":{""capital"":1,""fighter"":1,""structure"":1},""vsShield"":1},
                {""damageType"":6,""damage"":{""capital"":1,""fighter"":1,""structure"":1},""accuracy"":{""capital"":1,""fighter"":1,""structure"":1},""vsShield"":1,""shieldPiercing"":true}]}", _matrix);
        }

        [TearDown] public void TearDown() => UnityEngine.Object.DestroyImmediate(_matrix);

        [TestCase(1f)]
        [TestCase(2f)]
        public void SimUnit_UsesHullBudgetAndMountWeight(float healthWeight)
        {
            var definition = Unit("A", 7000, 0);
            definition.HardPoints[0].HealthWeight = healthWeight;
            definition.HardPoints.Add(new SimHardPointDefinition { Type = HardPointType.Weapon });
            float expectedHealth = 7000f * 1.35f * healthWeight / (healthWeight + 1f);
            var unit = new SimUnit(definition, new BattleFleetEntry { UnitId = "A" }, 0, 0,
                _matrix, new System.Random(1), true);

            Assert.That(unit.HardPoints[0].MaxHealth, Is.EqualTo(expectedHealth).Within(0.001f));
            unit.HardPoints[0].ApplyDamage(450);
            Assert.That(unit.HardPoints[0].Health, Is.EqualTo(Math.Max(0f, expectedHealth - 450)).Within(0.001f));
        }

        [Test]
        public void AnalyticTtk_TenTenDamageShots_OneSecondFlight_KillsAtTenSeconds()
        {
            var setup = Setup();
            setup.Distance = 10;
            BattleResult result = Run(setup, Unit("A", 1000, 10), Unit("B", 100, 0));
            // Shots at 0..9 s arrive at 1..10 s: 100 hull / 10 DPS = 10 s.
            Assert.That(result.Duration, Is.EqualTo(10).Within(BattleSimulation.STEP_SECONDS));
            Assert.That(result.Winner, Is.Zero);
            Assert.That(result.Units[0].DamageDealt, Is.EqualTo(100));
        }

        [Test]
        public void AlphaStrike_NoTravel_UsesDiscreteShotsRatherThanContinuousDps()
        {
            BattleResult result = Run(Setup(), Unit("A", 1000, 10), Unit("B", 100, 0));
            Assert.That(result.Duration, Is.EqualTo(9).Within(0.0001));
        }

        [Test]
        public void SameSeed_RepeatsTimelineEventsAndStatistics()
        {
            var setup = Setup(); setup.AlphaStrike = false;
            var a = Unit("A", 100, 17); var b = Unit("B", 100, 13);
            var first = Run(setup, a, b); var second = Run(setup, a, b);
            Assert.That(second.Duration, Is.EqualTo(first.Duration));
            Assert.That(second.Winner, Is.EqualTo(first.Winner));
            Assert.That(second.Timeline.Select(s => (s.Time, s.HullA, s.HullB)), Is.EqualTo(first.Timeline.Select(s => (s.Time, s.HullA, s.HullB))));
            Assert.That(second.Events.Select(e => (e.Time, e.UnitIndex, e.Kind)), Is.EqualTo(first.Events.Select(e => (e.Time, e.UnitIndex, e.Kind))));
        }

        [Test]
        public void SimultaneousLethalShots_ResultInMutualDraw()
        {
            BattleResult result = Run(Setup(), Unit("A", 10, 10), Unit("B", 10, 10));
            Assert.That(result.Winner, Is.EqualTo(-1));
            Assert.That(result.Reason, Is.EqualTo("Mutual destruction"));
        }

        [Test]
        public void UnarmedUnits_Timeout()
        {
            var setup = Setup(); setup.TimeLimit = 2;
            Assert.That(Run(setup, Unit("A", 100, 0), Unit("B", 100, 0)).Reason, Is.EqualTo("Timeout"));
        }

        [Test]
        public void PointDefense_DoesNotShootCapitals()
        {
            var a = Unit("A", 100, 10, pointDefense: true);
            var setup = Setup(); setup.TimeLimit = 2;
            Assert.That(Run(setup, a, Unit("B", 100, 0)).Units[0].Shots, Is.Zero);
        }

        [Test]
        public void ShieldRegeneration_UsesRuntimeInitialReadyTimer()
        {
            var b = Unit("B", 100, 0); b.Shields = 30; b.ShieldRegenerateValue = 5;
            var setup = Setup(); setup.TimeLimit = 0.05f;
            BattleResult result = Run(setup, Unit("A", 100, 10), b);
            Assert.That(result.Units[1].Shields, Is.EqualTo(25));
            Assert.That(result.Units[1].Hull, Is.EqualTo(100));
        }

        [Test]
        public void Piercing_DestroysGeneratorAndPreventsRegeneration()
        {
            var a = Unit("A", 100, 10, type: TestDamageTypes.PROTON_TORPEDO);
            var b = Unit("B", 100, 0); b.Shields = 30; b.ShieldRegenerateValue = 5;
            b.HardPoints[0].Type = HardPointType.ShieldGenerator;
            FragilePoints(b);
            var setup = Setup(); setup.TimeLimit = 0.05f; setup.HardPointFocus = HardPointType.ShieldGenerator;
            BattleResult result = Run(setup, a, b);
            Assert.That(result.Units[1].Hull, Is.EqualTo(90));
            Assert.That(result.Units[1].Shields, Is.Zero);
            Assert.That(result.Events.Any(e => e.Kind == "Shield generator lost"), Is.True);
        }

        [Test]
        public void DestroyedMount_StopsSubsequentShots()
        {
            var b = Unit("B", 1000, 1); FragilePoints(b);
            var setup = Setup(); setup.TimeLimit = 3; setup.HardPointFocus = HardPointType.Weapon;
            var result = Run(setup, Unit("A", 1000, 10), b);
            Assert.That(result.Units[1].Shots, Is.EqualTo(1));
            Assert.That(result.Units[1].Hull, Is.EqualTo(960));
        }

        [Test]
        public void LockedMount_NeverFiresBecauseUnitsStayAtLevelOne()
        {
            var a = Unit("A", 100, 10); a.HardPoints[0].UnlockLevel = 2; a.Mounts[0].UnlockLevel = 2;
            var setup = Setup(); setup.TimeLimit = 1;
            Assert.That(Run(setup, a, Unit("B", 100, 0)).Units[0].Shots, Is.Zero);
        }

        [Test]
        public void ImpactOnSubsystemDestroyedInFlight_DamagesHullAndSpreadsToLiveSubsystems()
        {
            var a = Unit("A", 1000, 0); a.Mounts.Add(new SimMountDefinition { HardPointId = 0, Profile = Profile(10, shots: 2) });
            var b = Unit("B", 1000, 0);
            b.HardPoints.Insert(0, new SimHardPointDefinition { Name = "Generator", Type = HardPointType.ShieldGenerator });
            FragilePoints(b, 1);
            var setup = Setup(); setup.Distance = 10; setup.TimeLimit = 1; setup.HardPointFocus = HardPointType.ShieldGenerator;
            BattleResult result = Run(setup, a, b);
            // Both shots leave at 0 s for the generator; the second deals 9 hull damage and 9 spread damage.
            Assert.That(result.Units[1].Hull, Is.EqualTo(981));
            Assert.That(result.Units[1].HardPointDamage, Is.EqualTo(19));
            Assert.That(result.Units[0].Overkill, Is.Zero);
        }

        [TestCase(0.45f, 972f, 3, 28f)]
        [TestCase(1f, 962f, 4, 38f)]
        public void Salvo_FinishesOnDestroyedShipMountThenNextSalvoSelectsLiveMount(
            float timeLimit, float expectedHull, int expectedShots, float expectedHardPointDamage)
        {
            var a = Unit("A", 1000, 10);
            a.Mounts[0].Profile = Profile(10, shots: 3, interval: 0.2f);
            var b = Unit("B", 1000, 0);
            b.HardPoints.Insert(0, new SimHardPointDefinition { Name = "Generator", Type = HardPointType.ShieldGenerator });
            FragilePoints(b, 1);
            var setup = Setup(); setup.TimeLimit = timeLimit; setup.HardPointFocus = HardPointType.ShieldGenerator;

            BattleResult result = Run(setup, a, b);

            Assert.That(result.Units[1].Hull, Is.EqualTo(expectedHull));
            Assert.That(result.Units[0].Shots, Is.EqualTo(expectedShots));
            Assert.That(result.Units[1].HardPointDamage, Is.EqualTo(expectedHardPointDamage));
        }

        [Test]
        public void ImpactOnFighterDestroyedInFlight_IsWastedWhileOtherMembersLive()
        {
            var a = Unit("A", 1000, 10);
            a.Mounts[0].Profile = Profile(10, shots: 2, family: TestWeaponFamilies.LASER);
            var b = Unit("B", 20, 0);
            b.IsSquadron = true;
            b.MemberHull = 10;
            b.ShipClass = ShipClass.Fighter;
            b.HardPoints.Add(new SimHardPointDefinition { Name = "Second fighter", Type = HardPointType.Weapon });
            var setup = Setup(); setup.Distance = 10; setup.TimeLimit = 1;

            BattleResult result = Run(setup, a, b);

            Assert.That(result.Units[1].Hull, Is.EqualTo(10));
            Assert.That(result.Units[1].DestroyedAt, Is.EqualTo(-1));
            Assert.That(result.Units[0].Overkill, Is.EqualTo(10));
        }

        [Test]
        public void FixedFlightShot_IgnoresDistance()
        {
            var a = Unit("A", 100, 10); a.Mounts[0].HasFixedFlight = true; a.Mounts[0].FixedFlightSeconds = 0.85f;
            var setup = Setup(); setup.Distance = 1000;
            Assert.That(Run(setup, a, Unit("B", 10, 0)).Duration, Is.EqualTo(0.85).Within(0.0001));
        }

        [Test]
        public void OutOfArcMount_TakesOverWhenBearingMountIsDestroyed()
        {
            var a = Unit("A", 1000, 1);
            a.HardPoints.Add(new SimHardPointDefinition { Name = "Weapon 2", Type = HardPointType.Weapon });
            a.Mounts.Add(new SimMountDefinition { HardPointId = 1, Profile = Profile(1) });
            FragilePoints(a);
            var setup = Setup(); setup.TimeLimit = 1.5f; setup.SideA[0].ArcFactor = 0.5f; setup.HardPointFocus = HardPointType.Weapon;
            // B destroys one of A's two mounts at 0 s; the surviving mount must fire at 1 s whichever one bore first.
            for (int seed = 1; seed <= 10; seed++)
            {
                setup.Seed = seed;
                Assert.That(Run(setup, a, Unit("B", 1000, 10)).Units[0].Shots, Is.EqualTo(2), "seed " + seed);
            }
        }

        [Test]
        public void Salvo_UsesShotIntervalAndStartToStartCycle()
        {
            var a = Unit("A", 100, 10); a.Mounts[0].Profile = Profile(10, 3, 0.2f, 1);
            var setup = Setup(); setup.TimeLimit = 1.4f;
            Assert.That(Run(setup, a, Unit("B", 1000, 0)).Units[0].Shots, Is.EqualTo(6));
        }

        [Test]
        public void SquadronMemberLoss_DisablesOnlyThatMembersWeapons()
        {
            var b = Unit("B", 100, 1); b.IsSquadron = true; b.MemberHull = 10;
            b.ShipClass = ShipClass.Fighter;
            var setup = Setup(); setup.TimeLimit = 3;
            var result = Run(setup, Unit("A", 100, 10, family: TestWeaponFamilies.LASER), b);
            Assert.That(result.Units[1].DestroyedAt, Is.Zero);
        }

        [TestCase(TestWeaponFamilies.TURBOLASER, 0)]
        [TestCase(TestWeaponFamilies.LASER, 1)]
        public void ShipGuns_OnlyLasersAndPointDefenseFireAtStrikecraft(WeaponFamily family, int expectedShots)
        {
            var b = Unit("B", 100, 0); b.IsSquadron = true; b.MemberHull = 100;
            b.ShipClass = ShipClass.Fighter;
            var setup = Setup(); setup.TimeLimit = 0.5f;
            var result = Run(setup, Unit("A", 100, 10, family: family), b);
            Assert.That(result.Units[0].Shots, Is.EqualTo(expectedShots));
        }

        private BattleResult Run(BattleSetup setup, params SimUnitDefinition[] units)
        {
            var simulation = new BattleSimulation(setup, units.ToDictionary(unit => unit.Id), _matrix, setup.Seed);
            while (!simulation.IsComplete) simulation.Step();
            return simulation.Result;
        }

        [Test]
        public void Beam_SplitsDamageUsingRuntimeTickGranularity()
        {
            var a = Unit("A", 100, 20);
            a.Mounts[0].HasFixedFlight = true; a.Mounts[0].FixedFlightSeconds = 0.3f; a.Mounts[0].DamageDuration = 0.25f;
            var result = Run(Setup(), a, Unit("B", 19, 0));
            Assert.That(result.Duration, Is.EqualTo(0.5).Within(0.0001));
            Assert.That(result.Units[0].Shots, Is.EqualTo(1));
        }

        [TestCase(ShipClass.Dreadnought, StructureKind.SpaceStation, TestDamageTypes.TURBOLASER, 60f)]
        [TestCase(ShipClass.BattleCruiser, StructureKind.SpaceStation, TestDamageTypes.TURBOLASER, 60f)]
        [TestCase(ShipClass.Dreadnought, StructureKind.DefendPlatform, TestDamageTypes.PROTON_TORPEDO, 0f)]
        [TestCase(ShipClass.Capital, StructureKind.SecondStation, TestDamageTypes.TURBOLASER, 60f)]
        [TestCase(ShipClass.Cruiser, StructureKind.SecondStation, TestDamageTypes.TURBOLASER, 60f)]
        [TestCase(ShipClass.Dreadnought, StructureKind.MiningFacility, TestDamageTypes.TURBOLASER, 60f)]
        public void SiegeDamage_UsesExplicitStructureKindForShieldAndHullLoss(ShipClass attacker, StructureKind kind,
            DamageType damageType, float shieldLoss)
        {
            const float SHOT_DAMAGE = 120f;
            float hullLoss = SHOT_DAMAGE * SiegeDamage.GetMultiplier(attacker, kind) - shieldLoss;
            var source = Unit("A", 1000, SHOT_DAMAGE, type: damageType);
            source.ShipClass = attacker;
            source.Mounts[0].DamageDuration = 0.25f;
            var target = Unit("B", 1000, 0);
            target.ShipClass = ShipClass.Structure;
            target.StructureKind = kind;
            target.Shields = 60f;
            var setup = Setup();
            setup.TimeLimit = 0.45f;

            BattleResult result = Run(setup, source, target);

            Assert.That(result.Units[0].Shots, Is.EqualTo(1));
            Assert.That(result.Units[1].ShieldDamage, Is.EqualTo(shieldLoss).Within(0.001f));
            Assert.That(result.Units[1].HullDamage, Is.EqualTo(hullLoss).Within(0.001f));
        }

        [Test]
        public void ZeroBearingMounts_DealNoDamage()
        {
            var setup = Setup(); setup.TimeLimit = 1; setup.SideA[0].ArcFactor = 0;
            Assert.That(Run(setup, Unit("A", 100, 20), Unit("B", 100, 0)).Units[0].Shots, Is.Zero);
        }

        public static BattleSetup Setup() => new BattleSetup { AlphaStrike = true, Distance = 0,
            SideA = new List<BattleFleetEntry> { new BattleFleetEntry { UnitId = "A" } },
            SideB = new List<BattleFleetEntry> { new BattleFleetEntry { UnitId = "B" } } };

        public static SimUnitDefinition Unit(string id, float hull, float damage, bool pointDefense = false, DamageType type = TestDamageTypes.TURBOLASER,
            WeaponFamily family = TestWeaponFamilies.TURBOLASER)
        {
            var unit = new SimUnitDefinition { Id = id, Name = id, Hull = hull, ShipClass = ShipClass.Capital,
                ShieldRegenerateDelay = 1 };
            unit.HardPoints.Add(new SimHardPointDefinition { Name = "Weapon", Type = HardPointType.Weapon });
            if (damage > 0) unit.Mounts.Add(new SimMountDefinition { HardPointId = 0, Profile = Profile(damage, pointDefense: pointDefense, type: type, family: family) });
            return unit;
        }

        public static WeaponProfile Profile(float damage, int shots = 1, float interval = 0, float reload = 1,
            bool pointDefense = false, DamageType type = TestDamageTypes.TURBOLASER, WeaponFamily family = TestWeaponFamilies.TURBOLASER) =>
            new WeaponProfile(TestWeapons.TURBOLASER, "Test", family, type, damage, shots, interval, reload, 10, pointDefense, false,
            null, 10, Color.white, Vector3.one, false, false, default, default, 0, traits: TestWeaponFamilies.GetTraits(family));

        private static void FragilePoints(SimUnitDefinition unit, int count = -1)
        {
            if (count < 0) count = unit.HardPoints.Count;
            // Keep the hull budget while giving the targeted mounts 10 HP and the remaining capacity to engines.
            unit.HealthBudget = new HardPointHealthBudget(1f, 1f, Enumerable.Repeat(1f, HardPointHealthBudget.DefaultTypeWeights.Length).ToArray(),
                new float[HardPointHealthBudget.DefaultClassMinimums.Length]);
            if (unit.HardPoints.Count == count)
                unit.HardPoints.Add(new SimHardPointDefinition { Type = HardPointType.Engines, Name = "Engines" });
            unit.HardPoints[count].HealthWeight = unit.Hull / 10f - count;
        }
    }
}
