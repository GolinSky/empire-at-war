using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Structures;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    [Category("EnemyAi")]
    public sealed class EnemyTaskForceSelectionModelTests
    {
        [Test]
        public void Select_CommitsUsefulShipsEvenWhenOneCanQuicklyClearTarget()
        {
            ForceComposition weak = Force(100f, (ShipClass.Capital, 1f));
            ForceComposition strong = Force(100f, (ShipClass.Capital, 100f));
            var selected = new List<int>();

            bool ready = new EnemyTaskForceSelectionModel().Select(new[] { weak, strong, strong },
                new ForceComposition(), ShipClass.Capital, 1000f, 0f, 1.1f, Array.Empty<int>(), 3, selected);

            Assert.That(ready, Is.True);
            Assert.That(selected, Is.EqualTo(new[] { 1, 2, 0 }));
        }

        [Test]
        public void Select_RetainsViableAssignmentAndAddsUsefulReinforcement()
        {
            var selected = new List<int>();
            bool ready = new EnemyTaskForceSelectionModel().Select(
                new[] { Force(100f, (ShipClass.Capital, 100f)), Force(100f, (ShipClass.Capital, 1000f)) },
                new ForceComposition(), ShipClass.Capital, 1000f, 0f, 1.1f, new[] { 0 }, 2, selected);

            Assert.That(ready, Is.True);
            Assert.That(selected, Is.EqualTo(new[] { 0, 1 }));
        }

        [Test]
        public void Select_LargeUndefendedTargetDoesNotRequireThirtySecondKill()
        {
            var selected = new List<int>();
            bool ready = new EnemyTaskForceSelectionModel().Select(new[] { Force(100f, (ShipClass.Capital, 1f)) },
                new ForceComposition(), ShipClass.Capital, 10000f, 0f, 1.1f, Array.Empty<int>(), 1, selected);

            Assert.That(ready, Is.True);
            Assert.That(selected, Is.EqualTo(new[] { 0 }));
        }

        [Test]
        public void Select_InsufficientForceRemainsSelectedButNotReady()
        {
            var selected = new List<int>();
            bool ready = new EnemyTaskForceSelectionModel().Select(new[] { Force(10f, (ShipClass.Capital, 1f)) },
                Force(10000f, (ShipClass.Capital, 100f)), ShipClass.Capital, 1000f, 0f, 1.1f,
                Array.Empty<int>(), 1, selected);

            Assert.That(ready, Is.False);
            Assert.That(selected, Is.EqualTo(new[] { 0 }));
        }

        [Test]
        public void Select_AddsDedicatedCounterToDestroyFighterDefenders()
        {
            var strike = Force(100f, (ShipClass.Capital, 100f));
            var screen = Force(100f, (ShipClass.Fighter, 100f));
            var defenders = ForceOfClass(ShipClass.Fighter, 100f, (ShipClass.Capital, 100f));
            var selected = new List<int>();

            bool ready = new EnemyTaskForceSelectionModel().Select(new[] { strike, screen }, defenders,
                ShipClass.Capital, 1000f, 0f, 1.1f, Array.Empty<int>(), 2, selected);

            Assert.That(ready, Is.True);
            Assert.That(selected, Is.EquivalentTo(new[] { 0, 1 }));
            Assert.That(EnemyStrikeRules.IsReady(screen, defenders,
                ShipClass.Capital, 1000f, 0f, 1.1f), Is.False);
        }

        [Test]
        public void Select_RejectsUselessWeaponsAndInvalidRetainedIndices()
        {
            var selected = new List<int>();
            bool ready = new EnemyTaskForceSelectionModel().Select(new[] { Force(100f, (ShipClass.Fighter, 100f)) },
                new ForceComposition(), ShipClass.Capital, 1000f, 0f, 1.1f, new[] { -1, 0, 0, 99 }, 2, selected);

            Assert.That(ready, Is.False);
            Assert.That(selected, Is.Empty);
        }

        [Test]
        public void Select_RespectsMaximumCountAndRebuildsInadequateRetainedForce()
        {
            var selected = new List<int>();
            bool ready = new EnemyTaskForceSelectionModel().Select(
                new[] { Force(10f, (ShipClass.Capital, 1f)), Force(1000f, (ShipClass.Capital, 100f)) },
                Force(100f, (ShipClass.Capital, 10f)), ShipClass.Capital, 1000f, 0f, 1.1f,
                new[] { 0 }, 1, selected);

            Assert.That(ready, Is.True);
            Assert.That(selected, Is.EqualTo(new[] { 1 }));
        }

        [Test]
        public void Add_PreservesCurrentHealthAndWeaponStrengthWithoutChangingSource()
        {
            var first = Force(20f, (ShipClass.Capital, 3f));
            var second = Force(40f, (ShipClass.Capital, 7f));

            first.Add(second);

            Assert.That(first.UnitCount, Is.EqualTo(2));
            Assert.That(first.Hull(ShipClass.Capital), Is.EqualTo(60f));
            Assert.That(first.HullDps(ShipClass.Capital), Is.EqualTo(10f));
            Assert.That(second.Hull(ShipClass.Capital), Is.EqualTo(40f));
            Assert.That(second.HullDps(ShipClass.Capital), Is.EqualTo(7f));
        }

        [TestCase(StructureKind.SpaceStation, 0)]
        [TestCase(StructureKind.DefendPlatform, 0)]
        [TestCase(StructureKind.MiningFacility, 1)]
        [TestCase(null, 1)]
        public void Select_PredictsSiegeDamageOnlyAgainstEligibleStructures(StructureKind? kind, int best)
        {
            var heavy = ForceOfClass(ShipClass.Dreadnought, 100f, (ShipClass.Structure, 8f));
            var cruiser = ForceOfClass(ShipClass.Cruiser, 100f, (ShipClass.Structure, 10f));
            var selected = new List<int>();
            var model = new EnemyTaskForceSelectionModel();

            bool ready = model.Select(new[] { heavy, cruiser }, new ForceComposition(), ShipClass.Structure,
                100f, 100f, 1f, Array.Empty<int>(), 1, selected, kind);

            Assert.That(ready, Is.True);
            Assert.That(selected, Is.EqualTo(new[] { best }));
        }

        [Test]
        public void TimeToDestroyTarget_BonusesOnlySiegeShipDpsInMixedForce()
        {
            var heavy = ForceOfClass(ShipClass.Dreadnought, 100f, (ShipClass.Structure, 40f));
            var cruiser = ForceOfClass(ShipClass.Cruiser, 100f, (ShipClass.Structure, 40f));
            var combined = new ForceComposition();
            combined.CopyFrom(cruiser);
            combined.Add(heavy);
            float siegeBonus = SiegeDamage.GetMultiplier(ShipClass.Dreadnought, StructureKind.SecondStation) - 1f;

            Assert.That(CombatMatchup.TimeToDestroyTarget(combined, ShipClass.Structure, 100f, 100f,
                StructureKind.SecondStation), Is.EqualTo(200f / (80f + 40f * siegeBonus)).Within(0.0001f));
            Assert.That(CombatMatchup.TimeToDestroyTarget(combined, ShipClass.Structure, 100f, 100f,
                StructureKind.MiningFacility), Is.EqualTo(2.5f));

            combined.Clear();
            combined.Add(cruiser);
            Assert.That(CombatMatchup.TimeToDestroyTarget(combined, ShipClass.Structure, 100f, 100f,
                StructureKind.SecondStation), Is.EqualTo(5f));
        }

        [TestCase(StructureKind.SpaceStation)]
        [TestCase(StructureKind.SecondStation)]
        [TestCase(StructureKind.DefendPlatform)]
        [TestCase(StructureKind.MiningFacility)]
        public void TimeToDestroyTarget_RatesBomberStructureDamageLikeCombat(StructureKind kind)
        {
            var bombers = ForceOfClass(ShipClass.Bomber, 100f, (ShipClass.Structure, 40f));

            Assert.That(CombatMatchup.TimeToDestroyTarget(bombers, ShipClass.Structure, 100f, 100f, kind),
                Is.EqualTo(200f / (40f * SiegeDamage.GetMultiplier(ShipClass.Bomber, kind))).Within(0.0001f));
        }

        private static ForceComposition Force(float hull, params (ShipClass Target, float Dps)[] damage) =>
            ForceOfClass(ShipClass.Capital, hull, damage);

        private static ForceComposition ForceOfClass(ShipClass shipClass, float hull,
            params (ShipClass Target, float Dps)[] damage)
        {
            float[] rates = new float[ForceComposition.ClassSlots];
            foreach ((ShipClass target, float dps) in damage)
            {
                rates[(int)target] = dps;
            }

            var profile = new UnitCombatProfile(shipClass, hull, 0f, rates, rates,
                new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>());
            var force = new ForceComposition();
            force.AddNew(profile, false);
            return force;
        }
    }
}
