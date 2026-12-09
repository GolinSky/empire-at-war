using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Orders;
using System;
using EmpireAtWar.Composition;
using EmpireAtWar.Core;
using EmpireAtWar.Platform.Camera;
using EmpireAtWar.Ui.Base;
using EmpireAtWar.Ui.Hud.CoreGame;
using EmpireAtWar.Ui.Hud.Economy;
using EmpireAtWar.Ui.Hud.Flow;
using EmpireAtWar.Ui.Hud.Map;
using EmpireAtWar.Ui.Menu.Settings;
using EmpireAtWar.Ui.Menu.Skirmish;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Core")]
    public sealed class SerializedReferenceTests
    {
        private const string PREFAB_FOLDER = "Assets/Prefabs";
        private const string LAYER_DATA_PATH = "Assets/Settings/Data/Models/Layer/LayerData.asset";
        private const string SHIP_MOVE_COMPONENT_FULL_NAME =
            "EmpireAtWar.Battle.Entities.Ships.ShipMoveComponent";

        private static readonly SerializedReference[] REQUIRED_REFERENCES =
        {
            new SerializedReference(typeof(CameraService), "sceneCamera"),
            new SerializedReference(typeof(MapObstacle), "obstacleCollider"),
            new SerializedReference(typeof(SelectionComponent), "selectionRoot"),
            new SerializedReference(typeof(SelectionComponent), "selectedRenderer"),
            new SerializedReference(typeof(BaseUi), "canvasGroup"),
            new SerializedReference(typeof(UiService), "placement"),
            new SerializedReference(typeof(UiPlacement), "defaultCanvas"),
            new SerializedReference(typeof(UiPlacement), "dynamicCanvas"),
            new SerializedReference(typeof(UiPlacement), "popupCanvas"),
            new SerializedReference(typeof(SkirmishUi), "startingMoneySlider"),
            new SerializedReference(typeof(SkirmishUi), "mapSizeDropdown"),
            new SerializedReference(typeof(BattleMapBuilder), "zonePrefab"),
            new SerializedReference(typeof(BattleMapBuilder), "mainZonePrefab"),
            new SerializedReference(typeof(BattleMapBuilder), "miningSitePrefab"),
            new SerializedReference(typeof(BattleMapBuilder), "fieldVolumePrefab"),
            new SerializedReference(typeof(BattleMapBuilder), "largeRockPrefabs"),
            new SerializedReference(typeof(BattleMapBuilder), "mediumRockPrefabs"),
            new SerializedReference(typeof(BattleMapBuilder), "debrisRockPrefabs"),
            new SerializedReference(typeof(BattleMapBuilder), "zoneRoot"),
            new SerializedReference(typeof(BattleMapBuilder), "siteRoot"),
            new SerializedReference(typeof(BattleMapBuilder), "fieldRoot"),
            new SerializedReference(typeof(BattleMapBuilder), "borderLine"),
            new SerializedReference(typeof(BattleScope), "settings"),
            new SerializedReference(typeof(BattleScope), "mapLayoutView"),
            new SerializedReference(typeof(BattleScope), "reinforcementZonesSystem"),
            new SerializedReference(typeof(BattleScope), "captureSitesSystem"),
            new SerializedReference(typeof(BattleScope), "atmosphereView"),
            new SerializedReference(typeof(BattleScope), "hullDamageSettings"),
            new SerializedReference(typeof(BattleScope), "hardPointExplosion"),
            new SerializedReference(typeof(BattleScope), "hullScorchBlasts"),
            new SerializedReference(typeof(BattleScope), "muzzleBlast"),
            new SerializedReference(typeof(BattleScope), "firingHaze"),
            new SerializedReference(typeof(FiringHazeVfx), "particles"),
            new SerializedReference(typeof(BattleMapBuilder), "fieldAmbience"),
            new SerializedReference(typeof(AsteroidFieldAmbience), "meshFilter"),
            new SerializedReference(typeof(AsteroidFieldAmbience), "fieldRenderer"),
            new SerializedReference(typeof(BattleScope), "unitExplosionPrefab"),
            new SerializedReference(typeof(BattleScope), "orbitalHitExplosionPrefab"),
            new SerializedReference(typeof(BattleScope), "unitShockwavePrefab"),
            new SerializedReference(typeof(BattleAtmosphere), "sun"),
            new SerializedReference(typeof(BattleAtmosphere), "gradeVolume"),
            new SerializedReference(typeof(BattleAtmosphere), "sunFlare"),
            new SerializedReference(typeof(SkirmishUi), "closeButton"),
            new SerializedReference(typeof(SettingsUi), "closeButton"),
            new SerializedReference(typeof(SettingsUi), "qualityRow"),
            new SerializedReference(typeof(CoreGameUi), "reinforcementButton"),
            new SerializedReference(typeof(CoreGameUi), "contextualPopup"),
            new SerializedReference(typeof(CoreGameUi), "panelImage"),
            new SerializedReference(typeof(CoreGameUi), "battleDurationPanel"),
            new SerializedReference(typeof(CoreGameUi), "battleDurationText"),
            new SerializedReference(typeof(EndGameUi), "outcomeText"),
            new SerializedReference(typeof(EndGameUi), "reasonText"),
            new SerializedReference(typeof(EndGameUi), "battlefieldText"),
            new SerializedReference(typeof(EndGameUi), "objectiveText"),
            new SerializedReference(typeof(EndGameUi), "battleDurationText"),
            new SerializedReference(typeof(EndGameUi), "playerLosses"),
            new SerializedReference(typeof(EndGameUi), "enemyLosses"),
            new SerializedReference(typeof(EndGameUi), "lossRowTemplate"),
            new SerializedReference(typeof(EndGameUi), "returnToMenuButton"),
            new SerializedReference(typeof(EndGameLossRowView), "unitIcon"),
            new SerializedReference(typeof(EndGameLossRowView), "unitName"),
            new SerializedReference(typeof(EndGameLossRowView), "unitCount"),
            new SerializedReference(typeof(EconomyUi), "moneyText"),
            new SerializedReference(typeof(ReinforcementUi), "panelCanvasGroup"),
            new SerializedReference(typeof(MiniMapUi), "cameraFootprintView"),
            new SerializedReference(typeof(PauseMenuUi), "resumeButton"),
            new SerializedReference(typeof(PauseMenuUi), "exitButton"),
            new SerializedReference(typeof(PauseMenuUi), "menuPanel"),
            new SerializedReference(typeof(ReinforcementZoneComponent), "captureCanvasScaler"),
            new SerializedReference(typeof(BattleScope), "rangeDebugLineMaterial"),
            new SerializedReference(typeof(BattleScope), "battleMarkerIconMaterial"),
            new SerializedReference(typeof(BattleScope), "battleMarkerFrameMaterial"),
            new SerializedReference(typeof(DrawCircle), "lineRenderer"),
            new SerializedReference(typeof(PlanetScope), "view")
        };

        [Test]
        public void RequiredPrefabReferencesAreAssigned()
        {
            string[] prefabGuids = AssetDatabase.FindAssets(
                "t:Prefab",
                new[] { PREFAB_FOLDER });
            int[] referenceCounts = new int[REQUIRED_REFERENCES.Length];
            int zoneViewCount = 0;
            int shipBuildViewCount = 0;
            int shipMoveComponentCount = 0;

            foreach (string prefabGuid in prefabGuids)
            {
                string prefabPath = AssetDatabase.GUIDToAssetPath(prefabGuid);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                Assert.That(prefab, Is.Not.Null, prefabPath);
                MonoBehaviour[] components = prefab.GetComponentsInChildren<MonoBehaviour>(true);

                foreach (MonoBehaviour component in components)
                {
                    if (component == null)
                    {
                        continue;
                    }

                    SerializedObject serializedComponent = new SerializedObject(component);
                    string componentTypeName = component.GetType().FullName;
                    if (componentTypeName == SHIP_MOVE_COMPONENT_FULL_NAME)
                    {
                        AssertReferenceAssigned(
                            serializedComponent,
                            "lineRenderer",
                            $"{prefabPath}/{component.name}.lineRenderer");
                        AssertReferenceAssigned(
                            serializedComponent,
                            "bodyTransform",
                            $"{prefabPath}/{component.name}.bodyTransform");
                        shipMoveComponentCount++;
                    }

                    for (int i = 0; i < REQUIRED_REFERENCES.Length; i++)
                    {
                        SerializedReference reference = REQUIRED_REFERENCES[i];
                        if (!reference.ComponentType.IsInstanceOfType(component))
                        {
                            continue;
                        }

                        SerializedProperty property = serializedComponent.FindProperty(reference.FieldName);
                        string location = $"{prefabPath}/{component.name}.{reference.FieldName}";
                        Assert.That(property, Is.Not.Null, location);
                        if (property.isArray)
                        {
                            Assert.That(property.arraySize, Is.GreaterThan(0), location);
                            for (int element = 0; element < property.arraySize; element++)
                                Assert.That(property.GetArrayElementAtIndex(element).objectReferenceValue,
                                    Is.Not.Null, $"{location}[{element}]");
                        }
                        else
                        {
                            Assert.That(property.objectReferenceValue, Is.Not.Null, location);
                        }
                        referenceCounts[i]++;
                    }

                    // Zone owners are assigned by the map builder at runtime, so prefabs carry none.
                    if (component is ReinforcementZoneComponent)
                    {
                        zoneViewCount++;
                    }

                    if (component is ShipBuildUi)
                    {
                        AssertShipBuildPipelineAssigned(serializedComponent, prefabPath);
                        shipBuildViewCount++;
                    }
                }
            }

            for (int i = 0; i < referenceCounts.Length; i++)
            {
                Assert.That(
                    referenceCounts[i],
                    Is.GreaterThan(0),
                    $"No prefab contains {REQUIRED_REFERENCES[i].ComponentType.Name}.");
            }

            Assert.That(zoneViewCount, Is.GreaterThan(0));
            Assert.That(shipBuildViewCount, Is.GreaterThan(0));
            Assert.That(shipMoveComponentCount, Is.GreaterThan(0));
        }

        [Test]
        public void LayerConfigurationUsesValidProjectLayers()
        {
            LayerData layerData = AssetDatabase.LoadAssetAtPath<LayerData>(LAYER_DATA_PATH);
            Assert.That(layerData, Is.Not.Null, LAYER_DATA_PATH);

            AssertSingleLayer(layerData.UnitLayerMask, nameof(layerData.UnitLayerMask));
            AssertSingleLayer(layerData.ObstacleLayerMask, nameof(layerData.ObstacleLayerMask));
            AssertSingleLayer(layerData.DeadLayerMask, nameof(layerData.DeadLayerMask));
            Assert.That(LayerMask.NameToLayer("UI"), Is.GreaterThanOrEqualTo(0), "UI layer");
        }

        private static void AssertReferenceAssigned(
            SerializedObject serializedObject,
            string fieldName,
            string location)
        {
            SerializedProperty property = serializedObject.FindProperty(fieldName);
            Assert.That(property, Is.Not.Null, location);
            Assert.That(property.objectReferenceValue, Is.Not.Null, location);
        }

        private static void AssertShipBuildPipelineAssigned(
            SerializedObject serializedUi,
            string prefabPath)
        {
            SerializedProperty pipelineView = serializedUi.FindProperty("pipelineView");
            Assert.That(pipelineView, Is.Not.Null, $"{prefabPath}.pipelineView");

            SerializedProperty canvasGroup = pipelineView.FindPropertyRelative("canvasGroup");
            Assert.That(canvasGroup, Is.Not.Null, $"{prefabPath}.pipelineView.canvasGroup");
            Assert.That(
                canvasGroup.objectReferenceValue,
                Is.Not.Null,
                $"{prefabPath}.pipelineView.canvasGroup");
        }

        private static void AssertSingleLayer(LayerMask mask, string fieldName)
        {
            int value = mask.value;
            Assert.That(value, Is.GreaterThan(0), fieldName);
            Assert.That(value & (value - 1), Is.Zero, fieldName);

            int layer = 0;
            while ((value >>= 1) != 0)
            {
                layer++;
            }

            Assert.That(LayerMask.LayerToName(layer), Is.Not.Empty, fieldName);
        }

        private readonly struct SerializedReference
        {
            public Type ComponentType { get; }
            public string FieldName { get; }

            public SerializedReference(
                Type componentType,
                string fieldName)
            {
                ComponentType = componentType;
                FieldName = fieldName;
            }
        }
    }
}
