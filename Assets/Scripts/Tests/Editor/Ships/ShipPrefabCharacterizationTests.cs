using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Health;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using ShipEntity = EmpireAtWar.Battle.Entities.Ships.Ship;

namespace EmpireAtWar.Tests.Editor
{
    // W0-c characterization: every ship ShipFactory can spawn (ShipsData catalog → "<ShipType>ShipView"),
    // not a hand-picked few. Asserts wiring only; no tuned values.
    [Category("Ships")]
    public sealed class ShipPrefabCharacterizationTests
    {
        private const string SHIPS_DATA_PATH = "Assets/Settings/Data/Ship/Shared/ShipsData.asset";
        private const string SHIP_VIEW_SUFFIX = "ShipView";

        [Test]
        public void EveryUnitPrefab_EveryHardPointIsAHealthUnit()
        {
            // Every hardpoint can be targeted and destroyed: weapons, engines, shields, hangars, all of them.
            var violations = new List<string>();
            int checkedPrefabs = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                HealthComponent[] health = root.GetComponentsInChildren<HealthComponent>(true);
                if (health.Length == 0) continue;

                checkedPrefabs++;
                var units = new HashSet<HardPoint>(health.SelectMany(component => component.ShipUnits));
                foreach (HardPoint point in root.GetComponentsInChildren<HardPoint>(true).Where(point => !units.Contains(point)))
                    violations.Add($"{path}: {point.HardPointType} {point.name} is missing from HealthComponent.ShipUnits");
                foreach (WeaponComponent weapon in root.GetComponentsInChildren<WeaponComponent>(true))
                {
                    SerializedProperty mounts = new SerializedObject(weapon).FindProperty("hardPoints");
                    for (int i = 0; i < mounts.arraySize; i++)
                        if (mounts.GetArrayElementAtIndex(i).objectReferenceValue == null)
                            violations.Add($"{path}: {weapon.name} mount {i} is empty");
                }
            }

            TestContext.WriteLine($"Checked {checkedPrefabs} unit prefabs.");
            Assert.That(checkedPrefabs, Is.GreaterThan(0));
            Assert.That(violations, Is.Empty);
        }

        [Test]
        public void EveryShipWithHangarBays_HasAHangarWiredToItsBays()
        {
            var violations = new List<string>();
            int carriers = 0;
            foreach (CatalogShip ship in LoadCatalogShips())
            {
                int bayCount = ship.Data.HangarBays.Count;
                if (bayCount == 0) continue;
                carriers++;
                HangarComponent hangar = ship.View.Bindings.Hangar;
                if (hangar == null)
                {
                    violations.Add($"{UnitKeys.Get(ship.Type)}: data lists {bayCount} bays but EntityBindings.Hangar is empty");
                    continue;
                }

                // Mirrors HangarComponent.Initialize, which throws on these at spawn.
                var serialized = new SerializedObject(hangar);
                if (serialized.FindProperty("launchPoint").objectReferenceValue == null)
                    violations.Add($"{UnitKeys.Get(ship.Type)}: hangar launchPoint is empty");
                Object[] launchPoints = Elements(serialized.FindProperty("bayLaunchPoints"));
                if (launchPoints.Length != 0 && launchPoints.Length != bayCount)
                    violations.Add($"{UnitKeys.Get(ship.Type)}: {launchPoints.Length} bay launch points for {bayCount} bays");
                if (launchPoints.Any(point => point == null))
                    violations.Add($"{UnitKeys.Get(ship.Type)}: a bay launch point is empty");
                var healthUnits = new HashSet<HardPoint>(ship.View.Bindings.Health
                    .SelectMany(health => health.ShipUnits));
                var hangarHardPoint = (HardPoint)serialized.FindProperty("hangarHardPoint").objectReferenceValue;
                if (hangarHardPoint == null || !healthUnits.Contains(hangarHardPoint) ||
                    hangarHardPoint.HardPointType != HardPointType.Hangar)
                    violations.Add($"{UnitKeys.Get(ship.Type)}: hangarHardPoint is not a Hangar health unit");
                Object[] bayHardPoints = Elements(serialized.FindProperty("bayHardPoints"));
                if (bayHardPoints.Length != 0 && bayHardPoints.Length != bayCount)
                    violations.Add($"{UnitKeys.Get(ship.Type)}: {bayHardPoints.Length} bay hardpoints for {bayCount} bays");
                foreach (Object bay in bayHardPoints)
                    if (!(bay is HardPoint point) || !healthUnits.Contains(point) ||
                        point.HardPointType != HardPointType.Hangar)
                        violations.Add($"{UnitKeys.Get(ship.Type)}: bay hardpoint {(bay == null ? "<empty>" : bay.name)} " +
                            "is not a Hangar health unit");
            }

            TestContext.WriteLine($"Checked {carriers} ships with hangar bays.");
            Assert.That(carriers, Is.GreaterThan(0));
            Assert.That(violations, Is.Empty);
        }

        private static Object[] Elements(SerializedProperty array) =>
            Enumerable.Range(0, array.arraySize)
                .Select(i => array.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();

        private static List<CatalogShip> LoadCatalogShips()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ShipsData>(SHIPS_DATA_PATH);
            Assert.That(catalog, Is.Not.Null, SHIPS_DATA_PATH);
            SerializedProperty entries = new SerializedObject(catalog).FindProperty("shipsData.keyValue");
            var ships = new List<CatalogShip>();
            for (int i = 0; i < entries.arraySize; i++)
            {
                var type = (ShipType)entries.GetArrayElementAtIndex(i).FindPropertyRelative("key").intValue;
                string dataPath = AssetDatabase.GUIDToAssetPath(catalog.GetShipDataPath(type));
                var data = AssetDatabase.LoadAssetAtPath<ShipData>(dataPath);
                Assert.That(data, Is.Not.Null, $"{UnitKeys.Get(type)}: ShipData {dataPath}");
                string viewPath = RenameSafetyLookup.ResolveAssetPath(UnitKeys.Get(type) + SHIP_VIEW_SUFFIX);
                var view = AssetDatabase.LoadAssetAtPath<GameObject>(viewPath).GetComponent<ShipEntity>();
                Assert.That(view, Is.Not.Null, $"{UnitKeys.Get(type)}: Ship component on {viewPath}");
                Assert.That(view.Bindings, Is.Not.Null, $"{UnitKeys.Get(type)}: EntityBindings on {viewPath}");
                ships.Add(new CatalogShip(type, data, view));
            }
            Assert.That(ships, Is.Not.Empty);
            return ships;
        }

        private readonly struct CatalogShip
        {
            public ShipType Type { get; }
            public ShipData Data { get; }
            public ShipEntity View { get; }

            public CatalogShip(ShipType type, ShipData data, ShipEntity view)
            {
                Type = type;
                Data = data;
                View = view;
            }
        }
    }
}
