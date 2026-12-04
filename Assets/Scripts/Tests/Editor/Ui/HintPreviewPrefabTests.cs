using System.Linq;
using EmpireAtWar.Tutorial.Card;
using EmpireAtWar.Tutorial.Hints;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace EmpireAtWar.Tests.Editor
{
    // Hint cards show authored preview prefabs (no runtime copies of live HUD objects).
    [Category("Ui")]
    public sealed class HintPreviewPrefabTests
    {
        private const string HINT_UI_PATH = "Assets/Prefabs/Ui/Tutorial/HintUi.prefab";

        [Test]
        public void HintUi_PreviewPanelAndSlotAreAssigned()
        {
            HintUi ui = AssetDatabase.LoadAssetAtPath<GameObject>(HINT_UI_PATH).GetComponentInChildren<HintUi>(true);
            var serialized = new SerializedObject(ui);

            Assert.That(serialized.FindProperty("previewPanel").objectReferenceValue, Is.Not.Null);
            Assert.That(serialized.FindProperty("previewSlot").objectReferenceValue, Is.Not.Null);
        }

        [Test]
        public void HintPreviews_HoldOnlyVisualComponents()
        {
            HintPreviewView[] previews = AssetDatabase.FindAssets($"t:{nameof(HintDefinition)}")
                .Select(guid => AssetDatabase.LoadAssetAtPath<HintDefinition>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(hint => hint.Preview != null)
                .Select(hint => hint.Preview)
                .ToArray();

            Assert.That(previews, Is.Not.Empty, "At least one hint shows a preview.");
            foreach (HintPreviewView preview in previews)
            {
                Component[] logic = preview.GetComponentsInChildren<Component>(true)
                    .Where(c => !(c is Transform || c is CanvasRenderer || c is Graphic || c is HintPreviewView))
                    .ToArray();
                Assert.That(logic, Is.Empty, $"{preview.name} must hold only visuals: " +
                    string.Join(", ", logic.Select(c => c.GetType().Name)));
            }
        }
    }
}
