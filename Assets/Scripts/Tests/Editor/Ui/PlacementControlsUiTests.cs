using System;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Ui.Base;
using EmpireAtWar.Ui.Hud.Economy;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Ui")]
    public sealed class PlacementControlsUiTests
    {
        private const string PREFAB_PATH = "Assets/Prefabs/Ui/Reinforcement/PlacementControlsUi.prefab";

        [Test]
        public void Prefab_BindsEveryReference_NeverBlocksTheDrop_AndResolvesByItsTypeName()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PREFAB_PATH);
            Assert.That(prefab, Is.Not.Null, PREFAB_PATH);
            using var bindings = new SerializedObject(prefab.GetComponent<PlacementControlsUi>());
            Assert.That(bindings.FindProperty("canvasGroup").objectReferenceValue, Is.Not.Null);
            SerializedProperty controls = bindings.FindProperty("rotationControls");
            Assert.That(controls.arraySize, Is.GreaterThan(0));
            for (int i = 0; i < controls.arraySize; i++)
            {
                Assert.That(controls.GetArrayElementAtIndex(i).objectReferenceValue, Is.Not.Null, $"control {i}");
            }

            foreach (Graphic graphic in prefab.GetComponentsInChildren<Graphic>(true))
            {
                Assert.That(graphic.raycastTarget, Is.False, graphic.name);
            }

            AddressableAssetEntry entry = AddressableAssetSettingsDefaultObject.Settings
                .FindAssetEntry(AssetDatabase.AssetPathToGUID(PREFAB_PATH));
            Assert.That(entry, Is.Not.Null);
            Assert.That(entry.address, Is.EqualTo(nameof(PlacementControlsUi)));
            Assert.That(entry.parentGroup.Name, Is.EqualTo("Ui"));
        }

        [Test]
        public void Placement_ShowsTheBarUntilItEnds_WithTurnControlsOnlyForRotatableUnits()
        {
            GameObject instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PREFAB_PATH));
            try
            {
                PlacementControlsUi ui = instance.GetComponent<PlacementControlsUi>();
                using var bindings = new SerializedObject(ui);
                var turnControl = (GameObject)bindings.FindProperty("rotationControls")
                    .GetArrayElementAtIndex(0).objectReferenceValue;
                var model = new ReinforcementModel(null);
                var controller = new PlacementControlsUiController(new FakeUiService(ui), model);
                controller.Initialize();
                Assert.That(ui.IsVisible, Is.False);

                model.InvokePlacementStarted(true);
                Assert.That(ui.IsVisible, Is.True);
                Assert.That(turnControl.activeSelf, Is.True);

                model.InvokePlacementEnded();
                Assert.That(ui.IsVisible, Is.False);

                model.InvokePlacementStarted(false);
                Assert.That(ui.IsVisible, Is.True);
                Assert.That(turnControl.activeSelf, Is.False);

                model.InvokePlacementEnded();
                controller.LateDispose();
                model.InvokePlacementStarted(true);
                Assert.That(ui.IsVisible, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        private sealed class FakeUiService : IUiService
        {
            private readonly BaseUi _ui;

            public FakeUiService(BaseUi ui) => _ui = ui;

            public TUi CreateUi<TUi>() where TUi : BaseUi => (TUi)_ui;
            public void SetHudVisible(bool isVisible) => throw new NotSupportedException();
            public void SetContentLayout(bool isFaction, bool isGroup) => throw new NotSupportedException();
            public void SetContentVisible(bool isVisible) => throw new NotSupportedException();
        }
    }
}
