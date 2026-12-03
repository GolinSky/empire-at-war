using EmpireAtWar.Ui.Hud;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Composition;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Platform.Assets;
using EmpireAtWar.Platform.Settings;
using EmpireAtWar.Ui.Hud.UnitOverlays;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using global::VContainer;
using global::VContainer.Unity;
using Object = UnityEngine.Object;
using ILifecycleInitializable = EmpireAtWar.Lifecycle.IInitializable;
using IPostTickable = EmpireAtWar.Lifecycle.IPostTickable;
using ITickable = EmpireAtWar.Lifecycle.ITickable;
using ILateTickable = EmpireAtWar.Lifecycle.ILateTickable;

namespace EmpireAtWar.Tests.Editor
{
    // W0-c characterization (Q7 P6, P11): ties in OrderedLifecycleCoordinator run in registration order, so splitting
    // the battle-scope registrations can reorder order-0 tickables and the PostTick batches without any error.
    // These snapshots make that change visible. Update them only on purpose, in the commit that means to reorder.
    // Built in the Editor for Skirmish (duel), Survival and Battle Simulation. Not covered: Tutorial mode, online
    // host/client roles and the player-only BattleCrashContextTracker (#if !UNITY_EDITOR).
    [Category("Composition")]
    public sealed class BattleScopeTickOrderSnapshotTests
    {
        private const string PROJECT_PREFAB_PATH = "Assets/Resources/ProjectContext.prefab";
        private const string SKIRMISH_PREFAB_PATH = "Assets/Prefabs/View/LifetimeScopes/SceneContext.prefab";
        private const string BATTLE_SCENE_PATH = "Assets/Scenes/Battle/Battle.unity";
        private const string CAPTURE_SITE_DATA_PATH = "Assets/Settings/Data/Models/CaptureSites/CaptureSiteData.asset";
        private const int MAP_SEED = 73517;
        private const float SIMULATION_SPACING = 100f;

        private static readonly string[] ExpectedOrderZeroTicks =
        {
            "EmpireAtWar.Battle.Abilities.SuperWeaponFireService",
            "EmpireAtWar.Battle.Map.CaptureSitesSystem",
            "EmpireAtWar.Ui.Hud.Map.CaptureSiteBuildUiController",
            "EmpireAtWar.Battle.Vision.VisionService",
            "EmpireAtWar.Ui.Hud.Map.MiniMapFogMask",
            "EmpireAtWar.Battle.Orders.UnitHighlightService",
            "EmpireAtWar.Battle.EnemyAi.TeamHostileIntelService",
            "EmpireAtWar.Battle.EnemyAi.EnemyAiScheduler",
            "EmpireAtWar.Ui.Base.Tooltip.TooltipService",
            "EmpireAtWar.Ui.Base.Tooltip.TooltipLifecyclePresenter",
            "EmpireAtWar.Battle.Orders.TacticalMarkerRegistry",
            "EmpireAtWar.Battle.Orders.PaceClusterMergeService",
            "EmpireAtWar.Battle.Orders.MarkerResolutionWatcher",
            "EmpireAtWar.Ui.Hud.UnitOverlays.HardPointOverlayPresenter",
            "EmpireAtWar.Battle.Orders.UnitHoverService",
            "EmpireAtWar.Ui.Base.Tooltip.WorldTooltipPresenter",
            "EmpireAtWar.Platform.Saves.BattleAutosave",
            "EmpireAtWar.Battle.Flow.EnemyBaseFogLift",
            "EmpireAtWar.Battle.Flow.BattleClock",
            "EmpireAtWar.Battle.Flow.BattleOutcomeService",
            "EmpireAtWar.Ui.Hud.Notifications.BattleNotificationUiController",
            "EmpireAtWar.Ui.Hud.PerformanceOverlay.PerformanceOverlayUiController",
            "EmpireAtWar.Ui.Menu.Settings.SettingsRouteUiController",
            "EmpireAtWar.Battle.Abilities.HarmonicBombEffects",
            "EmpireAtWar.Battle.Abilities.HarmonicBombService",
            "EmpireAtWar.Battle.Health.RepairService",
            "EmpireAtWar.Battle.Health.FieldRepairService",
            "EmpireAtWar.Battle.Abilities.GravityWellEffects",
            "EmpireAtWar.Battle.Abilities.ShipAbilityService",
            "EmpireAtWar.Ui.Hud.Orders.MarkerInputController",
            "EmpireAtWar.Platform.Analytics.PerformanceAnalyticsSampler",
            "EmpireAtWar.Ui.Hud.CoreGame.CoreGameUiController",
            "EmpireAtWar.Platform.Input.ControlGroupInput",
            "EmpireAtWar.Ui.Hud.Orders.ControlGroupUiController",
            "EmpireAtWar.Battle.Health.HardPointExplosionPool",
            "EmpireAtWar.Battle.Health.HullScorchBlastPool",
            "EmpireAtWar.Battle.Combat.MuzzleBlastPool",
            "EmpireAtWar.Core.SlowTickService",
            "EmpireAtWar.Platform.Audio.InterfaceSfxService",
            "EmpireAtWar.Battle.Combat.BoltFlightBatch",
            "EmpireAtWar.Battle.Combat.ShotPoolPrewarmer",
            "EmpireAtWar.Battle.Entities.Squadrons.SquadronOrderScheduler",
            "EmpireAtWar.Battle.Combat.IncomingMissileRegistry",
            "EmpireAtWar.Ui.Hud.UnitOverlays.HealthOverlayPresenter",
            "EmpireAtWar.Platform.Camera.CameraService",
            "EmpireAtWar.Battle.Entities.BattleMarkerLayer",
            "EmpireAtWar.Platform.Input.PointerGestures",
            "EmpireAtWar.Platform.Camera.CameraInput",
            "EmpireAtWar.Battle.Orders.SelectionInput",
            "EmpireAtWar.Battle.Map.HazardService",
            "EmpireAtWar.Battle.Vision.RadarScanService",
            "EmpireAtWar.Battle.Health.UnitWreckService",
            "EmpireAtWar.Battle.Health.UnitExplosionService",
            "EmpireAtWar.Battle.Map.ReinforcementZonesSystem",
        };

