using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using EmpireAtWar.Components.Ship.Health.Overlay;
using EmpireAtWar.Controllers.Game;
using EmpireAtWar.Entities.CaptureSites;
using EmpireAtWar.Entities.Game;
using EmpireAtWar.Entities.Map;
using EmpireAtWar.Entities.Map.Generation;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Models.ReinforcementZones;
using EmpireAtWar.Repository;
using EmpireAtWar.Services.Settings;
using EmpireAtWar.Services.VContainer;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using global::VContainer;
using global::VContainer.Unity;
using Object = UnityEngine.Object;
using ILifecycleInitializable = EmpireAtWar.Lifecycle.IInitializable;
using IPostTickable = EmpireAtWar.Lifecycle.IPostTickable;
using ITickable = EmpireAtWar.Lifecycle.ITickable;

namespace EmpireAtWar.Tests.Editor
{
    // W0-c characterization (Q7 P6, P11): ties in OrderedLifecycleCoordinator run in registration order, so splitting
    // the battle-scope registrations can reorder order-0 tickables and the PostTick batches without any error.
    // These snapshots make that change visible. Update them only on purpose, in the commit that means to reorder.
    // Built for a Skirmish duel in the Editor: BattleSimulation/Survival modes and the player-only
    // BattleCrashContextTracker (#if !UNITY_EDITOR) register differently and are not covered.
    [Category("Composition")]
    public sealed class BattleScopeTickOrderSnapshotTests
    {
        private const string PROJECT_PREFAB_PATH = "Assets/Resources/ProjectContext.prefab";
        private const string SKIRMISH_PREFAB_PATH = "Assets/Prefabs/View/LifetimeScopes/SceneContext.prefab";
        private const string BATTLE_SCENE_PATH = "Assets/Scenes/Battle/Battle.unity";
        private const string CAPTURE_SITE_DATA_PATH = "Assets/Settings/Data/Models/CaptureSites/CaptureSiteData.asset";
        private const int MAP_SEED = 73517;

        private static readonly string[] ExpectedOrderZeroTicks =
        {
            "EmpireAtWar.Services.SuperWeapons.SuperWeaponFireService",
            "EmpireAtWar.Services.CaptureSites.CaptureSitesSystem",
            "EmpireAtWar.Entities.CaptureSites.CaptureSiteBuildUiController",
            "EmpireAtWar.Services.Vision.VisionService",
            "EmpireAtWar.Presenters.MiniMap.MiniMapFogMask",
            "EmpireAtWar.Services.Player.UnitHighlightService",
            "EmpireAtWar.Services.Enemy.TeamHostileIntelService",
            "EmpireAtWar.Services.Enemy.EnemyAiScheduler",
            "EmpireAtWar.Services.Tooltip.TooltipService",
            "EmpireAtWar.Entities.Tooltip.TooltipLifecyclePresenter",
            "EmpireAtWar.Services.TacticalMarkers.TacticalMarkerRegistry",
            "EmpireAtWar.Services.UnitOrders.PaceClusterMergeService",
            "EmpireAtWar.Services.TacticalMarkers.MarkerResolutionWatcher",
            "EmpireAtWar.Components.Ship.Health.HardPointOverlay.HardPointOverlayPresenter",
            "EmpireAtWar.Services.Battle.UnitHoverService",
            "EmpireAtWar.Entities.Tooltip.WorldTooltipPresenter",
            "EmpireAtWar.Services.Saves.BattleAutosave",
            "EmpireAtWar.Services.Vision.EnemyBaseFogLift",
            "EmpireAtWar.Services.Saves.BattleClock",
            "EmpireAtWar.Services.Battle.BattleVictoryService",
            "EmpireAtWar.Entities.BattleNotifications.BattleNotificationUiController",
            "EmpireAtWar.Entities.PerformanceOverlay.PerformanceOverlayUiController",
            "EmpireAtWar.Entities.MainMenu.Settings.SettingsRouteUiController",
            "EmpireAtWar.Services.ShipAbilities.Abilities.HarmonicBombEffects",
            "EmpireAtWar.Services.ShipAbilities.HarmonicBombService",
            "EmpireAtWar.Services.Repair.RepairService",
            "EmpireAtWar.Services.Repair.FieldRepairService",
            "EmpireAtWar.Services.ShipAbilities.Abilities.GravityWellEffects",
            "EmpireAtWar.Services.ShipAbilities.ShipAbilityService",
            "EmpireAtWar.Entities.TacticalMarkers.MarkerInputController",
            "EmpireAtWar.Services.Analytics.PerformanceAnalyticsSampler",
            "EmpireAtWar.Entities.CoreGameUi.CoreGameUiController",
            "EmpireAtWar.Services.Input.ControlGroupInput",
            "EmpireAtWar.Entities.ControlGroups.ControlGroupUiController",
            "EmpireAtWar.Services.UnitExplosion.HardPointExplosionPool",
            "EmpireAtWar.Services.UnitExplosion.HullScorchBlastPool",
            "EmpireAtWar.Services.UnitExplosion.MuzzleBlastPool",
            "EmpireAtWar.Services.Timing.SlowTickService",
            "EmpireAtWar.Services.Audio.InterfaceSfxService",
            "EmpireAtWar.ViewComponents.Weapon.BoltFlightBatch",
            "EmpireAtWar.ViewComponents.Weapon.ShotPoolPrewarmer",
            "EmpireAtWar.Services.Squadrons.SquadronOrderScheduler",
            "EmpireAtWar.Components.Weapon.IncomingMissileRegistry",
            "EmpireAtWar.Components.Ship.Health.Overlay.HealthOverlayPresenter",
            "EmpireAtWar.Services.Camera.CameraService",
            "EmpireAtWar.Components.Squadrons.Icon.BattleMarkerLayer",
            "EmpireAtWar.Services.Input.PointerGestures",
            "EmpireAtWar.Services.Camera.CameraInput",
            "EmpireAtWar.Services.Battle.SelectionInput",
            "EmpireAtWar.Services.Hazards.HazardService",
            "EmpireAtWar.Services.Radar.RadarScanService",
            "EmpireAtWar.Services.UnitWreck.UnitWreckService",
            "EmpireAtWar.Services.UnitExplosion.UnitExplosionService",
            "EmpireAtWar.Services.ReinforcementZones.ReinforcementZonesSystem",
        };

