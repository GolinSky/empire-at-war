using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Editor.Validation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using ShipEntity = EmpireAtWar.Battle.Entities.Ships.Ship;

namespace EmpireAtWar.Tests.Editor
{
    // The shipped content has no unknown defect, and each rule group reports a broken copy. Copies stay in memory.
    [Category("Core")]
    public sealed class ContentValidatorTests
    {
        private const int UNKNOWN_ID = 999;
        private const string UNKNOWN_KEY = "NoSuchContent";

        // Open content defects, one message per finding. Fix the content, then delete the line; never add one for new content.
        private static readonly string[] KNOWN_DEFECTS =
        {
            // The hangar integration was never finished: hardpoints exist, the data has no bays.
            "MalevolenceShipView: has the Hangar hardpoint Hangar_Port_1 but its data lists no hangar bay",
            "MalevolenceShipView: has the Hangar hardpoint Hangar_Port_2 but its data lists no hangar bay",
            "MalevolenceShipView: has the Hangar hardpoint Hangar_Starboard_1 but its data lists no hangar bay",
            "MalevolenceShipView: has the Hangar hardpoint Hangar_Starboard_2 but its data lists no hangar bay",
            // The stations launch squadrons but have no Hangar hardpoint: the hangar links to the shield generator.
            "RepublicSpaceStationView: hangarHardPoint is not a Hangar health unit",
            "SeparatistSpaceStationView: hangarHardPoint is not a Hangar health unit",
            "RebellionSpaceStationView: hangarHardPoint is not a Hangar health unit",
            "EmpireSpaceStationView: hangarHardPoint is not a Hangar health unit",
            "UnderworldSpaceStationView: hangarHardPoint is not a Hangar health unit"
        };

        private readonly List<Object> _copies = new List<Object>();
        private ContentAssets _content;

        [SetUp]
        public void SetUp() => _content = ContentAssets.Load();

        [TearDown]
        public void TearDown()
        {
            foreach (Object copy in _copies)
            {
                Object.DestroyImmediate(copy);
            }

            _copies.Clear();
        }

        [Test]
        public void ShippedContent_HasOnlyTheKnownDefects()
        {
            IReadOnlyList<ContentFinding> findings = ContentValidator.Validate(_content);

            Assert.That(findings.Where(finding => finding.Severity == FindingSeverity.Error).Select(finding => finding.Message),
                Is.EquivalentTo(KNOWN_DEFECTS));
        }

        [Test]
        public void MissingRootData_IsTheOnlyFinding()
        {
            _content.PlanetGallery = null;

            Assert.That(ContentValidator.Validate(_content).Select(finding => finding.RuleId),
                Is.EqualTo(new[] { RequiredDataRule.ROOT }));
        }

        [Test]
        public void Ids_ReportDuplicatesAndEmptyRows()
        {
            _content.Units = Copy(_content.Units);
            Edit(_content.Units, "ships", ships =>
            {
                ships.GetArrayElementAtIndex(1).objectReferenceValue = ships.GetArrayElementAtIndex(0).objectReferenceValue;
                ships.GetArrayElementAtIndex(2).objectReferenceValue = null;
            });

            Assert.That(RuleIds(new ContentIdRule()), Is.EquivalentTo(new[]
                { ContentIdRule.DUPLICATE_ID, ContentIdRule.DUPLICATE_KEY, ContentIdRule.EMPTY_ROW }));
        }

        [Test]
        public void Ids_ReportAKeyThatAShipAndASquadronShare()
        {
            UseSquadronWithKey(_content.Units.Ships[0].Key);

            Assert.That(RuleIds(new ContentIdRule()), Is.EqualTo(new[] { ContentIdRule.DUPLICATE_KEY }));
        }

        [Test]
        public void Ids_ReportAnEmptyKeyAndANegativeFaction()
        {
            FactionDefinition faction = UseBrokenFaction("factionType", property => property.intValue = -1);
            Edit(faction, "key", property => property.stringValue = "");

            Assert.That(RuleIds(new ContentIdRule()), Is.EquivalentTo(new[]
                { ContentIdRule.EMPTY_KEY, ContentIdRule.NEGATIVE_FACTION }));
        }