        private static readonly string[] ExpectedPostTicks =
        {
            "0 EmpireAtWar.Battle.Abilities.PlayerAutoPowerService",
            "0 EmpireAtWar.Battle.Combat.BoltFlightBatch",
            "0 EmpireAtWar.Battle.Entities.Squadrons.FighterPoseBatch",
        };

        private static readonly string[] ExpectedLateTicks =
        {
            "-2000 EmpireAtWar.Battle.Entities.Squadrons.FighterPoseBatch",
            "-1000 EmpireAtWar.Battle.Combat.CombatAttackCoordinator",
            "0 EmpireAtWar.Ui.Hud.Map.CaptureSiteMiniMapPresenter",
            "0 EmpireAtWar.Ui.Hud.Orders.UnitOrderFeedbackUiController",
            "0 EmpireAtWar.Ui.Hud.Orders.FocusFireCounterUiController",
            "0 EmpireAtWar.Ui.Hud.Map.MiniMapUiController",
            "0 EmpireAtWar.Ui.Hud.Map.ReinforcementZoneMiniMapPresenter",
            "0 EmpireAtWar.Ui.Hud.Map.SiteStatusIconPresenter",
            "0 EmpireAtWar.Ui.Hud.Map.BaseMiniMapPresenter",
            "0 EmpireAtWar.Entities.CinematicCamera.Controller.CinematicCameraPresenter",
            "0 EmpireAtWar.Ui.Hud.Orders.WorldMarkerController",
            "0 EmpireAtWar.Ui.Hud.Orders.MarkerInputController",
            "0 EmpireAtWar.Battle.Entities.BattleMarkerLayer",
            "0 EmpireAtWar.Battle.Entities.Ships.ShipFacingSolveScheduler",
            "1000 EmpireAtWar.Platform.Audio.ShipSfxService",
            "2000 EmpireAtWar.Battle.Navigation.ShipNavigationService",
        };

