using System.Linq;
using EmpireAtWar;
using EmpireAtWar.Controllers.Factions;
using EmpireAtWar.Entities.Units;
using EmpireAtWar.Models.Factions;
using EmpireAtWar.Models.Reinforcement;
using MPUIKIT;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using EmpireAtWar.Entities.Reinforcement;
using EmpireAtWar.Entities.Squadrons;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Economy")]
    public sealed class ShipReinforcementUiPrefabTests
    {
        private const string PREFAB_PATH =
            "Assets/Prefabs/Ui/Reinforcement/ShipReinforcementUi.prefab";
        private const string PANEL_PATH =
            "Assets/Prefabs/Ui/Reinforcement/ReinforcementUi.prefab";

        [Test]
        public void PanelFitsDistinctCardsAndShrinksWhenCardsLeave()
        {
            var data = AssetDatabase.LoadAssetAtPath<ReinforcementData>(
                "Assets/Settings/Data/Reinforcement/ReinforcementData.asset");
            var faction = AssetDatabase.LoadAssetAtPath<FactionDefinition>(
                "Assets/Settings/Data/Factions/Republic/RepublicFaction.asset");
            GameObject root = PrefabUtility.LoadPrefabContents(PANEL_PATH);
            try
            {
                var view = root.GetComponent<ReinforcementUi>();
                var model = new ReinforcementModel(data);
                view.SetData(data);
                view.SetModel(model);
                view.AssignPresenter(new ReinforcementPresenter());
                view.Initialize();

                var serializedView = new SerializedObject(view);
                var scroll = (ScrollRect)serializedView.FindProperty("unitScroll").objectReferenceValue;
                var grid = (GridLayoutGroup)serializedView.FindProperty("unitGrid").objectReferenceValue;
                var panelGroup = (CanvasGroup)serializedView.FindProperty("panelCanvasGroup").objectReferenceValue;
                var panel = (RectTransform)panelGroup.transform;
                var capacityText = (TMP_Text)serializedView.FindProperty("unitCapacityText").objectReferenceValue;
                var headerIcon = (RectTransform)panel.Find("Head/FleetCapacityIcon");
                Bounds headerIconBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(panel, headerIcon);
                Bounds capacityBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(panel, capacityText.rectTransform);
                Assert.That(headerIconBounds.max.x, Is.LessThan(capacityBounds.min.x));
                Assert.That(headerIconBounds.center.y, Is.EqualTo(capacityBounds.center.y).Within(1f));
                var requests = faction.Ships.Select(entry => (UnitRequest)new ShipUnitRequest(entry.Value, entry.Key))
                    .Concat(faction.Squadrons.Select(entry => new SquadronUnitRequest(entry.Value, entry.Key)))
                    .Take(25).ToArray();
                Assert.That(requests, Has.Length.EqualTo(25));
                Assert.That(grid.transform, Is.SameAs(scroll.content));
                Assert.That(scroll.viewport.rect.height, Is.EqualTo(0).Within(0.01f));

                foreach (var request in requests)
                {
                    if (request is ShipUnitRequest ship) model.UpdateShipData(ship);
                    if (request is SquadronUnitRequest squadron) model.UpdateSquadronData(squadron);
                }

                model.AddReinforcement(requests[0]);
                Vector2 compactSize = panel.sizeDelta;
                model.AddReinforcement(requests[0]);
                Assert.That(panel.sizeDelta, Is.EqualTo(compactSize));
                Assert.That(scroll.content.childCount, Is.EqualTo(1));
                LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
                var firstCard = (RectTransform)scroll.content.GetChild(0);
                Assert.That(firstCard.offsetMin.x, Is.EqualTo(grid.padding.left).Within(0.01f));

                for (int i = 1; i < requests.Length; i++)
                    model.AddReinforcement(requests[i]);
                Assert.That(panel.sizeDelta.x, Is.GreaterThan(compactSize.x));
                Assert.That(panel.sizeDelta.y, Is.GreaterThan(compactSize.y));
                Assert.That(grid.constraintCount, Is.EqualTo(6));
                Assert.That(scroll.viewport.rect.height, Is.EqualTo(4 * grid.cellSize.y + 3 * grid.spacing.y));
                LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
                Assert.That(scroll.content.rect.height, Is.GreaterThan(scroll.viewport.rect.height));
                scroll.verticalNormalizedPosition = 0f;
                Assert.That(scroll.content.anchoredPosition.y, Is.GreaterThan(0f));

                for (int i = requests.Length - 1; i > 0; i--)
                {
                    GameObject card = scroll.content.GetChild(i).gameObject;
                    view.OnRelease(card.GetComponent<SpawnShipView>());
                    Object.DestroyImmediate(card);
                }
                Assert.That(panel.sizeDelta, Is.EqualTo(compactSize));
                Assert.That(scroll.content.anchoredPosition, Is.EqualTo(Vector2.zero));
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        [TestCase(PointerEventData.InputButton.Left, 1)]
        [TestCase(PointerEventData.InputButton.Right, 0)]
        [TestCase(PointerEventData.InputButton.Middle, 0)]
        public void Drag_OnlyLeftButtonStartsPlacement(PointerEventData.InputButton button, int expectedPlacements)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PREFAB_PATH);
            var eventSystemObject = new GameObject("EventSystem", typeof(EventSystem));
            var scrollObject = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect));
            try
            {
                SpawnShipView view = root.GetComponent<SpawnShipView>();
                var visitor = new ReinforcementVisitor();
                var request = new ShipUnitRequest(new FactionData(), ShipType.ISDII);
                ((ISpawnShipUi)view).Init(visitor, request, scrollObject.GetComponent<ScrollRect>());
                var pointer = new PointerEventData(eventSystemObject.GetComponent<EventSystem>())
                {
                    button = button,
                    pressPosition = Vector2.zero,
                    position = new Vector2(100f, 0f)
                };

                ((IInitializePotentialDragHandler)view).OnInitializePotentialDrag(pointer);
                ((IBeginDragHandler)view).OnBeginDrag(pointer);
                ((IDragHandler)view).OnDrag(pointer);
                ((IEndDragHandler)view).OnEndDrag(pointer);

                Assert.That(visitor.Placements, Is.EqualTo(expectedPlacements));
            }
            finally
            {
                Object.DestroyImmediate(scrollObject);
                Object.DestroyImmediate(eventSystemObject);
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        [TestCase(ShipType.ISDII, 255, 255, 255, true)]
        [TestCase(ShipType.Chimaera, 99, 57, 46, false)]
        [TestCase(SquadronType.DarthVaderTIEAdvanced, 36, 77, 78, false)]
        public void CardBackground_RestoresUnitFillWhenDeploymentBecomesAvailable(
            object unit, byte red, byte green, byte blue, bool gradientEnabled)
        {
            var faction = AssetDatabase.LoadAssetAtPath<FactionDefinition>(
                "Assets/Settings/Data/Factions/Empire/EmpireFaction.asset");
            UnitRequest request = unit is SquadronType squadron
                ? new SquadronUnitRequest(faction.Squadrons[squadron], squadron)
                : new ShipUnitRequest(faction.Ships[(ShipType)unit], (ShipType)unit);
            var expected = new Color32(red, green, blue, 255);
            GameObject root = PrefabUtility.LoadPrefabContents(PREFAB_PATH);
            var scrollObject = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect));
            try
            {
                var view = (ISpawnShipUi)root.GetComponent<SpawnShipView>();
                MPImage background = root.GetComponent<MPImage>();
                view.Init(new ReinforcementVisitor(), request, scrollObject.GetComponent<ScrollRect>());

                Assert.That((Color32)background.color, Is.EqualTo(expected));
                Assert.That(background.GradientEffect.Enabled, Is.EqualTo(gradientEnabled));
                view.Activate(false);
                Assert.That(background.color, Is.EqualTo(Color.gray));
                view.Activate(true);
                Assert.That((Color32)background.color, Is.EqualTo(expected));
            }
            finally
            {
                Object.DestroyImmediate(scrollObject);
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        [Test]
        public void ShipReinforcementUiPrefab_IsConfiguredCorrectly()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PREFAB_PATH);
            try
            {
                SpawnShipView spawnShipUi = root.GetComponent<SpawnShipView>();
                Assert.That(spawnShipUi, Is.Not.Null, "SpawnShipView component must be on the root GameObject.");
                Assert.That(spawnShipUi, Is.InstanceOf<MonoBehaviour>(), "SpawnShipView must inherit from MonoBehaviour.");

                SerializedObject serializedObj = new SerializedObject(spawnShipUi);
                SerializedProperty iconImageProp = serializedObj.FindProperty("iconImage");
                SerializedProperty bgImageProp = serializedObj.FindProperty("backgroundImage");
                SerializedProperty capacityTextProp = serializedObj.FindProperty("unitCapacityText");
                SerializedProperty countTextProp = serializedObj.FindProperty("unitCountText");

                Assert.That(iconImageProp.objectReferenceValue, Is.Not.Null, "iconImage must be bound.");
                Assert.That(bgImageProp.objectReferenceValue, Is.Not.Null, "backgroundImage must be bound.");
                Assert.That(capacityTextProp.objectReferenceValue, Is.Not.Null, "unitCapacityText must be bound.");
                Assert.That(countTextProp.objectReferenceValue, Is.Not.Null, "unitCountText must be bound.");

                TextMeshProUGUI capacityText = capacityTextProp.objectReferenceValue as TextMeshProUGUI;
                TextMeshProUGUI countText = countTextProp.objectReferenceValue as TextMeshProUGUI;

                Assert.That(capacityText, Is.Not.Null);
                Assert.That(countText, Is.Not.Null);

                // The core HUD uses fixed font sizes, so card text does not shrink per card.
                Assert.That(capacityText.enableAutoSizing, Is.False, "unitCapacityText must use a fixed font size.");
                Assert.That(countText.enableAutoSizing, Is.False, "unitCountText must use a fixed font size.");

                var card = (RectTransform)root.transform;
                var icon = (RectTransform)card.Find("FleetCapacityIcon");
                Bounds iconBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(card, icon);
                Bounds valueBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(card, capacityText.rectTransform);
                Assert.That(iconBounds.min.y, Is.GreaterThan(card.rect.yMin));
                Assert.That(iconBounds.max.x, Is.LessThan(valueBounds.min.x));
                Assert.That(iconBounds.center.y, Is.EqualTo(valueBounds.center.y).Within(1f));

                MPImage mpImage = root.GetComponent<MPImage>();
                Assert.That(mpImage, Is.Not.Null, "Root background must feature an MPImage component.");
                Assert.That(mpImage.DrawShape, Is.EqualTo(DrawShape.Rectangle), "Root MPImage must use Rectangle shape.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private sealed class ReinforcementVisitor : IReinforcementVisitor
        {
            public int Placements { get; private set; }
            public void Handle(ISpawnShipUi view) => Placements++;
            public void OnRelease(ISpawnShipUi view) { }
        }

        private sealed class ReinforcementPresenter : IReinforcementPresenter
        {
            public void TrySpawnReinforcement(UnitRequest request) { }
            public void Show() { }
            public void Hide() { }
        }
    }
}