        [TestCase("key", ContentIdRule.DUPLICATE_ID)]
        [TestCase("value.key", ContentIdRule.DUPLICATE_KEY)]
        public void Ids_ReportADuplicateAbility(string field, string expectedRule)
        {
            _content.ShipAbilities = Copy(_content.ShipAbilities);
            Edit(_content.ShipAbilities, "definitions.keyValue", rows =>
            {
                SerializedProperty first = rows.GetArrayElementAtIndex(0).FindPropertyRelative(field);
                SerializedProperty second = rows.GetArrayElementAtIndex(1).FindPropertyRelative(field);
                if (first.propertyType == SerializedPropertyType.String)
                {
                    second.stringValue = first.stringValue;
                }
                else
                {
                    second.intValue = first.intValue;
                }
            });

            Assert.That(RuleIds(new ContentIdRule()), Is.EqualTo(new[] { expectedRule }));
        }

        [Test]
        public void Units_ReportAnAbilityWithoutACatalogEntry()
        {
            _content.ShipAbilities = Copy(_content.ShipAbilities);
            Edit(_content.ShipAbilities, "definitions.keyValue", rows => rows.ClearArray());

            Assert.That(RuleIds(new UnitRule()), Does.Contain(UnitRule.ABILITY));
        }

        [TestCase("data.m_AssetGUID", UnitRule.DATA)]
        [TestCase("view.m_AssetGUID", UnitRule.VIEW)]
        [TestCase("reinforcementPreview.m_AssetGUID", UnitRule.PREVIEW)]
        [TestCase("icon", UnitRule.ICON)]
        public void Units_ReportAMissingReference(string field, string expectedRule)
        {
            ShipDefinition ship = Copy(_content.Units.Ships[0]);
            Edit(ship, field, Clear);
            UseOnlyShip(ship);

            Assert.That(RuleIds(new UnitRule()), Is.EqualTo(new[] { expectedRule }));
        }

        [Test]
        public void Units_ReportAViewReferenceToAnotherAssetType()
        {
            ShipDefinition ship = Copy(_content.Units.Ships[0]);
            UseOnlyShip(ship);
            Edit(ship, "view.m_AssetGUID", property => property.stringValue = ship.Data.AssetGUID);

            Assert.That(RuleIds(new UnitRule()), Is.EqualTo(new[] { UnitRule.VIEW }));
        }

        [Test]
        public void Prefabs_ReportAHardPointOutsideHealthAndInjectables()
        {
            ShipEntity view = CopyCarrierView();
            view.Bindings.Health[0].ShipUnits.RemoveAt(0);
            Edit(view.Bindings, "<Injectables>k__BackingField", property => property.ClearArray());

            Assert.That(EntityPrefabContract.CheckHealthUnits(view.gameObject).Select(finding => finding.RuleId),
                Is.EqualTo(new[] { EntityPrefabContract.HEALTH_UNITS }));
            Assert.That(EntityPrefabContract.CheckInjectables(view.gameObject, view.Bindings), Is.Not.Empty);
        }

        [Test]
        public void Prefabs_ReportAHangarWithoutBaysAndBaysWithoutAHangar()
        {
            ShipEntity view = CopyCarrierView();

            Assert.That(EntityPrefabContract.CheckHangar(view.gameObject, view.Bindings, 0), Is.Not.Empty);

            Edit(view.Bindings, "<Hangar>k__BackingField", Clear);
            Assert.That(EntityPrefabContract.CheckHangar(view.gameObject, view.Bindings, 1), Is.Not.Empty);
        }

        [Test]
        public void Prefabs_ReportAMissingComponent()
        {
            ShipEntity view = CopyCarrierView();

            Assert.That(EntityPrefabContract.CheckComponents(view, ("Radar", Array.Empty<Component>()))
                .Select(finding => finding.RuleId), Is.EqualTo(new[] { EntityPrefabContract.COMPONENTS }));
        }

        [Test]
        public void Structures_ReportAHardPointTypeWithoutHealth()
        {
            SpaceStation view = _content.LoadStationView(_content.Factions.Factions[0]);
            StructureContent structure = new StructureContent(view.name, _content.SpaceStation, new EntityComponentData(), view, 1);

            Assert.That(StructureRule.CheckHardPointHealth(structure).Select(finding => finding.RuleId),
                Is.Not.Empty.And.All.EqualTo(StructureRule.HARD_POINT_HEALTH));
        }