        private static readonly string[] ExpectedSimulationOrderZeroTicks =
        {
            "EmpireAtWar.Battle.Vision.VisionService",
            "EmpireAtWar.Battle.Orders.UnitHighlightService",
            "EmpireAtWar.Battle.EnemyAi.TeamHostileIntelService",
            "EmpireAtWar.Battle.EnemyAi.EnemyAiScheduler",
            "EmpireAtWar.Ui.Base.Tooltip.TooltipService",
            "EmpireAtWar.Ui.Base.Tooltip.TooltipLifecyclePresenter",
            "EmpireAtWar.Battle.Orders.TacticalMarkerRegistry",
            "EmpireAtWar.Battle.Orders.PaceClusterMergeService",
            "EmpireAtWar.Battle.Orders.MarkerResolutionWatcher",
            "EmpireAtWar.Ui.Hud.UnitOverlays.HardPointOverlayPresenter",
            "EmpireAtWar.Battle.Orders.UnitHoverService",
            "EmpireAtWar.Ui.Base.Tooltip.WorldTooltipPresenter",
            "EmpireAtWar.Battle.Flow.SimulationDirector",
            "EmpireAtWar.Ui.Hud.Flow.SimulationHudUiController",
            "EmpireAtWar.Battle.Flow.BattleClock",
            "EmpireAtWar.Battle.Flow.BattleOutcomeService",
            "EmpireAtWar.Ui.Hud.PerformanceOverlay.PerformanceOverlayUiController",
            "EmpireAtWar.Ui.Menu.Settings.SettingsRouteUiController",
            "EmpireAtWar.Battle.Abilities.HarmonicBombEffects",
            "EmpireAtWar.Battle.Abilities.HarmonicBombService",
            "EmpireAtWar.Battle.Health.RepairService",
            "EmpireAtWar.Battle.Health.FieldRepairService",
            "EmpireAtWar.Battle.Abilities.GravityWellEffects",
            "EmpireAtWar.Battle.Abilities.ShipAbilityService",
            "EmpireAtWar.Ui.Hud.CoreGame.CoreGameUiController",
            "EmpireAtWar.Platform.Input.ControlGroupInput",
            "EmpireAtWar.Ui.Hud.Orders.ControlGroupUiController",
            "EmpireAtWar.Battle.Health.HardPointExplosionPool",
            "EmpireAtWar.Battle.Health.HullScorchBlastPool",
            "EmpireAtWar.Battle.Combat.MuzzleBlastPool",
            "EmpireAtWar.Core.SlowTickService",
            "EmpireAtWar.Platform.Audio.InterfaceSfxService",
            "EmpireAtWar.Battle.Combat.BoltFlightBatch",
            "EmpireAtWar.Battle.Combat.ShotPoolPrewarmer",
            "EmpireAtWar.Battle.Entities.Squadrons.SquadronOrderScheduler",
            "EmpireAtWar.Battle.Combat.IncomingMissileRegistry",
            "EmpireAtWar.Ui.Hud.UnitOverlays.HealthOverlayPresenter",
            "EmpireAtWar.Platform.Camera.CameraService",
            "EmpireAtWar.Battle.Entities.BattleMarkerLayer",
            "EmpireAtWar.Platform.Input.PointerGestures",
            "EmpireAtWar.Platform.Camera.CameraInput",
            "EmpireAtWar.Battle.Orders.SelectionInput",
            "EmpireAtWar.Battle.Map.HazardService",
            "EmpireAtWar.Battle.Vision.RadarScanService",
            "EmpireAtWar.Battle.Health.UnitWreckService",
            "EmpireAtWar.Battle.Health.UnitExplosionService",
            "EmpireAtWar.Battle.Map.ReinforcementZonesSystem",
        };

        private static readonly string[] ExpectedSimulationPostTicks =
        {
            "0 EmpireAtWar.Battle.Combat.BoltFlightBatch",
            "0 EmpireAtWar.Battle.Entities.Squadrons.FighterPoseBatch",
        };

