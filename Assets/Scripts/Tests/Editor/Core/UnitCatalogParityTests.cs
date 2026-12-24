using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Ui.Hud.ShipSelection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Tests.Editor
{
    // While the enum-keyed registries and the unit definitions both exist, they must name the same assets.
    // Fix failures with Tools/Units/Sync Unit Definitions From Enums.
    [Category("Core")]
    public sealed class UnitCatalogParityTests
    {
        private const string CATALOG_PATH = "Assets/Settings/Data/Units/UnitCatalog.asset";
        private const string SHIPS_DATA_PATH = "Assets/Settings/Data/Ship/Shared/ShipsData.asset";
        private const string REINFORCEMENT_DATA_PATH = "Assets/Settings/Data/Reinforcement/ReinforcementData.asset";
        private const string SHIP_UI_DATA_PATH = "Assets/Settings/Data/Models/ShipUi/ShipUiData.asset";
        private const string RESYNC_HINT = "Run Tools/Units/Sync Unit Definitions From Enums.";
        private const int UNKNOWN_ID = -1;
        private const string UNKNOWN_KEY = "NoSuchUnit";

        private UnitCatalog _catalog;
        private ReinforcementData _previews;
        private ShipUiData _icons;

        [OneTimeSetUp]
        public void LoadAssets()
        {
            _catalog = Load<UnitCatalog>(CATALOG_PATH);
            _previews = Load<ReinforcementData>(REINFORCEMENT_DATA_PATH);
            _icons = Load<ShipUiData>(SHIP_UI_DATA_PATH);
        }

        [Test]
        public void Catalog_HasExactlyOneDefinitionPerEnumMember()
        {
            AssertSameIdentities<ShipType>(_catalog.Ships);
            AssertSameIdentities<SquadronType>(_catalog.Squadrons);
        }

        [Test]
        public void Keys_AreNotEmptyAndUniqueOverShipsAndSquadrons()
        {
            string[] keys = AllDefinitions().Select(definition => definition.Key).ToArray();

            Assert.That(keys.Any(string.IsNullOrWhiteSpace), Is.False, RESYNC_HINT);
            Assert.That(keys, Is.Unique);
        }

        // UnitKeysSetUp registers the keys the way the project start does.
        [Test]
        public void UnitKeys_AreTheCatalogKeysAndTheNumberForAnUnknownId()
        {
            foreach (UnitDefinition definition in AllDefinitions())
            {
                Assert.That(UnitKeys.Get(definition.TypeId), Is.SameAs(definition.Key));
                Assert.That(definition.TypeId.ToString(), Is.SameAs(definition.Key));
            }

            Assert.That(UnitKeys.Get(UnitTypeId.FromShipId(UNKNOWN_ID)), Is.EqualTo("-1"));
        }

        [Test]
        public void RequestIds_AreTheCatalogKeys()
        {
            foreach (ShipDefinition ship in _catalog.Ships)
            {
                Assert.That(new ShipUnitRequest(new FactionData(), ship.TypeId.ShipType).Id, Is.EqualTo(ship.Key));
            }

            foreach (SquadronDefinition squadron in _catalog.Squadrons)
            {
                Assert.That(new SquadronUnitRequest(new FactionData(), squadron.TypeId.SquadronType).Id,
                    Is.EqualTo(squadron.Key));
            }
        }

        [Test]
        public void ShipDefinitions_NameTheAssetsOfTheOldRegistries()
        {
            ShipsData ships = Load<ShipsData>(SHIPS_DATA_PATH);
            foreach (ShipType type in Enum.GetValues(typeof(ShipType)))
            {
                Assert.That(_catalog.TryGetShip((int)type, out ShipDefinition definition), Is.True, Hint(type, "definition"));
                Assert.That(definition.Data.AssetGUID, Is.EqualTo(ships.GetShipDataPath(type)), Hint(type, "data"));
                AssertSharedAssets(type, definition, ShipAssets.GetViewKey(type), _previews.GetSpawnPrefabKey(type),
                    _icons.GetShipIcon(type));
            }
        }

        [Test]
        public void SquadronDefinitions_NameTheAssetsOfTheOldRegistries()
        {
            foreach (SquadronType type in Enum.GetValues(typeof(SquadronType)))
            {
                Assert.That(_catalog.TryGetSquadron((int)type, out SquadronDefinition definition), Is.True,
                    Hint(type, "definition"));
                Assert.That(definition.Data.AssetGUID, Is.EqualTo(ResolveGuid(SquadronAssets.GetDataKey(type))),
                    Hint(type, "data"));
                AssertSharedAssets(type, definition, SquadronAssets.GetViewKey(type), _previews.GetSpawnPrefabKey(type),
                    _icons.GetSquadronIcon(type));
            }
        }

        [Test]
        public void Lookups_FindEveryDefinition()
        {
            foreach (UnitDefinition definition in AllDefinitions())
            {
                Assert.That(_catalog.TryGet(definition.TypeId, out UnitDefinition byId), Is.True, definition.Key);
                Assert.That(byId, Is.SameAs(definition), definition.Key);
                Assert.That(_catalog.Get(definition.TypeId), Is.SameAs(definition), definition.Key);
                Assert.That(_catalog.TryGetByKey(definition.Key, out UnitDefinition byKey), Is.True, definition.Key);
                Assert.That(byKey, Is.SameAs(definition), definition.Key);
            }
        }

        [Test]
        public void Lookups_RejectUnknownUnits()
        {
            Assert.That(_catalog.TryGet(UnitTypeId.FromShipId(UNKNOWN_ID), out _), Is.False);
            Assert.That(_catalog.TryGet(UnitTypeId.FromSquadronId(UNKNOWN_ID), out _), Is.False);
            Assert.That(_catalog.TryGetByKey(UNKNOWN_KEY, out _), Is.False);
            string unknownId = UNKNOWN_ID.ToString();
            Assert.That(() => _catalog.Get(UnitTypeId.FromShipId(UNKNOWN_ID)),
                Throws.TypeOf<KeyNotFoundException>().With.Message.Contains(unknownId));
            Assert.That(() => _catalog.GetShip((ShipType)UNKNOWN_ID),
                Throws.TypeOf<KeyNotFoundException>().With.Message.Contains(unknownId));
            Assert.That(() => _catalog.GetSquadron((SquadronType)UNKNOWN_ID),
                Throws.TypeOf<KeyNotFoundException>().With.Message.Contains(unknownId));
        }

        private static void AssertSameIdentities<TEnum>(IEnumerable<UnitDefinition> definitions) where TEnum : Enum
        {
            string[] expected = Enum.GetValues(typeof(TEnum)).Cast<TEnum>()
                .Select(member => $"{Convert.ToInt32(member)} {member}").ToArray();
            string[] actual = definitions.Select(definition => $"{definition.Id} {definition.Key}").ToArray();

            Assert.That(actual, Is.EquivalentTo(expected), $"{typeof(TEnum).Name}: {RESYNC_HINT}");
        }

        private static void AssertSharedAssets(Enum type, UnitDefinition definition, string viewKey, string previewGuid,
            Sprite icon)
        {
            Assert.That(definition.View.AssetGUID, Is.EqualTo(ResolveGuid(viewKey)), Hint(type, "view"));
            Assert.That(definition.ReinforcementPreview.AssetGUID, Is.EqualTo(previewGuid), Hint(type, "preview"));
            Assert.That(definition.Icon, Is.Not.Null.And.SameAs(icon), Hint(type, "icon"));
        }

        private static string Hint(Enum type, string field) => $"{type} {field}: {RESYNC_HINT}";

        private static string ResolveGuid(string key) =>
            AssetDatabase.AssetPathToGUID(RenameSafetyLookup.ResolveAssetPath(key));

        private static T Load<T>(string path) where T : Object
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(asset, Is.Not.Null, path);
            return asset;
        }

        private IEnumerable<UnitDefinition> AllDefinitions() =>
            _catalog.Ships.Concat<UnitDefinition>(_catalog.Squadrons);
    }
}