        [Test]
        public void Structures_ReportAStationViewTheKeyDoesNotFind()
        {
            UseBrokenFaction("key", property => property.stringValue = UNKNOWN_KEY);

            Assert.That(RuleIds(new StructureRule()), Does.Contain(StructureRule.VIEW));
            Assert.That(RuleIds(new FactionRule()), Is.EqualTo(new[] { FactionRule.STATION_VIEW }));
        }

        [TestCase("weapons", WeaponRule.ROW)]
        [TestCase("families", WeaponRule.FAMILY)]
        [TestCase("calibers", WeaponRule.CALIBER)]
        [TestCase("mounts", WeaponRule.MOUNT)]
        [TestCase("factionColors", WeaponRule.FACTION_COLOR)]
        public void Weapons_ReportMissingRows(string table, string expectedRule)
        {
            _content.Weapons = Copy(_content.Weapons);
            Edit(_content.Weapons, table, property => property.ClearArray());

            Assert.That(RuleIds(new WeaponRule()), Is.EqualTo(new[] { expectedRule }));
        }

        [Test]
        public void Weapons_ReportADamageTypeWithoutAMatrixRow()
        {
            _content.DamageMatrix = Copy(_content.DamageMatrix);
            Edit(_content.DamageMatrix, "damageTypes", property => property.ClearArray());

            Assert.That(RuleIds(new WeaponRule()), Is.EqualTo(new[] { WeaponRule.DAMAGE_TYPE }));
        }

        [Test]
        public void Factions_ReportAnEmptyRosterAndMissingFleetJobs()
        {
            FactionDefinition faction = UseBrokenFaction("shipRoster", property => property.ClearArray());
            Edit(faction, "fleetJobs", Clear);

            Assert.That(RuleIds(new FactionRule()), Is.EquivalentTo(new[]
                { FactionRule.ROSTER_EMPTY, FactionRule.FLEET_JOBS }));
        }

        [Test]
        public void Factions_ReportARosterUnitOutsideTheCatalog()
        {
            UseBrokenFaction("shipRoster", property => property.GetArrayElementAtIndex(0).FindPropertyRelative("unit")
                .objectReferenceValue = Copy(_content.Units.Ships[0]));

            Assert.That(RuleIds(new FactionRule()), Is.EqualTo(new[] { FactionRule.ROSTER_UNIT }));
        }

        [Test]
        public void Factions_WithoutTableRows_AreAnErrorForTheStationAndAWarningForAudio()
        {
            UseBrokenFaction("factionType", property => property.intValue = UNKNOWN_ID);

            ContentFinding[] findings = new FactionRule().Check(_content).ToArray();

            Assert.That(findings.Where(finding => finding.RuleId == FactionRule.STATION_ROW).Select(finding => finding.Severity),
                Is.Not.Empty.And.All.EqualTo(FindingSeverity.Error));
            Assert.That(findings.Where(finding => finding.RuleId == FactionRule.AUDIO).Select(finding => finding.Severity),
                Is.Not.Empty.And.All.EqualTo(FindingSeverity.Warning));
        }

        [TestCase("prefab.m_AssetGUID", PlanetRule.PREFAB)]
        [TestCase("archetype", PlanetRule.ARCHETYPE)]
        public void Planets_ReportAMissingReference(string field, string expectedRule)
        {
            PlanetDefinition planet = Copy(_content.Planets.Planets[0]);
            Edit(planet, field, Clear);
            _content.Planets = Copy(_content.Planets);
            Edit(_content.Planets, "planets", property => property.GetArrayElementAtIndex(0).objectReferenceValue = planet);
            _content.PlanetGallery = Copy(_content.PlanetGallery);
            Edit(_content.PlanetGallery, "entries", property =>
            {
                for (int index = 0; index < property.arraySize; index++)
                {
                    SerializedProperty reference = property.GetArrayElementAtIndex(index).FindPropertyRelative("planet");
                    if (((PlanetDefinition)reference.objectReferenceValue).Key == planet.Key)
                    {
                        reference.objectReferenceValue = planet;
                    }
                }
            });

            Assert.That(RuleIds(new PlanetRule()), Is.EqualTo(new[] { expectedRule }));
        }