        private static readonly string[] ExpectedSimulationLateTicks =
        {
            "-2000 EmpireAtWar.Battle.Entities.Squadrons.FighterPoseBatch",
            "-1000 EmpireAtWar.Battle.Combat.CombatAttackCoordinator",
            "0 EmpireAtWar.Ui.Hud.Orders.UnitOrderFeedbackUiController",
            "0 EmpireAtWar.Ui.Hud.Orders.FocusFireCounterUiController",
            "0 EmpireAtWar.Ui.Hud.Map.MiniMapUiController",
            "0 EmpireAtWar.Ui.Hud.Map.ReinforcementZoneMiniMapPresenter",
            "0 EmpireAtWar.Ui.Hud.Map.SiteStatusIconPresenter",
            "0 EmpireAtWar.Entities.CinematicCamera.Controller.CinematicCameraPresenter",
            "0 EmpireAtWar.Battle.Entities.BattleMarkerLayer",
            "0 EmpireAtWar.Battle.Entities.Ships.ShipFacingSolveScheduler",
            "1000 EmpireAtWar.Platform.Audio.ShipSfxService",
            "2000 EmpireAtWar.Battle.Navigation.ShipNavigationService",
        };

        private static readonly string[] ExpectedSurvivalOrderZeroTicks =
        {
            "EmpireAtWar.Battle.Abilities.SuperWeaponFireService",
            "EmpireAtWar.Battle.Map.CaptureSitesSystem",
            "EmpireAtWar.Ui.Hud.Map.CaptureSiteBuildUiController",
            "EmpireAtWar.Battle.Vision.VisionService",
            "EmpireAtWar.Ui.Hud.Map.MiniMapFogMask",
            "EmpireAtWar.Battle.Orders.UnitHighlightService",
            "EmpireAtWar.Battle.EnemyAi.TeamHostileIntelService",
            "EmpireAtWar.Battle.EnemyAi.EnemyAiScheduler",
            "EmpireAtWar.Ui.Base.Tooltip.TooltipService",
            "EmpireAtWar.Ui.Base.Tooltip.TooltipLifecyclePresenter",
            "EmpireAtWar.Battle.Orders.TacticalMarkerRegistry",
            "EmpireAtWar.Battle.Orders.PaceClusterMergeService",
            "EmpireAtWar.Battle.Orders.MarkerResolutionWatcher",
            "EmpireAtWar.Ui.Hud.UnitOverlays.HardPointOverlayPresenter",
            "EmpireAtWar.Battle.Orders.UnitHoverService",
            "EmpireAtWar.Ui.Base.Tooltip.WorldTooltipPresenter",
            "EmpireAtWar.Platform.Saves.BattleAutosave",
            "EmpireAtWar.Battle.Flow.SurvivalWaveDirector",
            "EmpireAtWar.Battle.Flow.BattleClock",
            "EmpireAtWar.Battle.Flow.BattleOutcomeService",
            "EmpireAtWar.Ui.Hud.Notifications.BattleNotificationUiController",
            "EmpireAtWar.Ui.Hud.PerformanceOverlay.PerformanceOverlayUiController",
            "EmpireAtWar.Ui.Menu.Settings.SettingsRouteUiController",
            "EmpireAtWar.Battle.Abilities.HarmonicBombEffects",
            "EmpireAtWar.Battle.Abilities.HarmonicBombService",
            "EmpireAtWar.Battle.Health.RepairService",
            "EmpireAtWar.Battle.Health.FieldRepairService",
            "EmpireAtWar.Battle.Abilities.GravityWellEffects",
            "EmpireAtWar.Battle.Abilities.ShipAbilityService",
            "EmpireAtWar.Ui.Hud.Orders.MarkerInputController",
            "EmpireAtWar.Platform.Analytics.PerformanceAnalyticsSampler",
            "EmpireAtWar.Ui.Hud.CoreGame.CoreGameUiController",
            "EmpireAtWar.Platform.Input.ControlGroupInput",
            "EmpireAtWar.Ui.Hud.Orders.ControlGroupUiController",
            "EmpireAtWar.Battle.Health.HardPointExplosionPool",
            "EmpireAtWar.Battle.Health.HullScorchBlastPool",
            "EmpireAtWar.Battle.Combat.MuzzleBlastPool",
            "EmpireAtWar.Core.SlowTickService",
            "EmpireAtWar.Platform.Audio.InterfaceSfxService",
            "EmpireAtWar.Battle.Combat.BoltFlightBatch",
            "EmpireAtWar.Battle.Combat.ShotPoolPrewarmer",
            "EmpireAtWar.Battle.Entities.Squadrons.SquadronOrderScheduler",
            "EmpireAtWar.Battle.Combat.IncomingMissileRegistry",
            "EmpireAtWar.Ui.Hud.UnitOverlays.HealthOverlayPresenter",
            "EmpireAtWar.Platform.Camera.CameraService",
            "EmpireAtWar.Battle.Entities.BattleMarkerLayer",
            "EmpireAtWar.Platform.Input.PointerGestures",
            "EmpireAtWar.Platform.Camera.CameraInput",
            "EmpireAtWar.Battle.Orders.SelectionInput",
            "EmpireAtWar.Battle.Map.HazardService",
            "EmpireAtWar.Battle.Vision.RadarScanService",
            "EmpireAtWar.Battle.Health.UnitWreckService",
            "EmpireAtWar.Battle.Health.UnitExplosionService",
            "EmpireAtWar.Battle.Map.ReinforcementZonesSystem",
        };

