using System;
using System.Reflection;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using EmpireAtWar.Ui.Hud.Map;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Ui")]
    public sealed class MiniMapUiLifecycleTests
    {
        private const string PREFAB_PATH = "Assets/Prefabs/Ui/MiniMap/MiniMapUi.prefab";

        [Test]
        public void MiniMapSurfaceHasNoMissingPrefabAndKeepsItsBindings()
        {
            var root = PrefabUtility.LoadPrefabContents(PREFAB_PATH);
            try
            {
                var surface = root.transform.Find("Panel/MiniMap");
                Assert.That(surface, Is.Not.Null);
                Assert.That(PrefabUtility.IsPrefabAssetMissing(surface.gameObject), Is.False);
                Assert.That(surface.GetComponent<UnityEngine.UI.RectMask2D>(), Is.Not.Null,
                    "Hazards, asteroids and markers must be clipped to the minimap frame.");
                var ui = new SerializedObject(root.GetComponent<MiniMapUi>());
                foreach (string field in new[] { "miniMapRectTransform", "tooltipHover", "iconParent",
                             "mapImage", "cameraFootprintView", "obstacleView", "hazardView", "moveTargetView", "fogImage" })
                    Assert.That(ui.FindProperty(field).objectReferenceValue, Is.Not.Null, field);
                var data = AssetDatabase.LoadAssetAtPath<MiniMapData>("Assets/Settings/Data/Models/MiniMap/MiniMapData.asset");
                Assert.That(data.SquadronBadgePrefab, Is.Not.Null);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        [Test]
        public void SquadronLayout_GroupsOverlappingMarkersAcrossCellBoundariesForTheSameTeam()
        {
            var layout = new MiniMapSquadronLayout();
            TeamId friendly = new TeamId(0);
            TeamId hostile = new TeamId(1);

            int friendlyCluster = layout.Add(friendly, new Vector2(9f, -1f));
            Assert.That(layout.Add(friendly, new Vector2(11f, 1f)), Is.EqualTo(friendlyCluster));
            int hostileCluster = layout.Add(hostile, new Vector2(11f, 1f));

            Assert.That(hostileCluster, Is.Not.EqualTo(friendlyCluster));
            Assert.That(layout.GetCount(friendlyCluster), Is.EqualTo(2));
            Assert.That(layout.GetCount(hostileCluster), Is.EqualTo(1));
        }

        [TestCase(10f, 0f)]
        [TestCase(0f, -10f)]
        public void SquadronLayout_KeepsTouchingMarkersSeparate(float x, float y)
        {
            var layout = new MiniMapSquadronLayout();
            TeamId team = new TeamId(0);

            int first = layout.Add(team, Vector2.zero);
            int second = layout.Add(team, new Vector2(x, y));

            Assert.That(second, Is.Not.EqualTo(first));
            Assert.That(layout.GetCount(first), Is.EqualTo(1));
            Assert.That(layout.GetCount(second), Is.EqualTo(1));
        }

        [Test]
        public void SquadronLayout_GroupsOnlyMarkersOverlappingTheRepresentative()
        {
            var layout = new MiniMapSquadronLayout();
            TeamId team = new TeamId(0);

            int first = layout.Add(team, Vector2.zero);
            Assert.That(layout.Add(team, new Vector2(8f, 0f)), Is.EqualTo(first));
            int second = layout.Add(team, new Vector2(16f, 0f));

            Assert.That(second, Is.Not.EqualTo(first));
            Assert.That(layout.GetCount(first), Is.EqualTo(2));
            Assert.That(layout.GetCount(second), Is.EqualTo(1));
        }

        [Test]
        public void SquadronLayout_ClearAllowsReuseWithoutCarryingOverRepresentatives()
        {
            var layout = new MiniMapSquadronLayout();
            TeamId team = new TeamId(0);
            layout.Add(team, Vector2.zero);
            layout.Add(team, Vector2.one);

            layout.Clear();

            int first = layout.Add(team, new Vector2(100f, 100f));
            int second = layout.Add(team, Vector2.zero);
            Assert.That(second, Is.Not.EqualTo(first));
            Assert.That(layout.GetCount(first), Is.EqualTo(1));
            Assert.That(layout.GetCount(second), Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ExplicitInitializationSubscribesOnceAndBothTeardownOrdersUnsubscribe(bool destroyFirst)
        {
            MiniMapData model = ScriptableObject.CreateInstance<MiniMapData>();
            model.MapRange = new Vector2Range();
            typeof(Vector2Range).BaseType.GetField("<Min>k__BackingField",
                BindingFlags.Instance | BindingFlags.NonPublic).SetValue(model.MapRange, Vector2.zero);
            typeof(Vector2Range).BaseType.GetField("<Max>k__BackingField",
                BindingFlags.Instance | BindingFlags.NonPublic).SetValue(model.MapRange, Vector2.one * 100f);
            MiniMapUi prefab = AssetDatabase.LoadAssetAtPath<MiniMapUi>(PREFAB_PATH);
            MiniMapUi ui = UnityEngine.Object.Instantiate(prefab);
            try
            {
                ui.AssignPresenter(new PresenterStub());
                ui.SetData(model, new ColorsStub());
                ui.Initialize();
                ui.Initialize();
                foreach (string eventName in new[] { "OnMarkerAdded", "OnMarkerRemoved" })
                    Assert.That(SubscriberCount(model, eventName), Is.EqualTo(1), eventName);

                if (destroyFirst) UnityEngine.Object.DestroyImmediate(ui.gameObject);
                ui.Dispose();
                ui.Dispose();

                foreach (string eventName in new[] { "OnMarkerAdded", "OnMarkerRemoved" })
                    Assert.That(SubscriberCount(model, eventName), Is.Zero, eventName);
            }
            finally
            {
                if (ui != null) UnityEngine.Object.DestroyImmediate(ui.gameObject);
                UnityEngine.Object.DestroyImmediate(model);
            }
        }

        private static int SubscriberCount(MiniMapData model, string eventName)
        {
            var handlers = (Delegate)typeof(MiniMapData)
                .GetField(eventName, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(model);
            return handlers == null ? 0 : handlers.GetInvocationList().Length;
        }

        private sealed class PresenterStub : IMiniMapPresenter
        {
            public void MoveCamera(Vector3 point) { }
            public void OrderMove(Vector3 point) { }
        }

        private sealed class ColorsStub : IPlayerColors
        {
            public Color GetColor(PlayerId owner) => Color.white;
        }
    }
}
