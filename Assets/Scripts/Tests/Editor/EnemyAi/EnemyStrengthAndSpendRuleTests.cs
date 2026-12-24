using System;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using NUnit.Framework;
using UnityEditor;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>G9 strength mark, G3 must-spend and scuttle rules, G4 field share, G8.2 ability damage rating.</summary>
    [TestFixture, Category("EnemyAi")]
    public sealed class EnemyStrengthAndSpendRuleTests
    {
        private static UnitCombatProfile Profile(float hull, float shields, float dps, float speed, float regen = 0f)
        {
            float[] hullDps = new float[ForceComposition.ClassSlots];
            foreach (ShipClass target in ForceComposition.Classes)
            {
                hullDps[(int)target] = dps;
            }

            return new UnitCombatProfile(ShipClass.Capital, hull, shields, hullDps, new float[ForceComposition.ClassSlots],
                new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>(), regen, speed);
        }

        [Test]
        public void StrengthMark_GrowsWithDurabilityDamageAndRegen()
        {
            UnitStrengthMark baseMark = UnitStrengthMark.From(Profile(1000f, 1000f, 50f, UnitStrengthMark.REFERENCE_SPEED));
            Assert.That(baseMark.Defense, Is.GreaterThan(0f));
            Assert.That(UnitStrengthMark.From(Profile(2000f, 1000f, 50f, UnitStrengthMark.REFERENCE_SPEED)).Defense,
                Is.GreaterThan(baseMark.Defense));
            Assert.That(UnitStrengthMark.From(Profile(1000f, 1000f, 100f, UnitStrengthMark.REFERENCE_SPEED)).Defense,
                Is.GreaterThan(baseMark.Defense));
            Assert.That(UnitStrengthMark.From(Profile(1000f, 1000f, 50f, UnitStrengthMark.REFERENCE_SPEED, 10f)).Defense,
                Is.GreaterThan(baseMark.Defense));
            Assert.That(baseMark.Offense, Is.EqualTo(baseMark.Defense).Within(1e-3f), "Reference speed: factor 1.");
        }

        [Test]
        public void StrengthMark_SpeedOnlyMovesOffenseWithinItsClamp()
        {
            UnitStrengthMark slow = UnitStrengthMark.From(Profile(1000f, 0f, 50f, 1f));
            UnitStrengthMark fast = UnitStrengthMark.From(Profile(1000f, 0f, 50f, 1000f));
            Assert.That(slow.Defense, Is.EqualTo(fast.Defense).Within(1e-3f));
            Assert.That(slow.Offense, Is.EqualTo(slow.Defense * UnitStrengthMark.MIN_SPEED_FACTOR).Within(1e-3f));
            Assert.That(fast.Offense, Is.EqualTo(fast.Defense * UnitStrengthMark.MAX_SPEED_FACTOR).Within(1e-3f));
            Assert.That(UnitStrengthMark.SpeedFactor(0f), Is.EqualTo(1f), "A structure has no speed factor.");
        }

        [Test]
        public void StrengthMark_LiveShareKeepsAShipWithStrippedShieldsInTheFight()
        {
            UnitStrengthMark mark = UnitStrengthMark.From(Profile(1000f, 1000f, 50f, 30f));
            Assert.That(mark.LiveShare(1000f, 1000f, 1f), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(mark.LiveShare(1000f, 0f, 1f), Is.InRange(0.01f, 0.99f));
            Assert.That(mark.LiveShare(1000f, 1000f, 0.5f), Is.LessThan(1f));
            Assert.That(mark.LiveShare(0f, 0f, 1f), Is.EqualTo(0f));
        }

        [TestCase(true, 100f, 100f, true)]
        [TestCase(true, 99f, 100f, false)]
        [TestCase(false, 1000f, 100f, false)]
        public void MustSpend_NeedsAFullReserveAndAFleetReplacement(bool reserveFull, float money, float cost, bool expected) =>
            Assert.That(EnemyMustSpendRule.MustSpend(reserveFull, money, cost, false), Is.EqualTo(expected));

        // Battle 20261214_190313: a purchase dropped the bank under the entry line and must-spend flipped 17 times in
        // 3 min. Once on, it holds down to the release share of the replacement cost.
        [Test]
        public void MustSpend_HoldsUntilTheBankFallsUnderTheReleaseLine()
        {
            const float COST = 100f;
            float release = EnemyMustSpendRule.RELEASE_COST_SHARE * COST;
            Assert.That(EnemyMustSpendRule.MustSpend(true, 0.9f * COST, COST, false), Is.False, "Not yet on.");
            Assert.That(EnemyMustSpendRule.MustSpend(true, 0.9f * COST, COST, true), Is.True, "Held after a purchase.");
            Assert.That(EnemyMustSpendRule.MustSpend(true, release - 1f, COST, true), Is.False, "Released.");
            Assert.That(EnemyMustSpendRule.MustSpend(false, COST, COST, true), Is.False, "Reserve no longer full.");
        }

        // Spectator battle 2026-12-05 21:38: one ship death dropped the reserve below the cap and must-spend flipped
        // every second. The reserve stays full for the hold after the cap was last reached.
        [Test]
        public void IsReserveFull_HoldsAfterTheCapForTheHoldSeconds()
        {
            float hold = EnemyMustSpendRule.RESERVE_FULL_HOLD_SECONDS;
            Assert.That(EnemyMustSpendRule.IsReserveFull(true, 100f, float.NegativeInfinity), Is.True);
            Assert.That(EnemyMustSpendRule.IsReserveFull(false, 100f, 100f - hold), Is.True);
            Assert.That(EnemyMustSpendRule.IsReserveFull(false, 100f, 100f - hold - 1f), Is.False);
            Assert.That(EnemyMustSpendRule.IsReserveFull(false, 100f, float.NegativeInfinity), Is.False);
            Assert.That(EnemyMustSpendRule.IsReserveFull(false, 5f, 300f), Is.False, "A time from before a reset.");
        }

        [Test]
        public void FleetReplacementCost_IsTheCapAtTheAveragePricePerSlot()
        {
            Assert.That(EnemyMustSpendRule.FleetReplacementCost(3000f, 30f, 120), Is.EqualTo(12000f).Within(1e-3f));
            Assert.That(float.IsPositiveInfinity(EnemyMustSpendRule.FleetReplacementCost(0f, 0f, 120)), Is.True);
        }

        [Test]
        public void Scuttle_NeedsEveryCondition()
        {
            Assert.That(EnemyScuttleRule.ShouldScuttle(true, false, true, true, false), Is.True);
            Assert.That(EnemyScuttleRule.ShouldScuttle(false, false, true, true, false), Is.False, "Population not needed.");
            Assert.That(EnemyScuttleRule.ShouldScuttle(true, true, true, true, false), Is.False, "Never a hero or unique ship.");
            Assert.That(EnemyScuttleRule.ShouldScuttle(true, false, false, true, false), Is.False, "Engines work.");
            Assert.That(EnemyScuttleRule.ShouldScuttle(true, false, true, false, false), Is.False, "Not alone.");
            Assert.That(EnemyScuttleRule.ShouldScuttle(true, false, true, true, true), Is.False, "Near a fight or asset.");
        }

        [Test]
        public void FieldCapacity_IsAShareUntilAFightIsUnequalOrTheShipIsAFlagship()
        {
            const int CAP = 120;
            int share = EnemyFieldCapacityRule.GetFieldCapacity(CAP, 1, false);
            Assert.That(share, Is.LessThan(CAP).And.GreaterThan(0));
            Assert.That(EnemyFieldCapacityRule.GetFieldCapacity(CAP, 1, true), Is.EqualTo(CAP));
            Assert.That(EnemyFieldCapacityRule.GetFieldCapacity(CAP, EnemyFieldCapacityRule.FLAGSHIP_CAPACITY, false),
                Is.EqualTo(CAP));
        }

        [Test]
        public void AbilityDamage_AddsPerClassDamageOverTheCastCycle()
        {
            DamageMatrixData matrix =
                AssetDatabase.LoadAssetAtPath<DamageMatrixData>("Assets/Settings/Data/Models/Weapon/DamageMatrixData.asset");
            Assert.That(matrix, Is.Not.Null);
            var rate = new AbilityDamageRate(TestDamageTypes.SUPERLASER, 1000f, 50f,
                target => target == ShipClass.Dreadnought ? 2f : 0f);
            Assert.That(rate.DamagePerSecond, Is.EqualTo(20f).Within(1e-4f));

            UnitCombatProfile without = UnitCombatProfileFactory.Create(ShipClass.BattleCruiser, 1f, 1f,
                Array.Empty<WeaponLoadoutEntry>(), null, matrix, Array.Empty<UnitCombatProfile>());
            UnitCombatProfile with = UnitCombatProfileFactory.Create(ShipClass.BattleCruiser, 1f, 1f,
                Array.Empty<WeaponLoadoutEntry>(), null, matrix, Array.Empty<UnitCombatProfile>(),
                abilities: new[] { rate });

            float Total(UnitCombatProfile profile, ShipClass target) =>
                profile.HullDps(target) + profile.PiercingDps(target) + profile.ShieldDps(target);
            Assert.That(Total(without, ShipClass.Dreadnought), Is.Zero);
            Assert.That(Total(with, ShipClass.Dreadnought), Is.GreaterThan(0f));
            Assert.That(Total(with, ShipClass.Fighter), Is.Zero);
        }
    }
}