        private static readonly string[] ExpectedSurvivalPostTicks =
        {
            "0 EmpireAtWar.Battle.Abilities.PlayerAutoPowerService",
            "0 EmpireAtWar.Battle.Combat.BoltFlightBatch",
            "0 EmpireAtWar.Battle.Entities.Squadrons.FighterPoseBatch",
        };

        private static readonly string[] ExpectedSurvivalLateTicks =
        {
            "-2000 EmpireAtWar.Battle.Entities.Squadrons.FighterPoseBatch",
            "-1000 EmpireAtWar.Battle.Combat.CombatAttackCoordinator",
            "0 EmpireAtWar.Ui.Hud.Map.CaptureSiteMiniMapPresenter",
            "0 EmpireAtWar.Ui.Hud.Orders.UnitOrderFeedbackUiController",
            "0 EmpireAtWar.Ui.Hud.Orders.FocusFireCounterUiController",
            "0 EmpireAtWar.Ui.Hud.Map.MiniMapUiController",
            "0 EmpireAtWar.Ui.Hud.Map.ReinforcementZoneMiniMapPresenter",
            "0 EmpireAtWar.Ui.Hud.Map.SiteStatusIconPresenter",
            "0 EmpireAtWar.Ui.Hud.Map.BaseMiniMapPresenter",
            "0 EmpireAtWar.Entities.CinematicCamera.Controller.CinematicCameraPresenter",
            "0 EmpireAtWar.Ui.Hud.Orders.WorldMarkerController",
            "0 EmpireAtWar.Ui.Hud.Orders.MarkerInputController",
            "0 EmpireAtWar.Battle.Entities.BattleMarkerLayer",
            "0 EmpireAtWar.Battle.Entities.Ships.ShipFacingSolveScheduler",
            "1000 EmpireAtWar.Platform.Audio.ShipSfxService",
            "2000 EmpireAtWar.Battle.Navigation.ShipNavigationService",
        };

        private GameObject _root;
        private ProjectScope _project;
        private BattleScope _battle;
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
            BuildProject(() => SkirmishPreset.Create(TestPlayers.CreateDuel().Players, _project.GameData.PlanetType,
                MapSize.Small, _project.GameData.VictoryCondition, 1000f, true, 0).Build());
            BuildBattle(GenerateSkirmishLayout);
            AssertSnapshot(ExpectedOrderZeroTicks, ExpectedPostTicks, ExpectedLateTicks);
        }

        [Test]
        public void SurvivalScope_OrderZeroTickAndPostTickOrderMatchSnapshot()
        {
            BuildProject(() => SurvivalPreset.Create(new SurvivalSettings(FactionType.Republic, FactionType.Republic,
                FactionType.Separatist, MapSize.Small, EnemyAiDifficulty.Medium, true)).Build());
            BuildBattle((settings, mapView) =>
                new SurvivalLayoutGenerator(settings, mapView.FeatureRadii).Generate(_project.GameData.Battle));
            AssertSnapshot(ExpectedSurvivalOrderZeroTicks, ExpectedSurvivalPostTicks, ExpectedSurvivalLateTicks);
        }

