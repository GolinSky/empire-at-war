using System.Reflection;
using DG.Tweening;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using UnityEditor;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Capture")]
    public sealed class CaptureRingViewTests
    {
        [TestCase(CaptureSiteState.Neutral, OwnerRelation.Neutral, OwnerRelation.Neutral, false, false, true)]
        [TestCase(CaptureSiteState.Owned, OwnerRelation.Own, OwnerRelation.Neutral, false, true, true)]
        [TestCase(CaptureSiteState.Owned, OwnerRelation.Ally, OwnerRelation.Neutral, false, false, true)]
        [TestCase(CaptureSiteState.Owned, OwnerRelation.Enemy, OwnerRelation.Neutral, false, false, true)]
        [TestCase(CaptureSiteState.Owned, OwnerRelation.Own, OwnerRelation.Enemy, false, true, true)]
        [TestCase(CaptureSiteState.Owned, OwnerRelation.Own, OwnerRelation.Neutral, true, true, true)]
        [TestCase(CaptureSiteState.Constructing, OwnerRelation.Own, OwnerRelation.Neutral, false, false, false)]
        [TestCase(CaptureSiteState.Operational, OwnerRelation.Own, OwnerRelation.Neutral, false, false, false)]
        public void SiteState_DrivesBlinkAndVisibility(CaptureSiteState state, OwnerRelation owner,
            OwnerRelation capturer, bool contested, bool blink, bool visible)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/View/CaptureSites/CaptureSite.prefab");
            GameObject root = Object.Instantiate(prefab);
            try
            {
                CaptureSiteComponent view = root.GetComponent<CaptureSiteComponent>();
                var ring = (CaptureRing)new SerializedObject(view).FindProperty("captureRing").objectReferenceValue;
                var renderer = (MeshRenderer)new SerializedObject(ring).FindProperty("ringRenderer").objectReferenceValue;
                view.Render(owner, state, SiteFacilityType.Mining, "MINE", capturer, 0.2f, 0.4f, contested,
                    contested ? OwnerRelation.Own : OwnerRelation.Neutral,
                    contested ? OwnerRelation.Enemy : OwnerRelation.Neutral);
                view.SetVisibility(true, false);
                Assert.That(typeof(CaptureRing).GetField("_blink", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(ring), Is.EqualTo(blink));
                Assert.That(renderer.enabled, Is.EqualTo(visible));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [TestCase("CaptureSite", SiteFacilityType.Mining)]
        [TestCase("SatelliteCaptureSite", SiteFacilityType.QuadLaserSatellite)]
        public void HiddenSite_DrawsNeitherRingNorModel_AndABuiltFacilityReplacesTheModel(string prefabName,
            SiteFacilityType facilityType)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/View/CaptureSites/{prefabName}.prefab");
            GameObject root = Object.Instantiate(prefab);
            try
            {
                CaptureSiteComponent view = root.GetComponent<CaptureSiteComponent>();
                var ring = (CaptureRing)new SerializedObject(view).FindProperty("captureRing").objectReferenceValue;
                var renderer = (MeshRenderer)new SerializedObject(ring).FindProperty("ringRenderer").objectReferenceValue;
                var model = (Transform)new SerializedObject(view).FindProperty("asteroidRocks").objectReferenceValue;

                Render(view, CaptureSiteState.Neutral, facilityType);
                view.SetVisibility(false, false);
                Assert.That(renderer.enabled, Is.False);
                Assert.That(model.gameObject.activeSelf, Is.False);

                Render(view, CaptureSiteState.Neutral, facilityType);
                Assert.That(model.gameObject.activeSelf, Is.False);

                view.SetVisibility(true, false);
                Assert.That(renderer.enabled, Is.True);
                Assert.That(model.gameObject.activeSelf, Is.True);

                Render(view, CaptureSiteState.Operational, facilityType);
                view.SetVisibility(true, false);
                Assert.That(model.gameObject.activeSelf, Is.False);
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static void Render(CaptureSiteComponent view, CaptureSiteState state, SiteFacilityType facilityType) =>
            view.Render(OwnerRelation.Neutral, state, facilityType, "", OwnerRelation.Neutral, 0f, 0f, false);

        [TestCase("CaptureSite", SiteFacilityType.Mining)]
        [TestCase("SatelliteCaptureSite", SiteFacilityType.QuadLaserSatellite)]
        public void SiteCaptureColor_CyclesInTwoSeconds_AndRepeatedRenderDoesNotRestart(string prefabName,
            SiteFacilityType facilityType)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/View/CaptureSites/{prefabName}.prefab");
            GameObject root = Object.Instantiate(prefab);
            try
            {
                CaptureSiteComponent view = root.GetComponent<CaptureSiteComponent>();
                var ring = (CaptureRing)new SerializedObject(view).FindProperty("captureRing").objectReferenceValue;
                var renderer = (MeshRenderer)new SerializedObject(ring).FindProperty("ringRenderer").objectReferenceValue;
                view.Render(OwnerRelation.Neutral, CaptureSiteState.Neutral, facilityType, "", OwnerRelation.Own,
                    0.2f, 0f, false);
                view.SetVisibility(true, false);
                var tween = (Tween)typeof(CaptureRing).GetField("_blinkTween", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(ring);
                var block = new MaterialPropertyBlock();
                Color neutral = ring.GetColor(OwnerRelation.Neutral, false);
                Color player = ring.GetColor(OwnerRelation.Own, false);

                tween.Goto(0.5f);
                view.Render(OwnerRelation.Neutral, CaptureSiteState.Neutral, facilityType, "", OwnerRelation.Own,
                    0.4f, 0f, false);
                renderer.GetPropertyBlock(block);
                Color halfway = block.GetColor("_BaseColor");
                Assert.That(halfway.r, Is.EqualTo((neutral.r + player.r) * 0.5f).Within(0.001f));
                Assert.That(halfway.g, Is.EqualTo((neutral.g + player.g) * 0.5f).Within(0.001f));
                tween.Goto(1f);
                renderer.GetPropertyBlock(block);
                AssertColorEqual(block.GetColor("_BaseColor"), player);
                tween.Goto(2f);
                renderer.GetPropertyBlock(block);
                AssertColorEqual(block.GetColor("_BaseColor"), neutral);

                ring.Render(OwnerRelation.Own, false, false, false);
                Assert.That(typeof(CaptureRing).GetField("_blinkTween", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(ring), Is.Null);
                renderer.GetPropertyBlock(block);
                AssertColorEqual(block.GetColor("_BaseColor"), player);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void ContestedNeutralSite_UsesBothSides_AndKeepsCapturePanelHidden()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/View/CaptureSites/CaptureSite.prefab");
            GameObject root = Object.Instantiate(prefab);
            try
            {
                CaptureSiteComponent view = root.GetComponent<CaptureSiteComponent>();
                var serializedView = new SerializedObject(view);
                var ring = (CaptureRing)serializedView.FindProperty("captureRing").objectReferenceValue;
                var canvas = (Canvas)serializedView.FindProperty("statusCanvas").objectReferenceValue;
                var renderer = (MeshRenderer)new SerializedObject(ring).FindProperty("ringRenderer").objectReferenceValue;
                view.Render(OwnerRelation.Neutral, CaptureSiteState.Neutral, SiteFacilityType.Mining, "MINE",
                    OwnerRelation.Neutral, 0f, 0f, true, OwnerRelation.Own, OwnerRelation.Enemy);
                view.SetVisibility(true, true);
                Assert.That(canvas.gameObject.activeSelf, Is.False);
                var block = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(block);
                AssertColorEqual(block.GetColor("_BaseColor"), ring.GetColor(OwnerRelation.Own, false));
                var tween = (Tween)typeof(CaptureRing).GetField("_blinkTween", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(ring);
                tween.Goto(1f);
                renderer.GetPropertyBlock(block);
                AssertColorEqual(block.GetColor("_BaseColor"), ring.GetColor(OwnerRelation.Enemy, false));
                ring.SetVisibility(false);
                Assert.That(typeof(CaptureRing).GetField("_blinkTween", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(ring), Is.Null);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void ReinforcementZone_CapturePanelStaysHidden_WhileRingBlinks()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/View/ReinforcementZones/ReinforcementZone.prefab");
            GameObject root = Object.Instantiate(prefab);
            try
            {
                ReinforcementZoneComponent view = root.GetComponent<ReinforcementZoneComponent>();
                var serializedView = new SerializedObject(view);
                var canvas = (Canvas)serializedView.FindProperty("captureCanvas").objectReferenceValue;
                var ring = (CaptureRing)serializedView.FindProperty("captureRing").objectReferenceValue;
                view.Render(OwnerRelation.Neutral, OwnerRelation.Own, 0.2f, false);
                view.SetVisibility(true, true);
                Assert.That(canvas.gameObject.activeSelf, Is.False);
                Assert.That(typeof(CaptureRing).GetField("_captureBlink", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(ring), Is.True);
                var tween = (Tween)typeof(CaptureRing).GetField("_blinkTween", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(ring);
                Assert.That(tween.Duration(false), Is.EqualTo(1f));
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static void AssertColorEqual(Color actual, Color expected)
        {
            Assert.That(actual.r, Is.EqualTo(expected.r).Within(0.00001f));
            Assert.That(actual.g, Is.EqualTo(expected.g).Within(0.00001f));
            Assert.That(actual.b, Is.EqualTo(expected.b).Within(0.00001f));
            Assert.That(actual.a, Is.EqualTo(expected.a).Within(0.00001f));
        }

        [Test]
        public void BuiltRingStaysHiddenAfterVisibilityRefresh_ReleaseShowsIt()
        {
            var root = new GameObject("Capture ring test");
            try
            {
                MeshRenderer renderer = root.AddComponent<MeshRenderer>();
                CaptureRing ring = root.AddComponent<CaptureRing>();
                typeof(CaptureRing).GetField("ringRenderer", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(ring, renderer);
                ring.Render(OwnerRelation.Own, false, false, true);
                ring.SetVisibility(true);
                Assert.That(renderer.enabled, Is.False);
                ring.Render(OwnerRelation.Neutral, false, false, false);
                Assert.That(renderer.enabled, Is.True);
                ring.SetVisibility(false);
                Assert.That(renderer.enabled, Is.False);
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
