using System;
using System.Linq;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using NUnit.Framework;
using UnityEditor;

namespace EmpireAtWar.Tests.Editor
{
    [Category("GameFlow")]
    public sealed class BattleRulesTests
    {
        [Test]
        public void NoBannedClass_AllowsEveryShip()
        {
            var rules = new BattleRules(10);

            Assert.That(rules.BansShips, Is.False);
            foreach (ShipClass shipClass in Enum.GetValues(typeof(ShipClass)))
            {
                Assert.That(rules.Allows(shipClass), Is.True, shipClass.ToString());
            }
        }

        [Test]
        public void BannedClass_IsTheOnlyOneRefused()
        {
            var rules = new BattleRules(10, ShipClass.Dreadnought);

            Assert.That(rules.BansShips, Is.True);
            Assert.That(rules.Allows(ShipClass.Dreadnought), Is.False);
            Assert.That(rules.Allows(ShipClass.Capital), Is.True);
        }

        [Test]
        public void Catalog_HasRulesForEveryRuleset()
        {
            BattleRulesCatalog catalog = AssetDatabase.LoadAssetAtPath<BattleRulesCatalog>(AssetDatabase.GUIDToAssetPath(
                AssetDatabase.FindAssets("t:" + nameof(BattleRulesCatalog)).Single()));

            foreach (BattleRuleset ruleset in Enum.GetValues(typeof(BattleRuleset)))
            {
                Assert.That(catalog.Get(ruleset).MaxUnitCapacity, Is.Positive, ruleset.ToString());
            }
            Assert.That(catalog.Get(BattleRuleset.Standard).BansShips, Is.False);
        }
    }
}
