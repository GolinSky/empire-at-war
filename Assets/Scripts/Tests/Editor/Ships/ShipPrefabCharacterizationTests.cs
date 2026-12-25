using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Editor;
using EmpireAtWar.Editor.Validation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using ShipEntity = EmpireAtWar.Battle.Entities.Ships.Ship;

namespace EmpireAtWar.Tests.Editor
{
    // W0-c characterization: every ship ShipFactory can spawn (all of UnitCatalog),
    // not a hand-picked few. Asserts wiring only; no tuned values.
    [Category("Ships")]
    public sealed class ShipPrefabCharacterizationTests
    {
        [Test]
        public void EveryUnitPrefab_EveryHardPointIsAHealthUnit()
        {
            // Every hardpoint can be targeted and destroyed: weapons, engines, shields, hangars, all of them.
            var violations = new List<ContentFinding>();
            int checkedPrefabs = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs" }))
            {
                GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (root.GetComponentsInChildren<HealthComponent>(true).Length == 0)
                {
                    continue;
                }

                checkedPrefabs++;
                violations.AddRange(EntityPrefabContract.CheckHealthUnits(root));
                violations.AddRange(EntityPrefabContract.CheckWeaponMounts(root));
            }

            TestContext.WriteLine($"Checked {checkedPrefabs} unit prefabs.");
            Assert.That(checkedPrefabs, Is.GreaterThan(0));
            Assert.That(violations, Is.Empty);
        }

        [Test]
        public void EveryShipWithHangarBays_HasAHangarWiredToItsBays()
        {
            CatalogShip[] carriers = LoadCatalogShips().Where(ship => ship.Data.HangarBays.Count > 0).ToArray();

            TestContext.WriteLine($"Checked {carriers.Length} ships with hangar bays.");
            Assert.That(carriers, Is.Not.Empty);
            Assert.That(carriers.SelectMany(ship => EntityPrefabContract.CheckHangar(ship.View.gameObject,
                ship.View.Bindings, ship.Data.HangarBays.Count)), Is.Empty);
        }

        private static List<CatalogShip> LoadCatalogShips()
        {
            var ships = new List<CatalogShip>();
            foreach (ShipDefinition definition in EditorUnitCatalog.Load().Ships)
            {
                string dataPath = AssetDatabase.GUIDToAssetPath(definition.Data.AssetGUID);
                var data = AssetDatabase.LoadAssetAtPath<ShipData>(dataPath);
                Assert.That(data, Is.Not.Null, $"{definition.Key}: ShipData {dataPath}");
                string viewPath = AssetDatabase.GUIDToAssetPath(definition.View.AssetGUID);
                var view = AssetDatabase.LoadAssetAtPath<GameObject>(viewPath).GetComponent<ShipEntity>();
                Assert.That(view, Is.Not.Null, $"{definition.Key}: Ship component on {viewPath}");
                Assert.That(view.Bindings, Is.Not.Null, $"{definition.Key}: EntityBindings on {viewPath}");
                ships.Add(new CatalogShip(data, view));
            }
            Assert.That(ships, Is.Not.Empty);
            return ships;
        }

        private readonly struct CatalogShip
        {
            public ShipData Data { get; }
            public ShipEntity View { get; }

            public CatalogShip(ShipData data, ShipEntity view)
            {
                Data = data;
                View = view;
            }
        }
    }
}