        private static readonly string[] ExpectedPostTicks =
        {
            "0 EmpireAtWar.Services.ShipAbilities.PlayerAutoPowerService",
            "0 EmpireAtWar.ViewComponents.Weapon.BoltFlightBatch",
            "0 EmpireAtWar.ViewComponents.Squadrons.FighterPoseBatch",
        };

        private GameObject _root;
        private ProjectScope _project;
        private SkirmishScope _battle;
        private float _timeScale;
        private int _vSync;
        private int _frameRate;
        private int _quality;

        [SetUp]
        public void SetUp()
        {
            _timeScale = Time.timeScale;
            _vSync = QualitySettings.vSyncCount;
            _frameRate = Application.targetFrameRate;
            _quality = QualitySettings.GetQualityLevel();
            _root = new GameObject(nameof(BattleScopeTickOrderSnapshotTests));
            _root.SetActive(false);
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                try { DisposeRoot(_battle); }
                finally { DisposeRoot(_project); }
            }
            finally
            {
                Object.DestroyImmediate(_root);
                Time.timeScale = _timeScale;
                if (QualitySettings.GetQualityLevel() != _quality) QualitySettings.SetQualityLevel(_quality, true);
                QualitySettings.vSyncCount = _vSync;
                Application.targetFrameRate = _frameRate;
            }
        }

        [Test]
        public void BattleScope_OrderZeroTickAndPostTickOrderMatchSnapshot()
        {
            BuildProject();
            BuildBattle();
            OrderedLifecycleCoordinator coordinator = _battle.Container.Resolve<OrderedLifecycleCoordinator>();

            string[] orderZeroTicks = Callbacks<ITickable>(coordinator, "_tickables")
                .Where(callback => OrderOf(callback, order => order.Tick) == 0)
                .Select(callback => callback.GetType().FullName).ToArray();
            string[] postTicks = Callbacks<IPostTickable>(coordinator, "_postTickables")
                .Select(callback => $"{OrderOf(callback, order => order.PostTick)} {callback.GetType().FullName}")
                .ToArray();

            string actual = "Actual order-0 Tick:\n" + Format(orderZeroTicks) + "\nActual PostTick:\n" + Format(postTicks);
            Assert.That(orderZeroTicks, Is.EqualTo(ExpectedOrderZeroTicks), "Order-0 Tick order changed. " + actual);
            Assert.That(postTicks, Is.EqualTo(ExpectedPostTicks), "PostTick order changed. " + actual);
        }

        private static T[] Callbacks<T>(OrderedLifecycleCoordinator coordinator, string field) =>
            (T[])typeof(OrderedLifecycleCoordinator).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(coordinator);

        private static int OrderOf(object callback, Func<LifecycleOrderAttribute, int> select)
        {
            LifecycleOrderAttribute order = callback.GetType().GetCustomAttribute<LifecycleOrderAttribute>();
            return order == null ? 0 : select(order);
        }

        private static string Format(IEnumerable<string> names) =>
            string.Join("\n", names.Select(name => $"            \"{name}\","));

        private void BuildProject()
        {
            _project = InstantiateScope<ProjectScope>(PROJECT_PREFAB_PATH);
            using (LifetimeScope.EnqueueParent(null))
            using (LifetimeScope.Enqueue(builder =>
            {
                if (ReferenceEquals(builder.ApplicationOrigin, _project))
                    builder.RegisterInstance<ISettingsRepository>(new MemorySettings());
            })) _project.Build();
            _project.GameData.Battle = SkirmishPreset.Create(TestPlayers.CreateDuel().Players,
                _project.GameData.PlanetType, MapSize.Small, _project.GameData.VictoryCondition, 1000f, true, 0).Build();
        }

