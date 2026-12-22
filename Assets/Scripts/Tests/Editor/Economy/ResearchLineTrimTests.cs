using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>Which last tiers a research line loses when the rules ban ship classes.</summary>
    [Category("Economy")]
    public sealed class ResearchLineTrimTests
    {
        private readonly BattleRules _rules = new BattleRules(10, ShipClass.BattleCruiser, ShipClass.Dreadnought);

        [Test]
        public void LastTiersThatOnlyAddBannedClasses_AreDropped_AndTheSourceLineIsKept()
        {
            ResearchTierData first = Tier(Effect(ResearchStat.WeaponDamage, 1.2f, ShipClass.Corvette));
            ResearchTierData second = Tier(Effect(ResearchStat.WeaponDamage, 1.2f, ShipClass.Corvette,
                ShipClass.BattleCruiser));
            ResearchTierData third = Tier(Effect(ResearchStat.WeaponDamage, 1.2f, ShipClass.Corvette,
                ShipClass.BattleCruiser, ShipClass.Dreadnought));
            var line = new ResearchLineData(new[] { first, second, third });

            Assert.That(line.TrimFor(_rules).Tiers, Is.EqualTo(new[] { first }));
            Assert.That(line.Tiers, Is.EqualTo(new[] { first, second, third }));
        }

        [Test]
        public void SameEffectsWrittenDifferently_AreStillTheSameForAnAllowedClass()
        {
            AssertTrimmed(
                Tier(Effect(ResearchStat.Speed, 1.2f, ShipClass.Corvette, ShipClass.Frigate)),
                Tier(Effect(ResearchStat.Speed, 1.2f, ShipClass.Frigate),
                    Effect(ResearchStat.Speed, 1.2f, ShipClass.Dreadnought, ShipClass.Corvette)));
        }

        [Test]
        public void LastTierWithAnotherValueForAnAllowedClass_IsKept()
        {
            AssertKept(
                Tier(Effect(ResearchStat.WeaponDamage, 1.2f, ShipClass.Corvette)),
                Tier(Effect(ResearchStat.WeaponDamage, 1.3f, ShipClass.Corvette, ShipClass.Dreadnought)));
        }

        [TestCase(ResearchStat.Speed, ShipClass.Corvette)]
        [TestCase(ResearchStat.WeaponDamage, ShipClass.Fighter)]
        [TestCase(ResearchStat.Income, ShipClass.Dreadnought)]
        [TestCase(ResearchStat.StationIncome, ShipClass.Dreadnought)]
        public void LastTierThatAlsoChangesSomethingElse_IsKept(ResearchStat stat, ShipClass shipClass)
        {
            AssertKept(
                Tier(Effect(ResearchStat.WeaponDamage, 1.2f, ShipClass.Corvette)),
                Tier(Effect(ResearchStat.WeaponDamage, 1.2f, ShipClass.Corvette, ShipClass.Dreadnought),
                    Effect(stat, 1.1f, shipClass)));
        }

        [Test]
        public void RedundantTierBeforeAUsefulOne_IsKept()
        {
            AssertKept(
                Tier(Effect(ResearchStat.WeaponDamage, 1.2f, ShipClass.Corvette)),
                Tier(Effect(ResearchStat.WeaponDamage, 1.2f, ShipClass.Corvette, ShipClass.Dreadnought)),
                Tier(Effect(ResearchStat.WeaponDamage, 1.4f, ShipClass.Corvette, ShipClass.Dreadnought)));
        }

        [Test]
        public void TiersWithoutEffects_AreKept()
        {
            AssertKept(Tier(), Tier());
        }

        [Test]
        public void FirstTier_IsKeptEvenForABannedClassOnly()
        {
            AssertKept(Tier(Effect(ResearchStat.WeaponDamage, 1.2f, ShipClass.Dreadnought)));
        }

        private void AssertTrimmed(ResearchTierData first, ResearchTierData dropped) =>
            Assert.That(new ResearchLineData(new[] { first, dropped }).TrimFor(_rules).Tiers,
                Is.EqualTo(new[] { first }));

        private void AssertKept(params ResearchTierData[] tiers) =>
            Assert.That(new ResearchLineData(tiers).TrimFor(_rules).Tiers, Is.EqualTo(tiers));

        private static ResearchTierData Tier(params string[] effects) =>
            JsonUtility.FromJson<ResearchTierData>($"{{\"effects\":[{string.Join(",", effects)}]}}");

        private static string Effect(ResearchStat stat, float multiplier, params ShipClass[] shipClasses) =>
            $"{{\"stat\":{(int)stat},\"multiplier\":{JsonNumber(multiplier)}," +
            $"\"shipClasses\":[{string.Join(",", shipClasses.Select(shipClass => (int)shipClass))}]}}";

        private static string JsonNumber(float value) =>
            value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}
