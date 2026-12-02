using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Components.Hangar;
using EmpireAtWar.Components.Ship.Health;
using EmpireAtWar.Components.Weapon;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.Entities.Ship.Data;
using EmpireAtWar.Models.Factions;
using EmpireAtWar.ViewComponents.Health;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using ShipEntity = EmpireAtWar.Ship.Ship;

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
        public void EveryShip_EveryWeaponHardPointIsATargetableHealthUnit()
        {
            var violations = new List<string>();
            List<CatalogShip> ships = LoadCatalogShips();
            foreach (CatalogShip ship in ships)
            {
                EntityBindings bindings = ship.View.Bindings;
                var targetable = new HashSet<HardPoint>(bindings.Health
                    .SelectMany(health => health.ShipUnits));
                foreach (WeaponComponent weapon in bindings.Weapons)
                {
                    SerializedProperty mounts = new SerializedObject(weapon).FindProperty("hardPoints");
                    for (int i = 0; i < mounts.arraySize; i++)
                    {
                        var mount = (WeaponHardPoint)mounts.GetArrayElementAtIndex(i).objectReferenceValue;
                        if (mount == null)
                            violations.Add($"{ship.Type}: {weapon.name} mount {i} is empty");
                        else if (!targetable.Contains(mount))
                            violations.Add($"{ship.Type}: weapon {mount.name} is missing from HealthComponent.ShipUnits");
                    }
                }
            }

            TestContext.WriteLine($"Checked {ships.Count} ships.");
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
                    violations.Add($"{ship.Type}: data lists {bayCount} bays but EntityBindings.Hangar is empty");
                    continue;
                }

                // Mirrors HangarComponent.Initialize, which throws on these at spawn.
                var serialized = new SerializedObject(hangar);
                if (serialized.FindProperty("launchPoint").objectReferenceValue == null)
                    violations.Add($"{ship.Type}: hangar launchPoint is empty");
                Object[] launchPoints = Elements(serialized.FindProperty("bayLaunchPoints"));
                if (launchPoints.Length != 0 && launchPoints.Length != bayCount)
                    violations.Add($"{ship.Type}: {launchPoints.Length} bay launch points for {bayCount} bays");
                if (launchPoints.Any(point => point == null))
                    violations.Add($"{ship.Type}: a bay launch point is empty");
                if (!serialized.FindProperty("isDestroyable").boolValue) continue;

                var healthUnits = new HashSet<HardPoint>(ship.View.Bindings.Health
                    .SelectMany(health => health.ShipUnits));
                var hangarHardPoint = (HardPoint)serialized.FindProperty("hangarHardPoint").objectReferenceValue;
                if (hangarHardPoint == null || !healthUnits.Contains(hangarHardPoint) ||
                    hangarHardPoint.HardPointType != HardPointType.Hangar)
                    violations.Add($"{ship.Type}: hangarHardPoint is not a Hangar health unit");
                Object[] bayHardPoints = Elements(serialized.FindProperty("bayHardPoints"));
                if (bayHardPoints.Length != 0 && bayHardPoints.Length != bayCount)
                    violations.Add($"{ship.Type}: {bayHardPoints.Length} bay hardpoints for {bayCount} bays");
                foreach (Object bay in bayHardPoints)
                    if (!(bay is HardPoint point) || !healthUnits.Contains(point) ||
                        point.HardPointType != HardPointType.Hangar)
                        violations.Add($"{ship.Type}: bay hardpoint {(bay == null ? "<empty>" : bay.name)} " +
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
                Assert.That(data, Is.Not.Null, $"{type}: ShipData {dataPath}");
                string viewPath = RenameSafetyLookup.ResolveAssetPath(type + SHIP_VIEW_SUFFIX);
                var view = AssetDatabase.LoadAssetAtPath<GameObject>(viewPath).GetComponent<ShipEntity>();
                Assert.That(view, Is.Not.Null, $"{type}: Ship component on {viewPath}");
                Assert.That(view.Bindings, Is.Not.Null, $"{type}: EntityBindings on {viewPath}");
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
