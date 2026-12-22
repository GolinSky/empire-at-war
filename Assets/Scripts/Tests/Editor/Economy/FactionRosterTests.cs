using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Platform.Assets;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>What the shipped rulesets leave in each faction's roster.</summary>
    [Category("Economy")]
    public sealed class FactionRosterTests
    {
        private CachedAssetService _assets;
        private FactionCatalog _factions;
        private ShipsData _shipsData;

        [SetUp]
        public void SetUp()
        {
            _assets = new CachedAssetService(new AddressableHandleLoader());
            _factions = _assets.Load<FactionCatalog>(nameof(FactionCatalog));
            _shipsData = _assets.Load<ShipsData>(nameof(ShipsData));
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
                    Assert.That(roster.Ships[ship], Is.SameAs(definition.Ships[ship]), $"{definition.name}: {ship}");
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

        private BattleRules GetRules(BattleRuleset ruleset) =>
            _assets.Load<BattleRulesCatalog>(nameof(BattleRulesCatalog)).Get(ruleset);

        private ShipClass GetShipClass(ShipType ship) =>
            _assets.Load<ShipData>(_shipsData.GetShipDataPath(ship)).ShipClass;

        private FactionRoster CreateRoster(FactionDefinition definition, BattleRules rules) => new FactionRoster(
            definition,
            _assets.Load<MiningFacilityCatalog>(nameof(MiningFacilityCatalog)),
            _assets.Load<DefendPlatformCatalog>(nameof(DefendPlatformCatalog)),
            _assets.Load<SuperWeaponCatalog>(nameof(SuperWeaponCatalog)),
            rules, _assets, _shipsData);
    }
}
