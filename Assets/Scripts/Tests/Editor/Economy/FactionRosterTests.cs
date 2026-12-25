using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Platform.Assets;
using NUnit.Framework;
using UnityEditor;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>What the shipped rulesets leave in each faction's roster.</summary>
    [Category("Economy")]
    public sealed class FactionRosterTests
    {
        private CachedAssetService _assets;
        private FactionCatalog _factions;
        private UnitCatalog _units;

        [SetUp]
        public void SetUp()
        {
            _assets = new CachedAssetService(new AddressableHandleLoader());
            _factions = _assets.Load<FactionCatalog>(nameof(FactionCatalog));
            _units = _assets.Load<UnitCatalog>(nameof(UnitCatalog));
        }

        [TearDown]
        public void TearDown() => _assets.Dispose();

        [Test]
        public void ClassicRoster_HoldsExactlyTheShipsOfAllowedClasses_AndKeepsTheDefinition()
        {
            BattleRules rules = GetRules(BattleRuleset.Classic);
            Assert.That(rules.BansShips, Is.True);
            foreach (FactionDefinition definition in _factions.Factions)
            {
                int definitionCount = definition.Ships.Count;
                ShipType[] allowed = definition.Ships.Keys
                    .Where(ship => !rules.BannedShipClasses.Contains(GetShipClass(ship))).ToArray();

                FactionRoster roster = CreateRoster(definition, rules);

                Assert.That(roster.Ships.Keys, Is.EquivalentTo(allowed), definition.name);
                foreach (ShipType ship in allowed)
                {
                    Assert.That(roster.Ships[ship], Is.SameAs(definition.Ships[ship]), $"{definition.name}: {UnitKeys.Get(ship)}");
                }

                Assert.That(definition.Ships, Has.Count.EqualTo(definitionCount), definition.name);
            }
        }

        [Test]
        public void StandardRoster_HoldsEveryShipOfTheDefinition()
        {
            BattleRules rules = GetRules(BattleRuleset.Standard);
            foreach (FactionDefinition definition in _factions.Factions)
            {
                Assert.That(CreateRoster(definition, rules).Ships.Keys, Is.EquivalentTo(definition.Ships.Keys),
                    definition.name);
            }
        }

        [TestCase(BattleRuleset.Standard)]
        [TestCase(BattleRuleset.Classic)]
        public void Roster_LeavesOutOnlyWhatTheBattleSwitchesOff(BattleRuleset ruleset)
        {
            foreach (FactionDefinition definition in _factions.Factions)
            {
                foreach (BattleFeatures removed in new[]
                         {
                             BattleFeatures.None, BattleFeatures.DefendPlatforms, BattleFeatures.Research,
                             BattleFeatures.MiningSites, BattleFeatures.SuperWeapons
                         })
                {
                    FactionRoster roster = CreateRoster(definition, GetRules(ruleset), BattleFeatures.All & ~removed);
                    string label = $"{definition.name} without {removed}";
                    Assert.That(roster.DefendPlatforms.Count == 0, Is.EqualTo(removed == BattleFeatures.DefendPlatforms), label);
                    Assert.That(roster.ResearchLines.Count == 0, Is.EqualTo(removed == BattleFeatures.Research), label);
                    Assert.That(roster.MiningFacilities.Count == 0, Is.EqualTo(removed == BattleFeatures.MiningSites), label);
                    Assert.That(roster.SuperWeapons.Count == 0, Is.EqualTo(removed == BattleFeatures.SuperWeapons), label);
                }

                Assert.That(definition.ResearchLines, Is.Not.Empty, definition.name);
            }
        }

        [Test]
        public void EveryRosterRow_NamesAnotherUnitOfTheCatalog()
        {
            foreach (FactionDefinition definition in _factions.Factions)
            {
                AssertRows(definition, "shipRoster", _units.Ships, definition.Ships.Count);
                AssertRows(definition, "squadronRoster", _units.Squadrons, definition.Squadrons.Count);
            }
        }

        [Test]
        public void EveryDockShip_IsInTheShipsOfItsFaction_Once()
        {
            foreach (FactionDefinition definition in _factions.Factions)
            {
                Assert.That(definition.DockShips, Is.SubsetOf(definition.Ships.Keys), definition.name);
                Assert.That(definition.DockShips, Is.Unique, definition.name);
            }

            Assert.That(_factions.Factions.Any(definition => definition.DockShips.Count > 0), Is.True,
                "No faction sells a ship at the dock.");
        }

        // The pirate ships belong to no faction, so each roster stores its own copy of the same entry.
        [TestCase(TestUnits.INTERCEPTOR_FRIGATE)]
        [TestCase(TestUnits.IPV1)]
        [TestCase(TestUnits.MANDALORIAN_KELDABE)]
        public void PirateShip_IsADockShipOfEveryFaction_WithTheSameEntry(ShipType ship)
        {
            foreach (FactionDefinition seller in _factions.Factions)
            {
                Assert.That(seller.DockShips, Has.Member(ship), seller.name);
                Assert.That(seller.Ships.Keys, Has.Member(ship), seller.name);
            }

            FactionData first = _factions.Factions[0].Ships[ship];
            foreach (FactionDefinition seller in _factions.Factions)
            {
                FactionData entry = seller.Ships[ship];
                Assert.That(entry.DisplayName, Is.EqualTo(first.DisplayName).And.Not.Empty, seller.name);
                Assert.That(entry.Name, Is.EqualTo(first.Name).And.Not.Empty, seller.name);
                Assert.That(entry.Role, Is.EqualTo(first.Role), seller.name);
                Assert.That(entry.Description, Is.EqualTo(first.Description), seller.name);
                Assert.That(entry.Icon, Is.SameAs(first.Icon), seller.name);
                Assert.That(entry.IconKey, Is.EqualTo(first.IconKey), seller.name);
                Assert.That(entry.IsHero, Is.EqualTo(first.IsHero), seller.name);
                Assert.That(entry.IsUnique, Is.EqualTo(first.IsUnique), seller.name);
                Assert.That(entry.Price, Is.EqualTo(first.Price), seller.name);
                Assert.That(entry.BuildTime, Is.EqualTo(first.BuildTime), seller.name);
                Assert.That(entry.UnitCapacity, Is.EqualTo(first.UnitCapacity), seller.name);
                Assert.That(entry.AvailableLevel, Is.EqualTo(first.AvailableLevel), seller.name);
                Assert.That(entry.MaxCount, Is.EqualTo(first.MaxCount), seller.name);
            }
        }

        [Test]
        public void ClassicRoster_OffersNoLastTierThatImprovesOnlyBannedClasses_AndKeepsTheDefinition()
        {
            BattleRules rules = GetRules(BattleRuleset.Classic);
            foreach (FactionDefinition definition in _factions.Factions)
            {
                Dictionary<ResearchType, ResearchTierData[]> original =
                    definition.ResearchLines.ToDictionary(line => line.Key, line => line.Value.Tiers.ToArray());

                FactionRoster roster = CreateRoster(definition, rules);

                Assert.That(roster.ResearchLines.Keys, Is.EquivalentTo(original.Keys), definition.name);
                foreach (ResearchType type in original.Keys)
                {
                    string label = $"{definition.name}: {ResearchKeys.Get(type)}";
                    ResearchTierData[] tiers = roster.ResearchLines[type].Tiers;
                    Assert.That(tiers, Is.Not.Empty, label);
                    Assert.That(tiers, Is.EqualTo(original[type].Take(tiers.Length)), label);
                    Assert.That(definition.ResearchLines[type].Tiers, Is.EqualTo(original[type]), label);
                    if (tiers.Length > 1)
                    {
                        AssertNotOnlyForBannedClasses(tiers[tiers.Length - 1], tiers[tiers.Length - 2], rules, label);
                    }

                    if (tiers.Length < rules.LimitTiers(type, original[type].Length))
                    {
                        ShipClass[] changed = GetChangedClasses(original[type][tiers.Length], tiers[tiers.Length - 1]);
                        Assert.That(changed, Is.Not.Empty.And.SubsetOf(rules.BannedShipClasses), $"{label} lost a useful tier");
                    }
                }

                Assert.That(roster.ResearchLines.Any(line => line.Value.Tiers.Length < original[line.Key].Length), Is.True,
                    $"{definition.name}: no shipped line was trimmed");
            }
        }

        [Test]
        public void ClassicRoster_DropsTheLastFortificationTier_StandardKeepsIt()
        {
            BattleRules classic = GetRules(BattleRuleset.Classic);
            BattleRules standard = GetRules(BattleRuleset.Standard);
            foreach (FactionDefinition definition in _factions.Factions)
            {
                ResearchTierData[] original = definition.ResearchLines[TestResearch.FORTIFIED_STRUCTURES].Tiers;

                Assert.That(CreateRoster(definition, classic).ResearchLines[TestResearch.FORTIFIED_STRUCTURES].Tiers,
                    Is.EqualTo(original.Take(original.Length - 1)), definition.name);
                Assert.That(CreateRoster(definition, standard).ResearchLines[TestResearch.FORTIFIED_STRUCTURES].Tiers,
                    Is.EqualTo(original), definition.name);
            }
        }

        [Test]
        public void ClassicRoster_KeepsEveryOrbitalWeaponsTier()
        {
            // The tiers have no effects: the superweapons read the number of completed tiers.
            BattleRules rules = GetRules(BattleRuleset.Classic);
            foreach (FactionDefinition definition in _factions.Factions)
            {
                Assert.That(CreateRoster(definition, rules).ResearchLines[TestResearch.ORBITAL_WEAPONS].Tiers,
                    Is.EqualTo(definition.ResearchLines[TestResearch.ORBITAL_WEAPONS].Tiers), definition.name);
            }
        }

        [Test]
        public void StandardRoster_SharesTheResearchLinesOfTheDefinition()
        {
            BattleRules rules = GetRules(BattleRuleset.Standard);
            foreach (FactionDefinition definition in _factions.Factions)
            {
                Assert.That(CreateRoster(definition, rules).ResearchLines, Is.SameAs(definition.ResearchLines),
                    definition.name);
            }
        }

        private static void AssertRows(FactionDefinition definition, string roster,
            IReadOnlyList<UnitDefinition> catalog, int unitCount)
        {
            SerializedProperty rows = new SerializedObject(definition).FindProperty(roster);
            Object[] units = Enumerable.Range(0, rows.arraySize)
                .Select(row => rows.GetArrayElementAtIndex(row).FindPropertyRelative("unit").objectReferenceValue).ToArray();
            string label = $"{definition.name}: {roster}";
            Assert.That(units, Is.Not.Empty.And.SubsetOf(catalog), label);
            Assert.That(units, Is.Unique, label);
            Assert.That(units, Has.Length.EqualTo(unitCount), label);
        }

        private static void AssertNotOnlyForBannedClasses(ResearchTierData tier, ResearchTierData previous,
            BattleRules rules, string label)
        {
            ShipClass[] changed = GetChangedClasses(tier, previous);
            Assert.That(changed.Length == 0 || changed.Any(rules.Allows), Is.True, $"{label} ends in a useless tier");
        }

        private static ShipClass[] GetChangedClasses(ResearchTierData tier, ResearchTierData previous) =>
            Enum.GetValues(typeof(ShipClass)).Cast<ShipClass>()
                .Where(shipClass => Enum.GetValues(typeof(ResearchStat)).Cast<ResearchStat>().Any(stat =>
                    tier.GetMultiplier(stat, shipClass) != previous.GetMultiplier(stat, shipClass)))
                .ToArray();

        private BattleRules GetRules(BattleRuleset ruleset) =>
            _assets.Load<BattleRulesCatalog>(nameof(BattleRulesCatalog)).Get(ruleset);

        private ShipClass GetShipClass(ShipType ship) =>
            _assets.Load<ShipData>(_units.GetShip(ship).Data.AssetGUID).ShipClass;

        private FactionRoster CreateRoster(FactionDefinition definition, BattleRules rules,
            BattleFeatures features = BattleFeatures.All) => new FactionRoster(
            definition,
            _assets.Load<MiningFacilityCatalog>(nameof(MiningFacilityCatalog)),
            _assets.Load<DefendPlatformCatalog>(nameof(DefendPlatformCatalog)),
            _assets.Load<SuperWeaponCatalog>(nameof(SuperWeaponCatalog)),
            rules, _assets, _units, features);
    }
}
