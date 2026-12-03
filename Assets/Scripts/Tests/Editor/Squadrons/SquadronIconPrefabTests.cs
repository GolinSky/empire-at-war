using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using DG.Tweening;
using EmpireAtWar.Battle.Orders;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Squadrons")]
    public sealed class SquadronIconPrefabTests
    {
        private const string SQUADRON_PREFAB_FOLDER = "Assets/Prefabs/Models/Squadrons";
        private const string FRAME_SHADER = "EmpireAtWar/UI/Squadron Frame";
        private const string ICON_SHADER = "EmpireAtWar/UI/Squadron Icon";

        [Test]
        public void ClickAndMarquee_UseTheDisplayedVisualRectangle()
        {
            GameObject root = new GameObject("Marker", typeof(RectTransform));
            try
            {
                var marker = new BattleMarker(null, (RectTransform)root.transform, null, null);
                var viewport = new Rect(0f, 0f, 400f, 400f);
                marker.Display(new Vector2(100f, 100f), viewport, 1f, 0L, 0.016f);
                Assert.That(marker.ScreenRect.center, Is.EqualTo(new Vector2(100f, 100f)));
                Assert.That(marker.ScreenRect.width, Is.EqualTo(72f), "The hit rectangle is the visual cell, not a larger click area.");
                Assert.That(SelectionQuery.ContainsScreenPoint(marker, new Vector2(135f, 100f)), Is.True);
                Assert.That(SelectionQuery.ContainsScreenPoint(marker, new Vector2(137f, 100f)), Is.False);
                Assert.That(SelectionQuery.OverlapsMarquee(marker, new MarqueeRectangle(
                    new MarqueePoint(135f, 98f), new MarqueePoint(140f, 102f))), Is.True);

                marker.Hide();
                Assert.That(SelectionQuery.ContainsScreenPoint(marker, new Vector2(100f, 100f)), Is.False);
                Assert.That(SelectionQuery.OverlapsMarquee(marker, new MarqueeRectangle(
                    new MarqueePoint(99f, 98f), new MarqueePoint(101f, 102f))), Is.False);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void AttackMark_PulsesTheRimWithoutChangingSelection()
        {
            GameObject root = new GameObject("Marker", typeof(RectTransform));
            try
            {
                Image frame = new GameObject("Frame", typeof(RectTransform)).AddComponent<Image>();
                Image icon = new GameObject("Icon", typeof(RectTransform)).AddComponent<Image>();
                frame.transform.SetParent(root.transform, false);
                icon.transform.SetParent(root.transform, false);
                var marker = new BattleMarker(null, (RectTransform)root.transform, frame, icon);
                Color team = Color.red;
                // Frame shader contract: idle alpha 0.5 .. 0.7, selected 0.8 .. 1.0; the excess is the mark.
                marker.SetColor(team, false);
                float idle = frame.color.a;

                marker.PlayAttackMark();
                DOTween.Goto(frame, 0.12f);
                Assert.That(frame.color.a, Is.GreaterThan(idle + 0.15f), "The mark peaks right after the order.");
                Assert.That(frame.color.a, Is.LessThan(0.75f), "An unselected squadron must not read as selected.");
                Assert.That((Vector3)(Vector4)frame.color, Is.EqualTo((Vector3)(Vector4)team), "Rim colour comes from the shader.");

                marker.SetColor(team, true);
                Assert.That(frame.color.a, Is.GreaterThan(0.95f), "Selection keeps the mark while it plays.");

                DOTween.Complete(frame);
                Assert.That(frame.color.a, Is.EqualTo(0.8f).Within(0.001f), "The mark fades out completely.");
            }
            finally
            {
                DOTween.Kill(root.GetComponentInChildren<Image>());
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void SquadronViews_MarkerRootIsAssignedAndHasNoOwnCanvas()
        {
            int checkedCount = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { SQUADRON_PREFAB_FOLDER }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                SquadronIconComponent icon = prefab.GetComponent<SquadronIconComponent>();
                if (icon == null) continue;

                SerializedProperty root = new SerializedObject(icon).FindProperty("iconRoot");
                RectTransform marker = (RectTransform)root.objectReferenceValue;
                Assert.That(marker, Is.Not.Null, path);
                // A canvas per marker rebuilds one batch per squadron every frame; the shared layer owns the canvas.
                Assert.That(marker.GetComponentsInChildren<Canvas>(true), Is.Empty, path);
                Assert.That(marker.gameObject.layer, Is.EqualTo(LayerMask.NameToLayer("WorldUi")), path);
                // The frame shader reads centre offsets from UV1: batched into the shared canvas, vertices are screen positions.
                Graphic frame = (Graphic)new SerializedObject(icon).FindProperty("frameImage").objectReferenceValue;
                if (frame.material.shader.name == FRAME_SHADER)
                    Assert.That(frame.GetComponent<SquadronFrameMeshEffect>(), Is.Not.Null, path);
                // The frame fills the square marker root, so the plate is square like the ship marker's.
                Assert.That(frame.rectTransform.sizeDelta, Is.EqualTo(Vector2.zero), path);
                Assert.That(marker.sizeDelta.x, Is.EqualTo(marker.sizeDelta.y), path);
                Image unitIcon = (Image)new SerializedObject(icon).FindProperty("iconImage").objectReferenceValue;
                Assert.That(unitIcon, Is.Not.Null, path);
                Assert.That(unitIcon.enabled, Is.True, path);
                Assert.That(unitIcon.material.shader.name, Is.EqualTo(ICON_SHADER), path);
                Assert.That(unitIcon.sprite, Is.Not.Null, path);
                string unitName = prefab.name.Replace("SquadronView", "");
                string iconFolder = unitName == "YWingBomber" || unitName == "TIEAvenger"
                    ? "ShipIcon"
                    : "SquadronIcon";
                string iconExtension = unitName == "AsajjVentressGinivex" || unitName == "SevranceTannGinivex"
                    ? "tga"
                    : "png";
                // The Ginivex heroes use their imported portrait sprites.
                Assert.That(AssetDatabase.GetAssetPath(unitIcon.sprite),
                    Does.StartWith($"Assets/Art/Textures/Ui/Icons/{iconFolder}/")
                        .And.EndWith($"/{unitName}Icon.{iconExtension}"), path);
                Assert.That(unitIcon.preserveAspect, Is.True, path);
                Assert.That(unitIcon.rectTransform.sizeDelta, Is.EqualTo(new Vector2(-13.5f, -13.5f)), path);
                Assert.That(unitIcon.rectTransform.anchoredPosition, Is.EqualTo(new Vector2(0f, -1.5f)), path);
                int unitImageCount = 0;
                foreach (Image image in marker.GetComponentsInChildren<Image>(true))
                {
                    Assert.That(image.name, Is.Not.EqualTo("Silhouette"), path);
                    if (image == frame || image.name == "Background") continue;
                    Assert.That(image, Is.SameAs(unitIcon), path);
                    unitImageCount++;
                }
                Assert.That(unitImageCount, Is.EqualTo(1), path);
                checkedCount++;
            }

            Assert.That(checkedCount, Is.GreaterThan(0));
        }
    }
}
