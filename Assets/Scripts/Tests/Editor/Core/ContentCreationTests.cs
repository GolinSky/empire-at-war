using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Editor.ContentCreation;
using EmpireAtWar.Editor.Validation;
using EmpireAtWar.Ui.Menu.Skirmish;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Tests.Editor
{
    // Each create function adds content with a free id to copies of the tables. The saved catalogs and the project's
    // Addressables groups stay untouched; new assets go to a folder the fixture deletes.
    [Category("Core")]
    public sealed class ContentCreationTests
    {
        private const string PARENT_FOLDER = "Assets";
        private const string FOLDER_NAME = "__RtsContentCreationTest";
        private const string FOLDER = PARENT_FOLDER + "/" + FOLDER_NAME;
        private const string NAME = "Test Content";
        private const string KEY = "TestContent";
        private const string SAME_KEY = "test content";
        private const string DATA_GROUP = "TestData";

        private readonly List<Object> _copies = new List<Object>();
        private ContentAssets _content;
        private FactionDefinition _owner;
        private AddressableAssetSettings _addressables;

        [SetUp]
        public void SetUp()
        {
            AssetDatabase.CreateFolder(PARENT_FOLDER, FOLDER_NAME);
            _content = ContentAssets.Load();
            _content.Units = Copy(_content.Units);
            _content.Factions = Copy(_content.Factions);
            _content.Weapons = Copy(_content.Weapons);
            _content.DamageMatrix = Copy(_content.DamageMatrix);
            _content.Planets = Copy(_content.Planets);
            _content.PlanetGallery = Copy(_content.PlanetGallery);
            UseOwnerCopy();

            _addressables = AddressableAssetSettings.Create("", nameof(ContentCreationTests), false, false);
            _copies.Add(_addressables);
            AddGroup("Default", true);
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(FOLDER);
            foreach (Object copy in _copies)
            {
                Object.DestroyImmediate(copy);
            }

            _copies.Clear();
        }

        [Test]
        public void Faction_IsInTheCatalogWithItsFleetJobs()
        {
            int[] usedIds = _content.Factions.Factions.Select(faction => (int)faction.FactionType).ToArray();

            CreatedContent created = FactionCreation.Create(_content, NAME, FOLDER, FOLDER);

            FactionDefinition definition = _content.Factions.GetByKey(KEY);
            AssertIdentity(created, usedIds, (int)definition.FactionType);
            Assert.That(created.Assets[0], Is.SameAs(definition));
            Assert.That(definition.DisplayName, Is.EqualTo(NAME));
            Assert.That(definition.FleetJobs, Is.SameAs(created.Assets[1]));
            Assert.That(definition.FleetJobs.Faction, Is.EqualTo(definition.FactionType));
            Assert.That(definition.FleetJobs.TemplatesData != null, Is.True);
            Assert.That(definition.Ships, Is.Empty);
            Assert.That(definition.Squadrons, Is.Empty);
            AssertRefusedWithoutChange(() => _content.Factions.Factions.Count,
                () => FactionCreation.Create(_content, SAME_KEY, FOLDER, FOLDER));
        }

        [Test]
        public void Ship_IsInTheCatalogAndTheRosterAndItsDataIsAddressable()
        {
            int[] usedIds = _content.Units.Ships.Select(ship => ship.Id).ToArray();
            AddressableAssetGroup dataGroup = AddGroup(DATA_GROUP, false);
            _addressables.CreateOrMoveEntry(_content.Units.Ships[0].Data.AssetGUID, dataGroup);
            FactionData lastRow = _owner.Ships.Values.Last();
            // The definition keeps the roster it built on that read.
            UseOwnerCopy();

            CreatedContent created = CreateShip(NAME);

            Assert.That(_content.Units.TryGetByKey(KEY, out UnitDefinition unit), Is.True);
            AssertIdentity(created, usedIds, unit.Id);
            Assert.That(created.Assets[0], Is.SameAs(unit));
            ShipDefinition definition = (ShipDefinition)unit;
            ShipData data = ContentAssets.LoadReferenced<ShipData>(definition.Data.AssetGUID);
            Assert.That(data, Is.SameAs(created.Assets[1]));
            Assert.That(data.ShipClass, Is.EqualTo(ShipClass.Frigate));
            Assert.That(data.ShieldRegenTier, Is.EqualTo(ShieldRegenTier.Frigate));
            // Both read the shared tables, which every ship needs.
            Assert.That(() => data.Height, Throws.Nothing);
            Assert.That(() => data.ShieldRegenerateValue, Throws.Nothing);

            FactionData row = _owner.Ships[definition.TypeId.ShipType];
            Assert.That(row.DisplayName, Is.EqualTo(NAME));
            Assert.That(row.Description, Is.Empty);
            Assert.That(row.Icon == null, Is.True);
            Assert.That(lastRow.Price, Is.GreaterThan(0), "the row before it has a price to copy");
            Assert.That(row.Price, Is.Zero);

            AddressableAssetEntry entry = _addressables.FindAssetEntry(definition.Data.AssetGUID);
            Assert.That(entry.parentGroup, Is.SameAs(dataGroup));
            Assert.That(entry.address, Is.EqualTo(data.name));
            AssertRefusedWithoutChange(() => _content.Units.Ships.Count, () => CreateShip(SAME_KEY));
        }

        [Test]
        public void Ship_NeedsAShipSizeClass()
        {
            AssertRefusedWithoutChange(() => _content.Units.Ships.Count, () => UnitCreation.CreateShip(_content, _addressables,
                NAME, _owner, ShipClass.Fighter, FOLDER));
        }

        [Test]
        public void Squadron_IsInTheCatalogAndTheRosterAndItsDataIsAddressable()
        {
            int[] usedIds = _content.Units.Squadrons.Select(squadron => squadron.Id).ToArray();

            CreatedContent created = CreateSquadron(NAME);

            Assert.That(_content.Units.TryGetByKey(KEY, out UnitDefinition unit), Is.True);
            AssertIdentity(created, usedIds, unit.Id);
            SquadronDefinition definition = (SquadronDefinition)unit;
            Assert.That(created.Assets[0], Is.SameAs(definition));
            Assert.That(ContentAssets.LoadReferenced<SquadronData>(definition.Data.AssetGUID), Is.SameAs(created.Assets[1]));
            Assert.That(_owner.Squadrons[definition.TypeId.SquadronType].DisplayName, Is.EqualTo(NAME));
            Assert.That(_addressables.FindAssetEntry(definition.Data.AssetGUID).parentGroup,
                Is.SameAs(_addressables.DefaultGroup), "no squadron data has an entry to follow");
            AssertRefusedWithoutChange(() => _content.Units.Squadrons.Count, () => CreateSquadron(SAME_KEY));
        }

        [Test]
        public void Units_ShareTheirKeysOverShipsAndSquadrons()
        {
            CreateShip(NAME);

            AssertRefusedWithoutChange(() => _content.Units.Squadrons.Count, () => CreateSquadron(NAME));
        }

        [Test]
        public void WeaponType_IsAFamilyRowWithDefaults()
        {
            int[] usedIds = _content.Weapons.Families.Select(rule => (int)rule.Family).ToArray();

            CreatedContent created = WeaponCreation.CreateFamily(_content.Weapons, _content.DamageMatrix, NAME);

            WeaponFamilyRule family = _content.Weapons.Families.Single(rule => rule.Key == KEY);
            AssertIdentity(created, usedIds, (int)family.Family);
            Assert.That(family.Traits, Is.EqualTo(WeaponTraits.None));
            Assert.That(family.Damage, Is.Zero);
            Assert.That(family.Size, Is.EqualTo(Vector3.one));
            Assert.That(family.ShotPrefab == null, Is.True);
            Assert.That(new WeaponRule().Check(_content), Is.Empty);
            AssertRefusedWithoutChange(() => _content.Weapons.Families.Count,
                () => WeaponCreation.CreateFamily(_content.Weapons, _content.DamageMatrix, SAME_KEY));
        }

        [Test]
        public void Weapon_IsARowUnderItsFamily()
        {
            WeaponFamily family = _content.Weapons.Families[0].Family;
            int[] usedIds = _content.Weapons.Weapons.Select(weapon => (int)weapon.WeaponType).ToArray();

            CreatedContent created = WeaponCreation.CreateWeapon(_content.Weapons, NAME, family);

            WeaponDefinition row = _content.Weapons.Weapons.Single(weapon => weapon.Key == KEY);
            AssertIdentity(created, usedIds, (int)row.WeaponType);
            Assert.That(row.DisplayName, Is.EqualTo(NAME));
            Assert.That(row.Family, Is.EqualTo(family));
            Assert.That(row.Scope, Is.EqualTo(WeaponScope.Shared));
            Assert.That(row.Unit, Is.Empty);
            Assert.That(row.DamageMultiplier, Is.EqualTo(1f));
            Assert.That(new WeaponRule().Check(_content), Is.Empty);
            AssertRefusedWithoutChange(() => _content.Weapons.Weapons.Count,
                () => WeaponCreation.CreateWeapon(_content.Weapons, SAME_KEY, family));
        }

        [Test]
        public void DamageType_IsNeutralForEveryShipClass()
        {
            int[] usedIds = _content.DamageMatrix.DamageTypes.Select(profile => (int)profile.DamageType).ToArray();

            CreatedContent created = WeaponCreation.CreateDamageType(_content.DamageMatrix, NAME);

            DamageTypeProfile row = _content.DamageMatrix.DamageTypes.Single(profile => profile.Key == KEY);
            AssertIdentity(created, usedIds, (int)row.DamageType);
            foreach (ShipClass shipClass in Enum.GetValues(typeof(ShipClass)))
            {
                Assert.That(row.Damage[shipClass], Is.EqualTo(1f), shipClass.ToString());
                Assert.That(row.Accuracy[shipClass], Is.EqualTo(1f), shipClass.ToString());
            }

            Assert.That(row.VsShield, Is.EqualTo(1f));
            Assert.That(row.StrikesHullDirectly, Is.False);
            AssertRefusedWithoutChange(() => _content.DamageMatrix.DamageTypes.Count,
                () => WeaponCreation.CreateDamageType(_content.DamageMatrix, SAME_KEY));
        }

        [Test]
        public void Planet_IsInTheCatalogAndTheGallery()
        {
            int[] usedIds = _content.Planets.Planets.Select(planet => (int)planet.PlanetType).ToArray();

            CreatedContent created = PlanetCreation.Create(_content, NAME, FOLDER);

            PlanetDefinition definition = _content.Planets.GetByKey(KEY);
            AssertIdentity(created, usedIds, (int)definition.PlanetType);
            Assert.That(created.Assets[0], Is.SameAs(definition));
            Assert.That(definition.DisplayName, Is.EqualTo(NAME));
            PlanetGalleryEntry entry = _content.PlanetGallery.Entries.Single(row => row.Planet == definition);
            Assert.That(entry.Picture == null && entry.MapPattern == null, Is.True);
            Assert.That(new PlanetRule().Check(_content).Select(finding => finding.RuleId), Is.EquivalentTo(new[]
                { PlanetRule.PREFAB, PlanetRule.ARCHETYPE, PlanetRule.GALLERY }));
            AssertRefusedWithoutChange(() => _content.Planets.Planets.Count,
                () => PlanetCreation.Create(_content, SAME_KEY, FOLDER));
        }

        [TestCase("")]
        [TestCase("  ")]
        [TestCase("Bad/Name")]
        public void Names_ThatCannotBeAKeyAreRefused(string name)
        {
            AssertRefusedWithoutChange(() => _content.Planets.Planets.Count,
                () => PlanetCreation.Create(_content, name, FOLDER));
        }

        [Test]
        public void Folders_AreBesideTheExistingAssets()
        {
            string planets = GetFolder(_content.Planets.Planets[0]);
            string ships = GetFolder(_content.GetShips().First(ship => _owner.Ships.ContainsKey(ship.TypeId.ShipType)));

            Assert.That(ContentFolders.ForPlanet(_content, NAME), Is.EqualTo(planets));
            Assert.That(ContentFolders.ForShip(_content, _owner), Is.EqualTo(ships));

            FactionCreation.Create(_content, NAME, FOLDER, FOLDER);
            Assert.That(ContentFolders.ForShip(_content, _content.Factions.GetByKey(KEY)),
                Is.EqualTo(GetParent(ships) + "/" + KEY), "a faction without ships gets its own folder");
        }

        private CreatedContent CreateShip(string name) =>
            UnitCreation.CreateShip(_content, _addressables, name, _owner, ShipClass.Frigate, FOLDER);

        private CreatedContent CreateSquadron(string name) =>
            UnitCreation.CreateSquadron(_content, _addressables, name, _owner, FOLDER);

        private void AssertIdentity(CreatedContent created, int[] usedIds, int registeredId)
        {
            Assert.That(created.Key, Is.EqualTo(KEY));
            Assert.That(registeredId, Is.EqualTo(created.Id));
            Assert.That(created.Id, Is.GreaterThan(usedIds.Max()));
            Assert.That(new ContentIdRule().Check(_content), Is.Empty);
        }

        private static void AssertRefusedWithoutChange(Func<int> countRows, TestDelegate create)
        {
            int rows = countRows();
            string[] assets = AssetDatabase.FindAssets("", new[] { FOLDER });

            Assert.That(create, Throws.TypeOf<ContentCreationException>());

            Assert.That(countRows(), Is.EqualTo(rows));
            Assert.That(AssetDatabase.FindAssets("", new[] { FOLDER }), Is.EquivalentTo(assets));
        }

        private AddressableAssetGroup AddGroup(string groupName, bool isDefault)
        {
            AddressableAssetGroup group = _addressables.CreateGroup(groupName, isDefault, false, false, null);
            _copies.Add(group);
            return group;
        }

        private void UseOwnerCopy()
        {
            _owner = Copy(_content.Factions.Factions[0]);
            using SerializedObject factions = new SerializedObject(_content.Factions);
            factions.FindProperty("factions").GetArrayElementAtIndex(0).objectReferenceValue = _owner;
            factions.ApplyModifiedPropertiesWithoutUndo();
        }

        private T Copy<T>(T source) where T : Object
        {
            T copy = Object.Instantiate(source);
            _copies.Add(copy);
            return copy;
        }

        private static string GetFolder(Object asset) => GetParent(AssetDatabase.GetAssetPath(asset));

        private static string GetParent(string path) => path.Substring(0, path.LastIndexOf('/'));
    }
}