        [Test]
        public void Planets_ReportAMissingGalleryRow()
        {
            _content.PlanetGallery = Copy(_content.PlanetGallery);
            Edit(_content.PlanetGallery, "entries", property => property.ClearArray());

            Assert.That(RuleIds(new PlanetRule()), Is.EqualTo(new[] { PlanetRule.GALLERY }));
        }

        [TestCase("skirmishPlayerFaction", GameDataRule.DEFAULT_FACTION)]
        [TestCase("survivalPlanet", GameDataRule.DEFAULT_PLANET)]
        [TestCase("hullStrikeDamage", GameDataRule.HULL_STRIKE)]
        public void Defaults_ReportAnUnknownId(string field, string expectedRule)
        {
            _content.Defaults = Copy(_content.Defaults);
            Edit(_content.Defaults, field, property => property.intValue = UNKNOWN_ID);

            Assert.That(RuleIds(new GameDataRule()), Is.EqualTo(new[] { expectedRule }));
        }

        [TestCase(BattleFeatures.All, true)]
        [TestCase(BattleFeatures.All & ~BattleFeatures.SuperWeapons, false)]
        public void Features_NeedTheirCatalogOnlyWhenTheyAreOn(BattleFeatures enabled, bool isReported)
        {
            _content.Features = Copy(_content.Features);
            Edit(_content.Features, "enabled", property => property.intValue = (int)enabled);
            _content.SuperWeapons = Copy(_content.SuperWeapons);
            Edit(_content.SuperWeapons, "entries.keyValue", property => property.ClearArray());

            Assert.That(RuleIds(new GameDataRule()), Is.EqualTo(isReported
                ? new[] { GameDataRule.FEATURE }
                : Array.Empty<string>()));
        }

        private string[] RuleIds(IContentRule rule) =>
            rule.Check(_content).Select(finding => finding.RuleId).Distinct().ToArray();

        private T Copy<T>(T source) where T : Object
        {
            T copy = Object.Instantiate(source);
            _copies.Add(copy);
            return copy;
        }

        private ShipEntity CopyCarrierView()
        {
            ShipDefinition carrier = _content.Units.Ships.First(ship =>
                ContentAssets.LoadReferenced<ShipData>(ship.Data.AssetGUID).HangarBays.Count > 0);
            GameObject copy = Copy(ContentAssets.LoadReferenced<GameObject>(carrier.View.AssetGUID));
            return copy.GetComponent<ShipEntity>();
        }

        private void UseOnlyShip(ShipDefinition ship)
        {
            _content.Units = Copy(_content.Units);
            Edit(_content.Units, "squadrons", property => property.ClearArray());
            Edit(_content.Units, "ships", property =>
            {
                property.arraySize = 1;
                property.GetArrayElementAtIndex(0).objectReferenceValue = ship;
            });
        }

        private void UseSquadronWithKey(string key)
        {
            var squadron = Copy(_content.Units.Squadrons[0]);
            Edit(squadron, "key", property => property.stringValue = key);
            _content.Units = Copy(_content.Units);
            Edit(_content.Units, "squadrons", property => property.GetArrayElementAtIndex(0).objectReferenceValue = squadron);
        }

        private FactionDefinition UseBrokenFaction(string field, Action<SerializedProperty> edit)
        {
            FactionDefinition faction = Copy(_content.Factions.Factions[0]);
            Edit(faction, field, edit);
            _content.Factions = Copy(_content.Factions);
            Edit(_content.Factions, "factions", property => property.GetArrayElementAtIndex(0).objectReferenceValue = faction);
            return faction;
        }

        private static void Clear(SerializedProperty property)
        {
            if (property.propertyType == SerializedPropertyType.String)
            {
                property.stringValue = "";
            }
            else
            {
                property.objectReferenceValue = null;
            }
        }

        private static void Edit(Object target, string field, Action<SerializedProperty> edit)
        {
            using SerializedObject serialized = new SerializedObject(target);
            edit(serialized.FindProperty(field));
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
