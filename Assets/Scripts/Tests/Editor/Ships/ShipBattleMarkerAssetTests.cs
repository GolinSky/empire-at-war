using System.Collections.Generic;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Composition;
using EmpireAtWar.Ui.Hud.ShipSelection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Ships")]
    public sealed class ShipBattleMarkerAssetTests
    {
        private const string SHIPS_DATA = "Assets/Settings/Data/Ship/Shared/ShipsData.asset";
        private const string SHIP_UI_DATA = "Assets/Settings/Data/Models/ShipUi/ShipUiData.asset";

        [Test]
        public void SmallShipMarker_UsesSquadronMaterialsAtTenPercentLargerSize()
        {
            var squadron = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/Models/Squadrons/XWingSquadronView.prefab");
            var sceneContext = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/View/LifetimeScopes/SceneContext.prefab");
            using var squadronBindings = new SerializedObject(squadron.GetComponent<SquadronIconComponent>());
            using var shipBindings = new SerializedObject(sceneContext.GetComponent<BattleScope>());
            var squadronFrame = (Image)squadronBindings.FindProperty("frameImage").objectReferenceValue;
            var squadronIcon = (Image)squadronBindings.FindProperty("iconImage").objectReferenceValue;
            var shipFrameMaterial = (Material)shipBindings.FindProperty("battleMarkerFrameMaterial").objectReferenceValue;
            var shipIconMaterial = (Material)shipBindings.FindProperty("battleMarkerIconMaterial").objectReferenceValue;
            Assert.That(shipFrameMaterial, Is.SameAs(squadronFrame.material));
            Assert.That(shipIconMaterial, Is.SameAs(squadronIcon.material));

            var root = new GameObject("BattleMarkerLayer");
            try
            {
                var layer = root.AddComponent<BattleMarkerLayer>();
                layer.SetMaterials(shipIconMaterial, shipFrameMaterial);
                using BattleMarker marker = layer.CreateShipMarker(squadronIcon.sprite, root.transform);
                float squadronSize = squadronBindings.FindProperty("screenSize").floatValue;
                Assert.That(marker.VisualSize, Is.EqualTo(squadronSize * 1.1f).Within(0.001f));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [TestCase(TestUnits.RAIDER_CORVETTE)]
        [TestCase(TestUnits.TARTAN)]
        [TestCase(TestUnits.CORELLIAN_CORVETTE)]
        [TestCase(TestUnits.SUNDERED_HEART)]
        [TestCase(TestUnits.CRUSADER)]
        [TestCase(TestUnits.INTERCEPTOR_IV)]
        [TestCase(TestUnits.INTERCEPTOR_FRIGATE)]
        [TestCase(TestUnits.CD273)]
        [TestCase(TestUnits.CR70)]
        [TestCase(TestUnits.CARRACK)]
        [TestCase(TestUnits.STEALTH_CORVETTE)]
        [TestCase(TestUnits.PATROL_FRIGATE)]
        [TestCase(TestUnits.C9979)]
        [TestCase(TestUnits.CENTAX)]
        [TestCase(TestUnits.PELTA)]
        [TestCase(TestUnits.LUPUS)]
        [TestCase(TestUnits.QUASAR_FIRE)]
        [TestCase(TestUnits.ARQUITENS)]
        [TestCase(TestUnits.ARQUITENS_IMPERIAL_CRUISER)]
        [TestCase(TestUnits.MC30C)]
        [TestCase(TestUnits.VENGEANCE)]
        [TestCase(TestUnits.IPV1)]
        public void SmallShip_OptsInAndUsesItsCatalogIcon(ShipType shipType)
        {
            Assert.That(GetShipData(shipType).ShowBattleMarker, Is.True);
            var icons = AssetDatabase.LoadAssetAtPath<ShipUiData>(SHIP_UI_DATA);
            Assert.That(AssetDatabase.GetAssetPath(icons.GetShipIcon(shipType)),
                Does.EndWith($"/{UnitKeys.Get(shipType)}Icon.png"));
        }

        [Test]
        public void EveryHeroShip_ShowsItsIconWhateverItsSize()
        {
            var icons = AssetDatabase.LoadAssetAtPath<ShipUiData>(SHIP_UI_DATA);
            int heroes = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:FactionDefinition"))
            {
                var faction = AssetDatabase.LoadAssetAtPath<FactionDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                foreach (KeyValuePair<ShipType, FactionData> ship in faction.Ships)
                {
                    if (!ship.Value.IsHero)
                    {
                        continue;
                    }

                    heroes++;
                    Assert.That(GetShipData(ship.Key).ShowBattleMarker, Is.True, UnitKeys.Get(ship.Key));
                    Assert.That(icons.GetShipIcon(ship.Key) != null, Is.True, UnitKeys.Get(ship.Key));
                }
            }

            Assert.That(heroes, Is.GreaterThan(0));
        }

        [TestCase(TestUnits.VENATOR)]
        [TestCase(TestUnits.NEBULON_B)]
        public void OtherShip_HasBattleMarkerDisabled(ShipType shipType)
        {
            Assert.That(GetShipData(shipType).ShowBattleMarker, Is.False);
        }

        private static ShipData GetShipData(ShipType shipType)
        {
            var ships = AssetDatabase.LoadAssetAtPath<ShipsData>(SHIPS_DATA);
            return AssetDatabase.LoadAssetAtPath<ShipData>(AssetDatabase.GUIDToAssetPath(ships.GetShipDataPath(shipType)));
        }
    }
}