        [Test]
        public void SimulationScope_OrderZeroTickAndPostTickOrderMatchSnapshot()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<FactionCatalog>(AssetDatabase.GUIDToAssetPath(
                AssetDatabase.FindAssets("t:FactionCatalog").Single()));
            var firstFleet = new[] { new SimulationFleetEntry(
                UnitTypeId.Ship(catalog.Get(FactionType.Republic).Ships.Keys.First()), 1) };
            var secondFleet = new[] { new SimulationFleetEntry(
                UnitTypeId.Ship(catalog.Get(FactionType.Separatist).Ships.Keys.First()), 1) };
            var setup = new SimulationSetup(FactionType.Republic, FactionType.Separatist, firstFleet, secondFleet,
                1000f, 30f, false);
            BuildProject(() => SimulationPreset.Create(setup).Build());
            BuildBattle((settings, mapView) => EmptyLayoutGenerator.Generate(setup, SIMULATION_SPACING, SIMULATION_SPACING));
            AssertSnapshot(ExpectedSimulationOrderZeroTicks, ExpectedSimulationPostTicks, ExpectedSimulationLateTicks);
        }

        private void AssertSnapshot(string[] expectedTicks, string[] expectedPostTicks, string[] expectedLateTicks)
        {
            OrderedLifecycleCoordinator coordinator = _battle.Container.Resolve<OrderedLifecycleCoordinator>();

            string[] orderZeroTicks = Callbacks<ITickable>(coordinator, "_tickables")
                .Where(callback => OrderOf(callback, order => order.Tick) == 0)
                .Select(callback => callback.GetType().FullName).ToArray();
            string[] postTicks = Callbacks<IPostTickable>(coordinator, "_postTickables")
                .Select(callback => $"{OrderOf(callback, order => order.PostTick)} {callback.GetType().FullName}")
                .ToArray();
            string[] lateTicks = Callbacks<ILateTickable>(coordinator, "_lateTickables")
                .Select(callback => $"{OrderOf(callback, order => order.LateTick)} {callback.GetType().FullName}")
                .ToArray();

            string actual = "Actual order-0 Tick:\n" + Format(orderZeroTicks) + "\nActual PostTick:\n" + Format(postTicks)
                + "\nActual LateTick:\n" + Format(lateTicks);
            Assert.That(orderZeroTicks, Is.EqualTo(expectedTicks), "Order-0 Tick order changed. " + actual);
            Assert.That(postTicks, Is.EqualTo(expectedPostTicks), "PostTick order changed. " + actual);
            Assert.That(lateTicks, Is.EqualTo(expectedLateTicks), "LateTick order changed. " + actual);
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

        private void BuildProject(Func<BattleDefinition> createBattle)
        {
            _project = InstantiateScope<ProjectScope>(PROJECT_PREFAB_PATH);
            using (LifetimeScope.EnqueueParent(null))
            using (LifetimeScope.Enqueue(builder =>
            {
                if (ReferenceEquals(builder.ApplicationOrigin, _project))
                    builder.RegisterInstance<ISettingsRepository>(new MemorySettings());
            })) _project.Build();
            _project.GameData.Battle = createBattle();
        }

        private MapLayout GenerateSkirmishLayout(MapGenerationSettings settings, MapLayoutView mapView) =>
            new MapLayoutGenerator(settings, mapView.FeatureRadii).Generate(
                _project.GameData.MapSize, _project.GameData.Players, new System.Random(MAP_SEED), MAP_SEED);

        // Same setup as RealEntityCompositionTests.BuildSaveBattle; the extra registrations are Initialize-only.
        private void BuildBattle(Func<MapGenerationSettings, MapLayoutView, MapLayout> generateLayout)
        {
            _root.SetActive(false);
            _battle = InstantiateScope<BattleScope>(SKIRMISH_PREFAB_PATH);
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
            MapLayout layout = generateLayout(settings, mapView);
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
                    .SetValue(project, new BattleAssetPreloader(loader, new UiBattlePreload()));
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
