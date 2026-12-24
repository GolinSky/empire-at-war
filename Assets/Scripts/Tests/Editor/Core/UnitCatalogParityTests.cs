using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using ShipEntity = EmpireAtWar.Battle.Entities.Ships.Ship;
using SquadronEntity = EmpireAtWar.Battle.Entities.Squadrons.Squadron;

namespace EmpireAtWar.Tests.Editor
{
    // Every unit keeps its released id and key, and its definition names assets the game can load.
    [Category("Core")]
    public sealed class UnitCatalogParityTests
    {
        private const int UNKNOWN_ID = -1;
        private const string UNKNOWN_KEY = "NoSuchUnit";

        private UnitCatalog _catalog;

        [OneTimeSetUp]
        public void LoadAssets()
        {
            _catalog = EditorUnitCatalog.Load();
        }

        [Test]
        public void Catalog_KeepsTheIdAndKeyOfEveryReleasedUnit()
        {
            Assert.That(Identities(_catalog.Ships), Is.Unique.And.SupersetOf(ReleasedUnits.SHIPS));
            Assert.That(Identities(_catalog.Squadrons), Is.Unique.And.SupersetOf(ReleasedUnits.SQUADRONS));
        }

        [Test]
        public void Keys_AreNotEmptyAndUniqueOverShipsAndSquadrons()
        {
            string[] keys = AllDefinitions().Select(definition => definition.Key).ToArray();

            Assert.That(keys.Any(string.IsNullOrWhiteSpace), Is.False);
            Assert.That(keys, Is.Unique);
        }

        // EditModeTestSetUp registers the keys the way the project start does.
        [Test]
        public void UnitKeys_AreTheCatalogKeysAndTheNumberForAnUnknownId()
        {
            foreach (UnitDefinition definition in AllDefinitions())
            {
                Assert.That(UnitKeys.Get(definition.TypeId), Is.EqualTo(definition.Key));
                Assert.That(definition.TypeId.ToString(), Is.EqualTo(definition.Key));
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
        public void Definitions_NameExistingAssetsOfTheRightType()
        {
            foreach (ShipDefinition definition in _catalog.Ships)
            {
                AssertLoads<ShipData>(definition, definition.Data.AssetGUID);
                AssertComponent<ShipEntity>(definition, definition.View.AssetGUID);
            }

            foreach (SquadronDefinition definition in _catalog.Squadrons)
            {
                AssertLoads<SquadronData>(definition, definition.Data.AssetGUID);
                AssertComponent<SquadronEntity>(definition, definition.View.AssetGUID);
            }

            foreach (UnitDefinition definition in AllDefinitions())
            {
                AssertComponent<UnitSpawnView>(definition, definition.ReinforcementPreview.AssetGUID);
                Assert.That(definition.Icon != null, Is.True, $"{definition.Key}: icon");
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

        private static string[] Identities(IEnumerable<UnitDefinition> definitions) =>
            definitions.Select(definition => $"{definition.Id} {definition.Key}").ToArray();

        private static T AssertLoads<T>(UnitDefinition definition, string guid) where T : Object
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(asset != null, Is.True, $"{definition.Key}: no {typeof(T).Name} at '{path}' ({guid})");
            return asset;
        }

        private static void AssertComponent<T>(UnitDefinition definition, string guid) where T : Component
        {
            GameObject prefab = AssertLoads<GameObject>(definition, guid);
            Assert.That(prefab.GetComponent<T>() != null, Is.True, $"{definition.Key}: {prefab.name} has no {typeof(T).Name}");
        }

        private IEnumerable<UnitDefinition> AllDefinitions() =>
            _catalog.Ships.Concat<UnitDefinition>(_catalog.Squadrons);
    }
}