        // Same setup as RealEntityCompositionTests.BuildSaveBattle; the extra registrations are Initialize-only.
        private void BuildBattle()
        {
            _root.SetActive(false);
            _battle = InstantiateScope<SkirmishScope>(SKIRMISH_PREFAB_PATH);
            _battle.parentReference.Object = _project;
            _root.SetActive(true);
            var authored = new SerializedObject(_battle);
            authored.FindProperty("reinforcementZoneData").objectReferenceValue = AssetDatabase
                .GetDependencies(BATTLE_SCENE_PATH)
                .Select(AssetDatabase.LoadAssetAtPath<ReinforcementZoneData>).Single(data => data != null);
            authored.ApplyModifiedPropertiesWithoutUndo();
            var settings = (MapGenerationSettings)authored.FindProperty("settings").objectReferenceValue;
            var mapView = (MapLayoutView)authored.FindProperty("mapLayoutView").objectReferenceValue;
            typeof(MapLayoutView).GetField("_siteData", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(mapView, AssetDatabase.LoadAssetAtPath<CaptureSiteData>(CAPTURE_SITE_DATA_PATH));
            MapLayout layout = new MapLayoutGenerator(settings, mapView.FeatureRadii).Generate(
                _project.GameData.MapSize, _project.GameData.Players, new System.Random(MAP_SEED), MAP_SEED);
            using (LifetimeScope.Enqueue(builder =>
            {
                if (!ReferenceEquals(builder.ApplicationOrigin, _battle)) return;
                builder.Register<MapSetup>(Lifetime.Singleton).AsImplementedInterfaces().WithParameter(layout);
                builder.RegisterInstance<IBattleStartupSequence>(new CompletedStartup());
            })) _battle.Build();
        }

        private TScope InstantiateScope<TScope>(string path) where TScope : LifetimeScope
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab, Is.Not.Null, path);
            TScope source = prefab.GetComponent<TScope>();
            Assert.That(source, Is.Not.Null, path);
            TScope scope = Object.Instantiate(source, _root.transform, false);
            scope.autoRun = false;
            if (scope is ProjectScope project)
            {
                var loader = new AddressableHandleLoader();
                var assets = new CachedAssetService(loader);
                typeof(ProjectScope).GetField("_assetLoader", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(project, loader);
                typeof(AssetLifetimeScope).GetMethod("OwnAssets", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(project, new object[] { assets });
                typeof(ProjectScope).GetProperty(nameof(ProjectScope.GameData))
                    .SetValue(project, Object.Instantiate(assets.Load<GameData>(nameof(GameData))));
                typeof(ProjectScope).GetProperty(nameof(ProjectScope.BattlePreloader))
                    .SetValue(project, new BattleAssetPreloader(loader));
            }
            return scope;
        }

        private static void DisposeRoot(LifetimeScope scope)
        {
            if (scope == null) return;
            try { scope.DisposeCore(); }
            finally { Object.DestroyImmediate(scope.gameObject); }
        }

        [LifecycleOrder(Initialize = -1000)]
        private sealed class MapSetup : ILifecycleInitializable
        {
            private readonly MapModel _map;
            private readonly MapLayout _layout;
            private readonly HealthOverlayView _healthOverlay;

            public MapSetup(MapModel map, MapLayout layout, HealthOverlayView healthOverlay)
            {
                _map = map;
                _layout = layout;
                _healthOverlay = healthOverlay;
            }

            public void Initialize()
            {
                _map.SetLayout(_layout);
                // EditMode does not dispatch Awake on ordinary MonoBehaviours created by the scope.
                typeof(HealthOverlayView).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(_healthOverlay, null);
            }
        }

        private sealed class MemorySettings : ISettingsRepository
        {
            public SettingsLoadStatus Load(out SettingsData data)
            {
                data = new SettingsData();
                data.Display.WindowMode = Screen.fullScreenMode switch
                {
                    FullScreenMode.ExclusiveFullScreen => DisplayWindowMode.ExclusiveFullscreen,
                    FullScreenMode.FullScreenWindow => DisplayWindowMode.Borderless,
                    _ => DisplayWindowMode.Windowed,
                };
                data.Display.SetResolution(Screen.width, Screen.height);
                data.Graphics.VSync = QualitySettings.vSyncCount != 0;
                data.Graphics.FrameRateLimit = Math.Max(0, Application.targetFrameRate);
                return SettingsLoadStatus.Loaded;
            }

            public void Save(SettingsData data) { }
        }

        private sealed class CompletedStartup : IBattleStartupSequence
        {
            public Awaitable RunAsync(CancellationToken cancellationToken)
            {
                var completion = new AwaitableCompletionSource();
                completion.SetResult();
                return completion.Awaitable;
            }
        }
    }
}
