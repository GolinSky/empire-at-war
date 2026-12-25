using EmpireAtWar.Battle.Entities.Ships;
using System;
using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Editor;
using EmpireAtWar.Ui.Hud.Flow;
using EmpireAtWar.Ui.Hud.ShipSelection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [TestFixture, Category("Ui")]
    public sealed class EndGameLossCatalogTests
    {
        private const string CATALOG_FOLDER = "Assets/Settings/Data/Factions/Shared/";
        private const string SITE_DATA = "Assets/Settings/Data/Models/CaptureSites/CaptureSiteData.asset";

        private EndGameLossCatalog _catalog;

        [SetUp]
        public void SetUp() => _catalog = new EndGameLossCatalog(null, null, null,
            AssetDatabase.LoadAssetAtPath<DefendPlatformCatalog>(CATALOG_FOLDER + "DefendPlatformCatalog.asset"),
            AssetDatabase.LoadAssetAtPath<MiningFacilityCatalog>(CATALOG_FOLDER + "MiningFacilityCatalog.asset"),
            AssetDatabase.LoadAssetAtPath<CaptureSiteData>(SITE_DATA), null);

        [Test]
        public void Describe_ResolvesEveryMiningFacilityType()
        {
            foreach (MiningFacilityDefinition facility in EditorStructureCatalog.LoadFacilities().Facilities)
                Assert.DoesNotThrow(() => _catalog.Describe(
                    new[] { new BattleUnitLoss(BattleLossKind.MiningFacility, (int)facility.FacilityType, 1) }), facility.Key);
        }

        [Test]
        public void Describe_ResolvesEveryDefendPlatformType()
        {
            foreach (DefendPlatformDefinition platform in EditorStructureCatalog.LoadPlatforms().Platforms)
                Assert.DoesNotThrow(() => _catalog.Describe(
                    new[] { new BattleUnitLoss(BattleLossKind.DefendPlatform, (int)platform.PlatformType, 1) }), platform.Key);
        }

        [Test]
        public void Describe_NamesShipsAndSquadronsThatNoRosterFields()
        {
            // Old saves keep losses of units since retired from every roster.
            var factions = AssetDatabase.LoadAssetAtPath<FactionCatalog>(CATALOG_FOLDER + "FactionCatalog.asset");
            var catalog = new EndGameLossCatalog(factions, new NoIcons(), null, null, null, null,
                EditorUnitCatalog.Load());
            foreach (ShipType type in EditorUnitCatalog.Load().Ships.Select(ship => ship.TypeId.ShipType))
                if (!factions.TryGetShipFactionData(type, out _))
                    Assert.That(catalog.Describe(new[] { new BattleUnitLoss(BattleLossKind.Ship, (int)type, 1) })[0].Name,
                        Is.Not.Empty, UnitKeys.Get(type));
            foreach (SquadronType type in EditorUnitCatalog.Load().Squadrons.Select(squadron => squadron.TypeId.SquadronType))
                if (!factions.TryGetSquadronFactionData(type, out _))
                    Assert.That(catalog.Describe(new[] { new BattleUnitLoss(BattleLossKind.Squadron, (int)type, 1) })[0].Name,
                        Is.Not.Empty, UnitKeys.Get(type));
        }

        private sealed class NoIcons : IShipIconProvider
        {
            public Sprite GetShipIcon(ShipType shipType) => null;
            public Sprite GetSquadronIcon(SquadronType squadronType) => null;
        }
    }
}
