using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Ui.Hud;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Composition;
using EmpireAtWar.Core;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Platform.Assets;
using EmpireAtWar.Platform.Graphics;
using EmpireAtWar.Platform.Networking;
using EmpireAtWar.Platform.Saves;
using EmpireAtWar.Platform.Settings;
using EmpireAtWar.Ui.Hud.Economy;
using EmpireAtWar.Ui.Hud.Map;
using EmpireAtWar.Ui.Hud.UnitOverlays;
using EmpireAtWar.Ui.Menu.Skirmish;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using global::VContainer;
using global::VContainer.Internal;
using global::VContainer.Unity;
using Object = UnityEngine.Object;
using ShipEntity = EmpireAtWar.Battle.Entities.Ships.Ship;
using ILifecycleInitializable = EmpireAtWar.Lifecycle.IInitializable;
using ILifecycleTickable = EmpireAtWar.Lifecycle.ITickable;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Composition")]
    public sealed class RealEntityCompositionTests
    {
        private const string PROJECT_PREFAB_PATH = "Assets/Resources/ProjectContext.prefab";
        private const string SKIRMISH_PREFAB_PATH = "Assets/Prefabs/View/LifetimeScopes/SceneContext.prefab";
        private const string BATTLE_SCENE_PATH = "Assets/Scenes/Battle/Battle.unity";
        private const int MAP_SEED = 73517;
        private const double WHOLE_STEP_BUDGET_MILLISECONDS = 600000;
        private readonly HashSet<long> _entityIds = new HashSet<long>();
        private readonly HashSet<CombatModifiers> _modifiers = new HashSet<CombatModifiers>();
        private readonly HashSet<IHealthModelObserver> _health = new HashSet<IHealthModelObserver>();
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
            _root = new GameObject(nameof(RealEntityCompositionTests));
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
                _entityIds.Clear();
                _modifiers.Clear();
                _health.Clear();
            }
        }

        [Test, Category("Capture")]
        public void SatelliteSite_ReservesOnlyItsFootprintForReinforcementStructures()
        {
            BuildSaveProject();
            MapLayout layout = BuildSaveBattle();
            var sites = _battle.Container.Resolve<CaptureSitesSystem>();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/View/CaptureSites/SatelliteCaptureSite.prefab");
            var view = Object.Instantiate(prefab, _root.transform).GetComponent<CaptureSiteComponent>();
            view.Configure(CaptureSiteKind.Satellite, PlayerId.None);
            view.ConfigureSettings(_battle.Container.Resolve<CaptureSiteData>().GetSettings(view.Kind));
            sites.UpdateState(new BattleMap(layout, null, new[] { view }, null, null));

            float padRadius = _battle.Container.Resolve<MapGenerationSettings>().SatelliteFootprintRadius;
            float facilityRadius = _battle.Container.Resolve<IStructureSpawnClearance>().Radius;
            var exclusion = _battle.Container.Resolve<IBattleAreaService>().Get(BattleAreaLayer.StructureExclusion)
                .Single(circle => circle.Transform == view.transform);
            Vector3 touching = view.Center + Vector3.right * (padRadius + facilityRadius);
            Vector3 clear = touching + Vector3.right;
            Assert.That(sites.SitePresenters.Single().Contains(clear), Is.True);
            Assert.That(exclusion.Contains(touching - Vector3.right, facilityRadius), Is.True);
            Assert.That(exclusion.Contains(clear, facilityRadius), Is.False);
        }

        [Test, Category("Capture")]
        public void DockSite_TakesNoFacility_AndReservesOnlyItsHull()
        {
            BuildSaveProject();
            MapLayout layout = BuildSaveBattle();
            var sites = _battle.Container.Resolve<CaptureSitesSystem>();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/View/CaptureSites/MerchantDockCaptureSite.prefab");
            var view = Object.Instantiate(prefab, _root.transform).GetComponent<CaptureSiteComponent>();
            view.Configure(CaptureSiteKind.Dock, TestPlayers.Human);
            view.ConfigureSettings(_battle.Container.Resolve<CaptureSiteData>().GetSettings(view.Kind));
            sites.UpdateState(new BattleMap(layout, null, new[] { view }, null, null));

            CaptureSite dock = sites.SitePresenters.Single();
            Assert.That(dock.FacilityType, Is.EqualTo(SiteFacilityType.None));
            foreach (SiteFacilityType type in System.Enum.GetValues(typeof(SiteFacilityType)))
                Assert.That(sites.TryStartConstruction(0, TestPlayers.Human, type), Is.False, type.ToString());

            var areas = _battle.Container.Resolve<IBattleAreaService>();
            foreach (BattleAreaLayer layer in new[] { BattleAreaLayer.StructureExclusion, BattleAreaLayer.OrderSnap })
            {
                var area = areas.Get(layer).Single(circle => circle.Transform == view.transform);
                Vector3 hullEdge = view.Center + Vector3.right * view.HullRadius;
                Assert.That(area.Contains(hullEdge - Vector3.right, 0f), Is.True, layer.ToString());
                Assert.That(area.Contains(hullEdge + Vector3.right, 0f), Is.False, layer.ToString());
            }
            Assert.That(dock.Contains(view.Center + Vector3.right * (view.HullRadius + 1f)), Is.True,
                "Ships capture from outside the hull.");
        }

        [Test]
        public void SurvivalComposition_BuildsHostAllyAndWaveScopes()
        {
            _project = InstantiateScope<ProjectScope>(PROJECT_PREFAB_PATH);
            _battle = InstantiateScope<BattleScope>(SKIRMISH_PREFAB_PATH);
            _battle.parentReference.Object = _project;
            _root.SetActive(true);
            using (LifetimeScope.EnqueueParent(null))
            using (LifetimeScope.Enqueue(builder =>
            {
                if (ReferenceEquals(builder.ApplicationOrigin, _project))
                    builder.RegisterInstance<ISettingsRepository>(new MemorySettings());
            })) _project.Build();
            _project.Session.Battle = SurvivalPreset.Create(new SurvivalSettings(TestFactions.REPUBLIC,
                TestFactions.REPUBLIC, TestFactions.SEPARATIST, MapSize.Small,
                EnemyAiDifficulty.Medium, true), TestPlanets.CORUSCANT).Build();
            var authored = new SerializedObject(_battle);
            authored.FindProperty("reinforcementZoneData").objectReferenceValue = AssetDatabase.GetDependencies(BATTLE_SCENE_PATH)
                .Select(AssetDatabase.LoadAssetAtPath<ReinforcementZoneData>).Single(data => data != null);
            authored.ApplyModifiedPropertiesWithoutUndo();
            var settings = (MapGenerationSettings)authored.FindProperty("settings").objectReferenceValue;
            var mapView = (BattleMapBuilder)authored.FindProperty("mapLayoutView").objectReferenceValue;
            typeof(BattleMapBuilder).GetField("_siteData", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(mapView,
                AssetDatabase.LoadAssetAtPath<CaptureSiteData>(
                    "Assets/Settings/Data/Models/CaptureSites/CaptureSiteData.asset"));
            var layout = new SurvivalLayoutGenerator(settings, mapView.FeatureRadii).Generate(_project.Session.Battle);
            using (LifetimeScope.Enqueue(builder =>
            {
                if (!ReferenceEquals(builder.ApplicationOrigin, _battle)) return;
                builder.Register<MapSetup>(Lifetime.Singleton).AsImplementedInterfaces().WithParameter(layout);
                builder.RegisterInstance<IBattleStartupSequence>(new CompletedStartup());
            })) _battle.Build();
            var players = _battle.GetComponentsInChildren<AssetLifetimeScope>(true)
                .Where(scope => scope is HumanPlayerScope || scope is AiPlayerScope).ToArray();
            Assert.That(players.Length, Is.EqualTo(3));
            Assert.That(_battle.Container.Resolve<BattleSaveService>(), Is.Not.Null);
            var human = players.Single(scope => scope.Container.Resolve<PlayerSlot>().Id == new PlayerId(0));
            var ally = players.Single(scope => scope.Container.Resolve<PlayerSlot>().Id == new PlayerId(1));
            var wave = players.Single(scope => scope.Container.Resolve<PlayerSlot>().Id == new PlayerId(2));
            Assert.That(human.Container.Resolve<ProductionModel>().CurrentLevel, Is.EqualTo(5));
            Assert.That(human.Container.Resolve<ProductionService>().StationIncomeSource.Income, Is.EqualTo(StationIncome.Get(5,
                human.Container.Resolve<FactionResearchModel>().StationIncomeMultiplier, false)));
            Assert.That(ally.Container.Resolve<EnemyFactionModel>().CurrentLevel, Is.EqualTo(5));
            Assert.That(ally.Container.Resolve<IProductionAccess>().ProductionHost, Is.EqualTo(new PlayerId(0)));
            Assert.That(wave.Container.TryGetRegistration(typeof(FactionResearchModel), out _), Is.False);
            Assert.That(wave.Container.TryGetRegistration(typeof(EconomyModel), out _), Is.False);
            Assert.That(_battle.Container.Resolve<IBattleOutcomeRule>(), Is.TypeOf<SurvivalOutcomeRule>());
        }

        [Test, Category("BattleInput")]
        public void TacticalMarkers_ResolveWithCaptureSitesAndRouteCommandsAfterLifecycleInitialization()
        {
            BuildSaveProject();
            BuildSaveBattle();
            var registry = _battle.Container.Resolve<TacticalMarkerRegistry>();
            var handlers = _battle.Container.Resolve<PlayerCommandHandlers>();
            var sink = _battle.Container.Resolve<IPlayerCommandSink>();
            Assert.That(_battle.Container.Resolve<ICaptureSiteDirectory>(), Is.TypeOf<CaptureSitesSystem>());
            Assert.That(handlers.TacticalMarkers, Is.SameAs(registry));

            sink.Submit(new PlaceMarkerCommand(
                _battle.Container.Resolve<ILocalPlayer>().Id,
                TacticalMarkerType.Look, Vector3.zero));

            Assert.That(registry.Markers.Count, Is.EqualTo(1));
            registry.Dispose();
            Assert.Throws<InvalidOperationException>(() => { var handler = handlers.TacticalMarkers; });
        }

        [Test]
        public void ProjectContainer_NeverStartsRealSteam()
        {
            BuildSaveProject();

            SteamPlatform steam = _project.Container.Resolve<OnlineMatchService>().Steam;
            Assert.That(steam.IsInitialized, Is.False, "Composition tests must not start the real Steam client.");
            Assert.That(steam.Status, Does.Contain("disabled"));
        }

        [Test]
        public void PlayerBootstrap_SecondPlayerBuildFailureRollsBackBothRootsAndFactoryLookup()
        {
            BuildSaveProject();
            var failure = new InvalidOperationException("Forced player build failure");
            using (LifetimeScope.Enqueue(builder =>
            {
                if (!(builder.ApplicationOrigin is AiPlayerScope)) return;
                HumanPlayerScope human = _battle.GetComponentsInChildren<HumanPlayerScope>(true).Single();
                Assert.That(human.gameObject.activeSelf, Is.True);
                throw failure;
            }))
                Assert.That(Assert.Throws<InvalidOperationException>(() => BuildSaveBattle()), Is.SameAs(failure));

            Assert.That(_battle.GetComponentsInChildren<HumanPlayerScope>(true), Is.Empty);
            Assert.That(_battle.GetComponentsInChildren<AiPlayerScope>(true), Is.Empty);
            PlayerFactoryLookup lookup = _battle.Container.Resolve<PlayerFactoryLookup>();
            foreach (BattlePlayer player in _project.Session.Battle.Players)
                Assert.Throws<KeyNotFoundException>(() => lookup.Spawn(player.Slot.Id, default, Vector3.zero));
        }

        [Test, Category("EnemyAi")]
        public void AiPlayer_ResolvesBattleCombatProfilesAndForceComposition()
        {
            BuildSaveProject();
            BuildSaveBattle();
            AiPlayerScope ai = _battle.GetComponentsInChildren<AiPlayerScope>(true).Single();
            Assert.That(ai.Container.Resolve<UnitCombatProfileCatalog>(),
                Is.SameAs(_battle.Container.Resolve<UnitCombatProfileCatalog>()));
            Assert.That(ai.Container.Resolve<ForceCompositionBuilder>(),
                Is.SameAs(_battle.Container.Resolve<ForceCompositionBuilder>()));
            Assert.That(ai.Container.Resolve<AiWorldSnapshot>(),
                Is.SameAs(_battle.Container.Resolve<AiWorldSnapshot>()));
            Assert.That(ai.Container.Resolve<EnemyAiScheduler>(),
                Is.SameAs(_battle.Container.Resolve<EnemyAiScheduler>()));
            Assert.That(ai.Container.Resolve<EnemyUnitCommander>(), Is.Not.Null);
            Assert.That(ai.Container.Resolve<EnemySquadronCommander>(), Is.Not.Null);
            Assert.That(ai.Container.Resolve<EnemyStrategicContextBuilder>(), Is.Not.Null);
        }

        // Ship and squadron markers register from child scopes; a per-scope layer hides them from selection.
        [Test]
        public void ChildScope_ResolvesBattleWideMarkerLayerAndOverlayViews()
        {
            BuildSaveProject();
            BuildSaveBattle();
            AiPlayerScope ai = _battle.GetComponentsInChildren<AiPlayerScope>(true).Single();
            Assert.That(ai.Container.Resolve<IBattleMarkerLayer>(),
                Is.SameAs(_battle.Container.Resolve<IBattleMarkerLayer>()));
            Assert.That(ai.Container.Resolve<IHealthOverlayView>(),
                Is.SameAs(_battle.Container.Resolve<IHealthOverlayView>()));
            Assert.That(ai.Container.Resolve<IMarqueeSelectionView>(),
                Is.SameAs(_battle.Container.Resolve<IMarqueeSelectionView>()));
        }

        [TestCase(true)]
        [TestCase(false)]
        [Category("EnemyAi")]
        public void AiPlayer_RejectsSecondStationInOpeningAndAfterProductionLoss(bool legacyBackup)
        {
            BuildSaveProject();
            MapLayout layout;
            using (LifetimeScope.Enqueue(builder =>
            {
                if (!ReferenceEquals(builder.ApplicationOrigin, _battle)) return;
                var effects = new StationDeathEffectsStub();
                builder.RegisterInstance<IUnitExplosionService>(effects);
                builder.RegisterInstance<IUnitWreckService>(effects);
            })) layout = BuildSaveBattle();
            AiPlayerScope ai = _battle.GetComponentsInChildren<AiPlayerScope>(true).Single();
            PlayerSlot owner = ai.Container.Resolve<PlayerSlot>();
            var stations = _battle.Container.Resolve<IStationRegistry>();
            var production = ai.Container.Resolve<EnemyProductionService>();
            var levels = ai.Container.Resolve<StationLevelData>();
            var request = new SecondStationUnitRequest(levels.GetSecondStationFactionData(owner.Faction));
            Vector3 home = layout.GetStationPosition(owner.Id);
            ai.Container.Resolve<SpaceStationFactory>().Create(owner.Id, owner.Faction, home);
            ai.Container.Resolve<EconomyModel>().Restore(100000f, 0f);
            _battle.Container.Resolve<IVisionService>().Register(owner.Id, _root.transform, 100000f);

            Assert.That(stations.TryGetLivingStation(owner.Id, out IEntity primary), Is.True);
            Assert.That(primary.TryGetFacade(out IUnitExplosionFacade _), Is.True,
                "Orbital hits play the station's own explosion.");
            production.Purchase(request);
            Assert.That(production.PendingBuilds, Is.Empty);
            Assert.That(production.CanQueue(request.Id, request.FactionData.MaxCount), Is.False);
            if (legacyBackup)
            {
                Vector3 backupPosition = home + Vector3.right * 200f;
                ai.Container.Resolve<SpaceStationFactory>().CreateSecond(owner.Id, owner.Faction, backupPosition);
                IEntity backup = _battle.Container.Resolve<IEntityLocator>().Entities.Single(entity =>
                    entity.Owner == owner.Id && entity.TryGetFacade(out ISecondStationFacade _));
                production.Purchase(new SecondStationLevelUnitRequest(levels.GetSecondStationLevelFactionData(1), 1));
                Assert.That(production.PendingBuilds, Is.Empty);
                KillStation(backup);
            }
            KillStation(primary);

            var recovery = ai.Container.Resolve<EnemyRecoveryAnchor>();
            recovery.Update(Vector3.zero, 1f, false, false, BattleClock.CurrentElapsed, (_, _) => true);
            Assert.That(recovery.IsActive, Is.False);
            var strategy = ai.Container.Resolve<EnemyProductionStrategy>();
            strategy.Start();
            strategy.Tick(0f);
            _battle.Container.Resolve<EnemyAiScheduler>().Step(0f);
            production.Purchase(request);
            Assert.That(production.PendingBuilds, Is.Empty);
            Assert.That(production.CanQueue(request.Id, request.FactionData.MaxCount), Is.False);
            Assert.That(stations.TryGetLivingStation(owner.Id, out _), Is.False);
        }

        private static void KillStation(IEntity station)
        {
            // Station release schedules Unity's runtime-only Destroy call.
            LogAssert.Expect(LogType.Error, new Regex("Destroy may not be called from edit mode"));
            Transform view = station.GetFacade<IEntityTransformFacade>().Transform;
            view.parent.GetComponent<EntityScope>().Container.Resolve<HealthModel>().Kill();
        }

        private sealed class StationDeathEffectsStub : IUnitExplosionService, IUnitWreckService
        {
            public void Spawn(IReadOnlyList<Renderer> hullRenderers, UnitExplosionKind kind, float coverageScale,
                PlayerId? soundOwner, bool bigSound) { }

            public void Spawn(UnitWreckData data, Transform unit, uint renderUserValue, float delay) { }
        }

        [Test]
        public void SquadronPrewarm_BuildsTheStationSquadronsFirstAndStowsEverySquadron()
        {
            BuildSaveProject();
            BuildSaveBattle();
            HumanPlayerScope player = _battle.GetComponentsInChildren<HumanPlayerScope>(true).Single();
            PlayerSlot owner = player.Container.Resolve<PlayerSlot>();
            SquadronPool pool = player.Container.Resolve<SquadronPool>();
            Assert.That(_battle.Container.Resolve<IPlayerRegistry>().GetSquadronPrewarmer(owner.Id), Is.SameAs(pool));
            Assert.That(player.GetComponentsInChildren<Squadron>(true), Is.Empty);
            var stationBay = player.Container.Resolve<IAssetService>()
                .Load<SpaceStationData>(nameof(SpaceStationData)).GetHangarBay(owner.Faction);

            pool.PrewarmStationAsync(WholeStep(), CancellationToken.None).GetAwaiter().GetResult();
            Squadron[] station = player.GetComponentsInChildren<Squadron>(true);
            Assert.That(station.Length, Is.GreaterThan(0).And.LessThanOrEqualTo(stationBay.MaxActive));
            foreach (Squadron squadron in station)
                Assert.That(PrewarmedTypeOf(squadron), Is.EqualTo(stationBay.SquadronType));

            pool.PrewarmFleetAsync(WholeStep(), CancellationToken.None).GetAwaiter().GetResult();
            Squadron[] all = player.GetComponentsInChildren<Squadron>(true);
            Assert.That(all.Length, Is.GreaterThan(station.Length));
            foreach (Squadron squadron in all)
            {
                EntityScope scope = squadron.transform.parent.GetComponent<EntityScope>();
                Assert.That(scope.gameObject.activeSelf, Is.False);
                Assert.That(scope.Container.Resolve<LifecycleTickGate>().IsTicking, Is.False);
            }

            Assert.That(_battle.Container.Resolve<IEntityLocator>().Entities, Is.Empty);

            pool.PrewarmFleetAsync(WholeStep(), CancellationToken.None).GetAwaiter().GetResult();
            Assert.That(player.GetComponentsInChildren<Squadron>(true).Length, Is.EqualTo(all.Length),
                "A second fleet step must build nothing.");
        }

        [Test, Category("Squadrons")]
        public void SquadronPrewarm_LeavesTheFalconAvailableForPurchase()
        {
            var setup = new SkirmishModel(TestStartingMoney.Default, TestGameDefaults.Load());
            setup.SelectSlotFaction(0, TestFactions.REBELLION);
            BuildSaveProject(setup.CreateBattle());
            BuildSaveBattle();
            HumanPlayerScope player = _battle.GetComponentsInChildren<HumanPlayerScope>(true).Single();
            var pool = player.Container.Resolve<SquadronPool>();
            PrewarmWholePool(pool);
            foreach (Squadron squadron in player.GetComponentsInChildren<Squadron>(true))
                Assert.That(PrewarmedTypeOf(squadron), Is.Not.EqualTo(TestUnits.HAN_SOLO_MILLENNIUM_FALCON));

            var model = player.Container.Resolve<ProductionModel>();
            Assert.That(model.IsUniqueReserved(UnitTypeId.Squadron(TestUnits.HAN_SOLO_MILLENNIUM_FALCON)), Is.False);
        }

        [Test]
        public void SquadronPrewarm_CancellationStopsCreationAndKeepsBuiltSquadronsReusable()
        {
            BuildSaveProject();
            BuildSaveBattle();
            HumanPlayerScope player = _battle.GetComponentsInChildren<HumanPlayerScope>(true).Single();
            PlayerSlot owner = player.Container.Resolve<PlayerSlot>();
            SquadronPool pool = player.Container.Resolve<SquadronPool>();
            using (var cancellation = new CancellationTokenSource())
            {
                pool.PrewarmStationAsync(WholeStep(), cancellation.Token).GetAwaiter().GetResult();
                Squadron[] built = player.GetComponentsInChildren<Squadron>(true);
                Assert.That(built, Is.Not.Empty);
                // The station step builds one type: the station's hangar bay.
                SquadronType type = PrewarmedTypeOf(built[0]);
                cancellation.Cancel();
                Assert.Throws<OperationCanceledException>(
                    () => pool.PrewarmFleetAsync(WholeStep(), cancellation.Token).GetAwaiter().GetResult());
                Assert.That(player.GetComponentsInChildren<Squadron>(true).Length, Is.EqualTo(built.Length));
                for (int index = 0; index < built.Length; index++)
                {
                    Squadron reused = pool.Spawn(owner.Id, type, new Vector3(10f, 0f, 20f), Quaternion.identity);
                    Assert.That(built, Contains.Item(reused));
                }

                Squadron fallback = pool.Spawn(owner.Id, type, Vector3.zero, Quaternion.identity);
                Assert.That(built, Has.No.Member(fallback));
                Assert.That(player.GetComponentsInChildren<Squadron>(true).Length, Is.EqualTo(built.Length + 1));
            }
        }

        [Test]
        public void SquadronPrewarm_CancelledBeforeStartBuildsNothing()
        {
            BuildSaveProject();
            BuildSaveBattle();
            HumanPlayerScope player = _battle.GetComponentsInChildren<HumanPlayerScope>(true).Single();
            SquadronPool pool = player.Container.Resolve<SquadronPool>();
            using (var cancellation = new CancellationTokenSource())
            {
                cancellation.Cancel();
                Assert.Throws<OperationCanceledException>(
                    () => pool.PrewarmStationAsync(new FrameBudget(0), cancellation.Token).GetAwaiter().GetResult());
                Assert.Throws<OperationCanceledException>(
                    () => pool.PrewarmFleetAsync(new FrameBudget(0), cancellation.Token).GetAwaiter().GetResult());
                Assert.That(player.GetComponentsInChildren<Squadron>(true), Is.Empty);
            }
        }

        // A simulation restart or an AI takeover closes a player's pool in the middle of a prewarm step. Edit Mode has
        // no frames to wait for, so the pool closes while its first squadron is being built.
        [Test, Category("Squadrons")]
        public void SquadronPrewarm_PoolDisposedDuringAStepEndsItQuietlyAndLeavesOtherPoolsFilling()
        {
            BuildSaveProject();
            BuildSaveBattle();
            HumanPlayerScope closing = _battle.GetComponentsInChildren<HumanPlayerScope>(true).Single();
            AiPlayerScope other = _battle.GetComponentsInChildren<AiPlayerScope>(true).Single();
            SquadronPool pool = closing.Container.Resolve<SquadronPool>();
            FrameBudget budget = WholeStep();

            using (LifetimeScope.Enqueue(builder =>
            {
                if (builder.ApplicationOrigin is EntityScope) pool.LateDispose();
            }))
                pool.PrewarmFleetAsync(budget, CancellationToken.None).GetAwaiter().GetResult();
            pool.PrewarmStationAsync(budget, CancellationToken.None).GetAwaiter().GetResult();
            other.Container.Resolve<SquadronPool>().PrewarmFleetAsync(budget, CancellationToken.None)
                .GetAwaiter().GetResult();

            Assert.That(closing.GetComponentsInChildren<Squadron>(true), Has.Length.EqualTo(1),
                "Only the squadron in progress is finished.");
            Assert.That(other.GetComponentsInChildren<Squadron>(true), Has.Length.GreaterThan(1));
        }

        [Test]
        public void ProjectScope_ClosedDuringALoad_ReturnsTheGamesFramePacing()
        {
            BuildSaveProject();
            int vSyncCount = QualitySettings.vSyncCount;
            int frameRate = Application.targetFrameRate;
            _project.Container.Resolve<ILoadingFramePacing>().BeginLoading();
            Assert.That((QualitySettings.vSyncCount, Application.targetFrameRate), Is.Not.EqualTo((vSyncCount, frameRate)));

            _project.DisposeCore();

            Assert.That((QualitySettings.vSyncCount, Application.targetFrameRate), Is.EqualTo((vSyncCount, frameRate)));
        }

        [Test, Category("Squadrons")]
        public void SquadronPrewarm_AfterRestore_AllocatesIdsPastRestoredEntitiesAndRespawnsWithoutCollision()
        {
            BuildSaveProject();
            BuildSaveBattle();
            HumanPlayerScope player = _battle.GetComponentsInChildren<HumanPlayerScope>(true).Single();
            player.Container.Resolve<SpaceStationFactory>().Create(player.Container.Resolve<PlayerSlot>().Id,
                TestFactions.REPUBLIC, Vector3.zero);
            _battle.Container.Resolve<SkirmishStateModel>().SetState(BattleState.Running);
            BattleSave saved = BattleSave.FromJson(
                _battle.Container.Resolve<BattleSaveService>().Capture(BattleSaveSlot.Quicksave).ToJson());
            long restoredId = saved.Structures.Single().Id;
            DisposeRoot(_battle);
            BuildSaveBattle();
            player = _battle.GetComponentsInChildren<HumanPlayerScope>(true).Single();
            PlayerSlot owner = player.Container.Resolve<PlayerSlot>();
            SquadronPool pool = player.Container.Resolve<SquadronPool>();
            IEntityLocator locator = _battle.Container.Resolve<IEntityLocator>();

            _battle.Container.Resolve<BattleRestorer>().Restore(saved);
            Assert.That(locator.Entities.Select(entity => entity.Id), Contains.Item(restoredId));

            PrewarmWholePool(pool);
            var prewarmed = new List<(Squadron Squadron, SquadronType Type)>();
            foreach (Squadron squadron in player.GetComponentsInChildren<Squadron>(true))
            {
                Assert.That(squadron.EntityId, Is.GreaterThan(restoredId));
                prewarmed.Add((squadron, PrewarmedTypeOf(squadron)));
            }

            Assert.That(prewarmed, Is.Not.Empty);
            foreach ((Squadron squadron, SquadronType type) in prewarmed)
            {
                Squadron spawned = pool.Spawn(owner.Id, type, Vector3.zero, Quaternion.identity);
                Assert.That(spawned.EntityId, Is.GreaterThan(restoredId));
                Assert.That(locator.GetEntity(spawned.EntityId), Is.Not.Null);
            }
        }

        // A budget no step spends: the whole step runs in the calling frame.
        private static FrameBudget WholeStep() => new FrameBudget(WHOLE_STEP_BUDGET_MILLISECONDS);

        private static void PrewarmWholePool(SquadronPool pool)
        {
            pool.PrewarmStationAsync(WholeStep(), CancellationToken.None).GetAwaiter().GetResult();
            pool.PrewarmFleetAsync(WholeStep(), CancellationToken.None).GetAwaiter().GetResult();
        }

        private static SquadronType PrewarmedTypeOf(Squadron squadron) =>
            squadron.transform.parent.GetComponent<EntityScope>().Container.Resolve<SquadronType>();

        [Test]
        public void PlayerAutoPower_RuntimeOnlyMonitorsOwnedShipsAndUsesNormalLifecycle()
        {
            using AutoPowerRuntime runtime = CreateAutoPowerRuntime();
            Assert.That(runtime.Caster.GetFacade<IHangarFacade>().TryLaunchImmediately(), Is.True);
            IEntity squadron = runtime.Entities.Entities.Single(entity =>
                entity.Id != runtime.Caster.Id && entity.Id != runtime.Enemy.Id);
            Assert.That(squadron.TryGetFacade(out IShipAutoPowerFacade _), Is.False);

            runtime.TickAt(1f);
            var casters = (List<IEntity>)typeof(PlayerAutoPowerService)
                .GetField("_casters", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(runtime.Service);
            Assert.That(casters, Is.EqualTo(new[] { runtime.Caster }),
                "Enemy ships and owned squadrons must not enter the player caster batch.");
            Assert.That(runtime.Weapon.State, Is.EqualTo(ShipAbilityState.Ready));
            runtime.TickAt(1.5f);
            Assert.That(runtime.Weapon.State, Is.EqualTo(ShipAbilityState.Active));
            Assert.That(runtime.Weapon.TimeLeft, Is.EqualTo(runtime.Weapon.Definition.Duration));
            Assert.That(runtime.Shields.State, Is.EqualTo(ShipAbilityState.Ready));

            runtime.Abilities.Advance(runtime.Weapon.Definition.Duration);
            Assert.That(runtime.Weapon.State, Is.EqualTo(ShipAbilityState.Recovering));
            Assert.That(runtime.Weapon.TimeLeft, Is.EqualTo(runtime.Weapon.Definition.RecoveryDelay));
            runtime.Abilities.Advance(runtime.Weapon.Definition.RecoveryDelay);
            Assert.That(runtime.Weapon.State, Is.EqualTo(ShipAbilityState.Ready));
        }

        [Test]
        public void PlayerAutoPower_SingleSelectionDoesNotPause()
        {
            using AutoPowerRuntime runtime = CreateAutoPowerRuntime();
            runtime.Select(runtime.Caster);
            runtime.TickAt(1f);
            runtime.TickAt(1.5f);
            Assert.That(runtime.Weapon.State, Is.EqualTo(ShipAbilityState.Active),
                "A ship selected alone keeps automatic power abilities.");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void PlayerAutoPower_GlobalAndShipOffBlockNewStartsAndKeepRunningEffects(bool global)
        {
            using AutoPowerRuntime runtime = CreateAutoPowerRuntime();
            if (global) runtime.Settings.Saved.Gameplay.AutoPowerAbilities = false;
            else runtime.Automation.SetEnabled(false);
            runtime.TickAt(1f);
            runtime.TickAt(1.5f);
            Assert.That(runtime.Weapon.State, Is.EqualTo(ShipAbilityState.Ready));
            Assert.That(runtime.Automation.Enabled, Is.EqualTo(global),
                "Global settings must not overwrite the per-ship preference.");

            runtime.Settings.Saved.Gameplay.AutoPowerAbilities = true;
            runtime.Automation.SetEnabled(true);
            runtime.TickAt(2f);
            runtime.TickAt(2.5f);
            Assert.That(runtime.Weapon.State, Is.EqualTo(ShipAbilityState.Active));
            if (global) runtime.Settings.Saved.Gameplay.AutoPowerAbilities = false;
            else runtime.Automation.SetEnabled(false);
            runtime.TickAt(3f);
            Assert.That(runtime.Weapon.State, Is.EqualTo(ShipAbilityState.Active));
        }

        [Test]
        public void PlayerAutoPower_ManualCancellationRetainsManualDelay()
        {
            using AutoPowerRuntime runtime = CreateAutoPowerRuntime();
            runtime.TickAt(1f);
            runtime.Abilities.Press(new[] { runtime.Caster }, runtime.Shields.Id);
            Assert.That(runtime.Shields.State, Is.EqualTo(ShipAbilityState.Active));
            // A second press is still a manual action, but owners may end only toggles; the boost runs its full time.
            runtime.Abilities.Press(new[] { runtime.Caster }, runtime.Shields.Id);
            Assert.That(runtime.Shields.State, Is.EqualTo(ShipAbilityState.Active));
            Assert.That(runtime.Shields.TimeLeft, Is.EqualTo(runtime.Shields.Definition.Duration));

            runtime.TickAt(1.5f);
            runtime.TickAt(2f);
            runtime.TickAt(2.5f);
            Assert.That(runtime.Weapon.State, Is.EqualTo(ShipAbilityState.Ready));
            runtime.TickAt(3.5f);
            Assert.That(runtime.Weapon.State, Is.EqualTo(ShipAbilityState.Ready),
                "The manual delay must be followed by two completed confirmations.");
            runtime.TickAt(4f);
            Assert.That(runtime.Weapon.State, Is.EqualTo(ShipAbilityState.Active));
        }

        [Test]
        public void PlayerAutoPower_WeaponsStackOnShieldBoostAndChosenCooldownIsNotRestarted()
        {
            using AutoPowerRuntime runtime = CreateAutoPowerRuntime();
            Assert.That(runtime.Abilities.TryActivate(runtime.Caster.GetFacade<IAbilityCasterFacade>(),
                runtime.Shields.Id, null), Is.True);
            runtime.TickAt(1f);
            runtime.TickAt(1.5f);
            Assert.That(runtime.Weapon.State, Is.EqualTo(ShipAbilityState.Active),
                "Weapons must stack on an active shield boost.");
            Assert.That(runtime.Shields.State, Is.EqualTo(ShipAbilityState.Active));
            runtime.Abilities.Advance(runtime.Shields.Definition.Duration);
            runtime.Abilities.Restore(runtime.Weapon, ShipAbilityState.Recovering, 80f);
            runtime.Abilities.Restore(runtime.Shields, ShipAbilityState.Ready, 0f);
            runtime.TickAt(2f);
            runtime.TickAt(2.5f);
            Assert.That(runtime.Weapon.State, Is.EqualTo(ShipAbilityState.Recovering));
            Assert.That(runtime.Weapon.TimeLeft, Is.EqualTo(80f));
            Assert.That(runtime.Shields.State, Is.EqualTo(ShipAbilityState.Ready),
                "An unavailable preferred power must not fall through to another ability.");
        }

        [Test]
        public void PlayerAutoPower_ShieldBoostStartsWhileAnotherAbilityRuns()
        {
            using AutoPowerRuntime runtime = CreateAutoPowerRuntime();
            Assert.That(runtime.Abilities.TryActivate(runtime.Caster.GetFacade<IAbilityCasterFacade>(),
                runtime.Weapon.Id, null), Is.True);
            float lowShields = runtime.Catalog.AutoPower.ShieldBoostBelow * 0.5f;
            runtime.Health.Restore(1f, lowShields, runtime.Health.HardPointModels.Select(_ => 1f).ToArray());
            Assert.That(runtime.Automation.CanRegenerateShields, Is.True, "The fixture must leave shields able to regenerate.");

            runtime.TickAt(1f);
            Assert.That(runtime.Shields.State, Is.EqualTo(ShipAbilityState.Active),
                "Drained shields with a hostile warship near must boost even while weapons power runs.");
            Assert.That(runtime.Weapon.State, Is.EqualTo(ShipAbilityState.Active),
                "The shield boost must not end the running ability.");
        }

        [TestCase(TestUnits.RESURGENT)]
        [TestCase(TestUnits.ISDII)]
        public void PlayerAutoPower_MainBatteriesUsesNormalLifecycle(ShipType shipType)
        {
            using AutoPowerRuntime runtime = CreateAutoPowerRuntime(shipType);
            ShipAbilitySlot batteries = runtime.Caster.GetFacade<IAbilityCasterFacade>().Slots.Single(slot =>
                slot.Id == TestAbilities.POWER_TO_MAIN_BATTERIES);
            Assert.That(runtime.Automation.Eligible, Is.True);

            runtime.TickAt(1f);
            Assert.That(batteries.State, Is.EqualTo(ShipAbilityState.Ready));
            runtime.TickAt(1.5f);
            Assert.That(batteries.State, Is.EqualTo(ShipAbilityState.Active));
            Assert.That(batteries.TimeLeft, Is.EqualTo(batteries.Definition.Duration));
            Assert.That(runtime.Caster.GetFacade<IAbilityCasterFacade>().Slots.Single(slot =>
                slot.Id == TestAbilities.TRACTOR_BEAM).State, Is.EqualTo(ShipAbilityState.Ready));

            runtime.Abilities.Advance(batteries.Definition.Duration);
            Assert.That(batteries.State, Is.EqualTo(ShipAbilityState.Recovering));
            Assert.That(batteries.TimeLeft, Is.EqualTo(batteries.Definition.RecoveryDelay));
            runtime.Abilities.Advance(batteries.Definition.RecoveryDelay);
            Assert.That(batteries.State, Is.EqualTo(ShipAbilityState.Ready));
        }

        private AutoPowerRuntime CreateAutoPowerRuntime(ShipType shipType = TestUnits.ACCLAMATOR)
        {
            BuildSaveProject();
            MapLayout layout = BuildSaveBattle();
            HumanPlayerScope human = _battle.GetComponentsInChildren<HumanPlayerScope>(true).Single();
            AiPlayerScope enemy = _battle.GetComponentsInChildren<AiPlayerScope>(true).Single();
            PlayerSlot humanSlot = human.Container.Resolve<PlayerSlot>();
            PlayerSlot enemySlot = enemy.Container.Resolve<PlayerSlot>();
            Vector3 origin = layout.GetStationPosition(humanSlot.Id);
            ShipEntity ship = ShipView(human.Container.Resolve<ShipFactory>().Create(humanSlot.Id, shipType, origin));
            ShipEntity hostile = ShipView(enemy.Container.Resolve<ShipFactory>().Create(enemySlot.Id, TestUnits.PROVIDENCE,
                origin + Vector3.forward * 100f));
            // Skip hyperspace transit so the real weapon mounts and candidates are within engagement range.
            ship.transform.position = origin;
            hostile.transform.position = origin + Vector3.forward * 100f;
            IEntityLocator entities = _battle.Container.Resolve<IEntityLocator>();
            IEntity caster = entities.GetEntity(ship.EntityId);
            ILocalPlayer local = _battle.Container.Resolve<ILocalPlayer>();
            ISettingsService settings = _project.Container.Resolve<ISettingsService>();
            settings.Saved.Gameplay.AutoPowerAbilities = true;
            var catalog = _battle.Container.Resolve<ShipAbilityCatalog>();
            var profiles = _battle.Container.Resolve<UnitCombatProfileCatalog>();
            var combat = new AutoPowerCombatSnapshot(entities, _battle.Container.Resolve<IPlayerRoster>(),
                new ShipAbilityService(null, _battle.Container.Resolve<IPlayerRoster>(),
                    _battle.Container.Resolve<IVisionService>()),
                profiles, new ForceCompositionBuilder(entities, profiles, _battle.Container.Resolve<AiWorldSnapshot>()), catalog,
                _battle.Container.Resolve<BattleClock>());
            combat.Capture();
            Assert.That(combat.Decide(caster.GetFacade<IAbilityCasterFacade>(), caster.GetFacade<IShipAutoPowerFacade>(),
                AutoPowerShieldLoss.None), Is.EqualTo(AutoPowerRole.Weapons), "The fixture must establish a useful engagement.");
            var selection = new SelectionService(null, null, null, entities, null, null, local);
            var abilities = _battle.Container.Resolve<ShipAbilityService>();
            var battle = _battle.Container.Resolve<SkirmishStateModel>();
            battle.SetState(BattleState.Running);
            var autoUse = _battle.Container.Resolve<ShipAbilityAutoUse>();
            var service = new PlayerAutoPowerService(entities, local, settings, battle, abilities, combat,
                new AbilityTargetCoordinator(entities, abilities, combat, catalog, _battle.Container.Resolve<BattleClock>()),
                catalog, autoUse);
            HealthModel health = ship.transform.parent.GetComponent<EntityScope>().Container.Resolve<HealthModel>();
            return new AutoPowerRuntime(service, abilities, entities, caster, entities.GetEntity(hostile.EntityId), settings,
                (SelectionContext)selection.PlayerSelectionContext, health, catalog);
        }

        private sealed class AutoPowerRuntime : IDisposable
        {
            private readonly SelectionContext _selection;
            public PlayerAutoPowerService Service { get; }
            public ShipAbilityService Abilities { get; }
            public IEntityLocator Entities { get; }
            public IEntity Caster { get; }
            public IEntity Enemy { get; }
            public ISettingsService Settings { get; }
            public HealthModel Health { get; }
            public ShipAbilityCatalog Catalog { get; }
            public IShipAutoPowerFacade Automation => Caster.GetFacade<IShipAutoPowerFacade>();
            public ShipAbilitySlot Weapon => Caster.GetFacade<IAbilityCasterFacade>().Slots.Single(slot =>
                slot.Definition.Settings is BoostWeaponPowerSettings);
            public ShipAbilitySlot Shields => Caster.GetFacade<IAbilityCasterFacade>().Slots.Single(slot =>
                slot.Definition.Settings is BoostShieldPowerSettings);

            public AutoPowerRuntime(PlayerAutoPowerService service, ShipAbilityService abilities, IEntityLocator entities,
                IEntity caster, IEntity enemy, ISettingsService settings, SelectionContext selection, HealthModel health,
                ShipAbilityCatalog catalog)
            {
                Service = service; Abilities = abilities; Entities = entities;
                Caster = caster; Enemy = enemy; Settings = settings; _selection = selection;
                Health = health; Catalog = catalog;
            }

            public void TickAt(float simulationTime)
            {
                typeof(PlayerAutoPowerService).GetField("_now", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(Service, simulationTime - Time.deltaTime);
                typeof(PlayerAutoPowerService).GetField("_nextDecision", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(Service, float.NegativeInfinity);
                Service.PostTick();
            }

            public void Select(params IEntity[] units) => _selection.Replace(units.Select(entity =>
                new SelectionEntry(entity, entity.GetFacade<ISelectionFacade>())).ToArray());

            public void Dispose()
            {
                _selection.ResetCurrentSelectable();
                Service.LateDispose();
                Settings.Saved.Gameplay.AutoPowerAbilities = true;
            }
        }

        [Test, Category("Ships")]
        public void Xyston_SpawnsWithSuperlaserReadyFromTheBoundMuzzle()
        {
            BuildSaveProject();
            MapLayout layout = BuildSaveBattle();
            HumanPlayerScope human = _battle.GetComponentsInChildren<HumanPlayerScope>(true).Single();
            PlayerSlot owner = human.Container.Resolve<PlayerSlot>();
            ShipEntity ship = ShipView(human.Container.Resolve<ShipFactory>().Create(owner.Id, TestUnits.XYSTON,
                layout.GetStationPosition(owner.Id)));
            IEntity entity = _battle.Container.Resolve<IEntityLocator>().GetEntity(ship.EntityId);
            IAbilityCasterFacade abilities = entity.GetFacade<IAbilityCasterFacade>();
            Assert.That(abilities.Slots.Select(slot => slot.Id),
                Is.EquivalentTo(new[] { TestAbilities.XYSTON_SUPERLASER, TestAbilities.FULL_SALVO }));
            Assert.That(abilities.Slots.Single(slot => slot.Id == TestAbilities.XYSTON_SUPERLASER).State,
                Is.EqualTo(ShipAbilityState.Ready));
            Assert.That(entity.GetFacade<ICompositeBeamFacade>().Muzzle, Is.EqualTo(ship.CompositeBeamMuzzle));
        }

        [TestCase(TestUnits.RESURGENT)]
        [TestCase(TestUnits.ISDII)]
        [TestCase(TestUnits.HEAVY_DREADNOUGHT)]
        [TestCase(TestUnits.MUNIFICENT)]
        [Category("Abilities")]
        public void SpawnedShip_EveryAbilityIsPressable(ShipType shipType)
        {
            BuildSaveProject();
            MapLayout layout = BuildSaveBattle();
            HumanPlayerScope human = _battle.GetComponentsInChildren<HumanPlayerScope>(true).Single();
            PlayerSlot owner = human.Container.Resolve<PlayerSlot>();
            ShipEntity ship = ShipView(human.Container.Resolve<ShipFactory>().Create(owner.Id, shipType,
                layout.GetStationPosition(owner.Id)));
            IEntity entity = _battle.Container.Resolve<IEntityLocator>().GetEntity(ship.EntityId);
            foreach (ShipAbilitySlot slot in entity.GetFacade<IAbilityCasterFacade>().Slots)
            {
                Assert.That(slot.IsAvailable, Is.True, slot.Id + " available");
                Assert.That(slot.CanPress, Is.True, slot.Id + " pressable");
            }
        }

        [Test]
        public void ShipAutoPower_ObservesLiveWeaponsAndShieldRecoveryGates()
        {
            BuildSaveProject();
            MapLayout layout = BuildSaveBattle();
            HumanPlayerScope human = _battle.GetComponentsInChildren<HumanPlayerScope>(true).Single();
            PlayerSlot owner = human.Container.Resolve<PlayerSlot>();
            ShipEntity ship = ShipView(human.Container.Resolve<ShipFactory>().Create(owner.Id, TestUnits.ACCLAMATOR,
                layout.GetStationPosition(owner.Id)));
            EntityScope scope = ship.transform.parent.GetComponent<EntityScope>();
            IEntity entity = _battle.Container.Resolve<IEntityLocator>().GetEntity(ship.EntityId);
            IShipAutoPowerFacade automation = entity.GetFacade<IShipAutoPowerFacade>();
            HealthModel health = scope.Container.Resolve<HealthModel>();
            Assert.That(automation.CanEngage(ShipClass.Capital, ship.transform.position), Is.True);
            Assert.That(automation.CanEngage(ShipClass.Capital, ship.transform.position + Vector3.forward * 100000f), Is.False);
            Assert.That(automation.CanRegenerateShields, Is.True);

            health.SetShieldSuppressed(true);
            Assert.That(automation.ShieldSuppressed, Is.True);
            Assert.That(automation.CanRegenerateShields, Is.False);
            health.SetShieldSuppressed(false);
            Assert.That(automation.ShieldSuppressed, Is.False);

            health.Restore(1f, 0.25f, health.HardPointModels.Select(_ => 0f).ToArray());
            Assert.That(automation.CanEngage(ShipClass.Capital, ship.transform.position), Is.False,
                "Cached loadout range cannot make destroyed main weapons eligible.");
            Assert.That(automation.CanRegenerateShields, Is.False,
                "A multiplier cannot repair lost shield generators.");
        }

        [Test]
        public void SavedUnits_RestoreWithIdsPoseHealthAbilitiesHangarAndOrders()
        {
            BuildSaveProject();
            MapLayout layout = BuildSaveBattle();
            HumanPlayerScope human = _battle.GetComponentsInChildren<HumanPlayerScope>(true).Single();
            PlayerSlot slot = human.Container.Resolve<PlayerSlot>();
            IEntityLocator locator = _battle.Container.Resolve<IEntityLocator>();
            ShipAbilityService abilities = _battle.Container.Resolve<ShipAbilityService>();
            Vector3 origin = layout.GetStationPosition(slot.Id);

            ShipEntity ship = ShipView(human.Container.Resolve<ShipFactory>().Create(slot.Id, TestUnits.ACCLAMATOR, origin));
            EntityScope shipScope = ship.transform.parent.GetComponent<EntityScope>();
            IEntity shipEntity = locator.GetEntity(ship.EntityId);
            IShipAutoPowerFacade autoPower = shipEntity.GetFacade<IShipAutoPowerFacade>();
            Assert.That(shipEntity.TryGetFacade(out IUnitExplosionFacade _), Is.True,
                "Orbital hits play the ship's own explosion.");
            Assert.That(autoPower.Enabled, Is.True);
            Assert.That(autoPower.Eligible, Is.True);
            autoPower.SetEnabled(false);
            Assert.That(shipEntity.GetFacade<IHangarFacade>().TryLaunchImmediately(), Is.True);
            HealthModel health = shipScope.Container.Resolve<HealthModel>();
            float[] hardPoints = health.HardPointModels.Select((point, i) =>
                point.HardPointType == HardPointType.Hangar ? 1f : i % 3 == 0 ? 0f : 0.5f).ToArray();
            health.Restore(0.4f, 0.3f, hardPoints);
            ShipAbilitySlot ability = shipEntity.GetFacade<IAbilityCasterFacade>().Slots[0];
            abilities.Restore(ability, ShipAbilityState.Recovering, ability.Definition.RecoveryDelay * 3f);
            IEntity squadronEntity = locator.Entities.Single(entity => entity.Id != ship.EntityId);
            Assert.That(squadronEntity.TryGetFacade(out IShipAutoPowerFacade _), Is.False,
                "Squadrons must not gain player ship automation.");
            Vector3 destination = origin + new Vector3(400f, 0f, 250f);
            shipEntity.GetFacade<IMoveFacade>().MoveTo(destination);
            float[] memberHull = squadronEntity.Health().HardPointModels.Select((_, i) => i == 0 ? 0f : 0.75f).ToArray();
            EntityScope squadronScope = squadronEntity.GetFacade<IEntityTransformFacade>().Transform.parent
                .GetComponent<EntityScope>();
            UnitOrderModel launchedOrder = squadronScope.Container.Resolve<UnitOrderModel>();
            Assert.That(launchedOrder.Current, Is.EqualTo(UnitOrderType.Guard));
            Assert.That(launchedOrder.Target, Is.SameAs(shipEntity), "A launched squadron guards its carrier.");
            squadronScope.Container.Resolve<SquadronHealthModel>().Restore(memberHull, memberHull.Select(_ => 1f).ToArray());
            UnitSaveService units = _battle.Container.Resolve<UnitSaveService>();

            ShipMoveModel movement = shipScope.Container.Resolve<ShipMoveModel>();
            Assert.That(movement.Phase, Is.EqualTo(MovementPhase.Arriving));
            // Loading skips hyperspace transit and restores the requested landing pose.
            Pose shipPose = new Pose(new Vector3(origin.x, movement.Height, origin.z), ship.transform.rotation);
            Assert.That(ship.transform.position, Is.Not.EqualTo(shipPose.position));
            BattleSave saved = JsonUtility.FromJson<BattleSave>(BattleSave.Create(null, null, null, units.CaptureUnits(),
                Array.Empty<StructureSave>()).ToJson());
            long squadronId = squadronEntity.Id;
            // Edit mode skips OnDestroy, where entity scopes normally leave their owner's registry.
            EntityScopeOwnership ownership = human.Container.Resolve<EntityScopeOwnership>();
            ownership.Unregister(squadronScope);
            ownership.Unregister(shipScope);
            DisposeRoot(squadronScope);
            DisposeRoot(shipScope);
            Assert.That(locator.Entities, Is.Empty);
            units.Restore(saved);

            IEntity restoredShip = locator.GetEntity(ship.EntityId);
            Assert.That(restoredShip.GetFacade<IShipAutoPowerFacade>().Enabled, Is.False);
            IEntity restoredSquadron = locator.GetEntity(squadronId);
            Transform shipTransform = restoredShip.GetFacade<IEntityTransformFacade>().Transform;
            EntityScope restoredScope = shipTransform.parent.GetComponent<EntityScope>();
            Assert.That(shipTransform.position, Is.EqualTo(shipPose.position));
            Assert.That(Quaternion.Angle(shipTransform.rotation, shipPose.rotation), Is.LessThan(0.01f));
            Assert.That(restoredScope.Container.Resolve<ShipMoveModel>().Phase, Is.Not.EqualTo(MovementPhase.Arriving),
                "A loaded ship is already in place, not jumping in.");
            HealthModel restoredHealth = restoredScope.Container.Resolve<HealthModel>();
            Assert.That(restoredHealth.HullPercentage, Is.EqualTo(0.4f).Within(0.0001f));
            Assert.That(restoredHealth.HardPointModels.Select(point => point.HealthPercentage), Is.EqualTo(hardPoints));
            ShipAbilitySlot restoredAbility = restoredShip.GetFacade<IAbilityCasterFacade>().Slots[0];
            Assert.That(restoredAbility.State, Is.EqualTo(ShipAbilityState.Recovering));
            Assert.That(restoredAbility.TimeLeft, Is.EqualTo(ability.Definition.RecoveryDelay * 3f));
            Assert.That(restoredAbility.Progress01, Is.EqualTo(1f));
            UnitOrderModel order = restoredScope.Container.Resolve<UnitOrderModel>();
            Assert.That(order.Current, Is.EqualTo(UnitOrderType.Move));
            Assert.That(order.Destination.X, Is.EqualTo(destination.x).Within(0.01f));
            Assert.That(order.Destination.Z, Is.EqualTo(destination.z).Within(0.01f));
            Assert.That(restoredSquadron.Health().HardPointModels.Select(member => member.HealthPercentage), Is.EqualTo(memberHull));
            UnitOrderModel squadronOrder = restoredSquadron.GetFacade<IEntityTransformFacade>().Transform.parent
                .GetComponent<EntityScope>().Container.Resolve<UnitOrderModel>();
            Assert.That(squadronOrder.Current, Is.EqualTo(UnitOrderType.Guard));
            Assert.That(squadronOrder.Target, Is.SameAs(restoredShip), "The squadron guards its restored carrier again.");
            HangarModel hangar = restoredScope.Container.Resolve<HangarModel>();
            Assert.That(Enumerable.Range(0, hangar.BayCount).Sum(hangar.GetActive), Is.EqualTo(1),
                "The carrier takes back the squadron it launched.");
        }

        [Test]
        public void SavedSkirmish_RestoresPlayerStateStructuresAndOwnerBookkeepingIntoNewBattle()
        {
            BuildSaveProject();
            MapLayout layout = BuildSaveBattle();
            HumanPlayerScope human = _battle.GetComponentsInChildren<HumanPlayerScope>(true).Single();
            AiPlayerScope ai = _battle.GetComponentsInChildren<AiPlayerScope>(true).Single();
            PlayerSlot humanSlot = human.Container.Resolve<PlayerSlot>();
            PlayerSlot aiSlot = ai.Container.Resolve<PlayerSlot>();
            IEntityLocator locator = _battle.Container.Resolve<IEntityLocator>();
            FactionRoster humanRoster = human.Container.Resolve<FactionRoster>();
            FactionRoster aiRoster = ai.Container.Resolve<FactionRoster>();
            IUnitRequestFactory requests = human.Container.Resolve<IUnitRequestFactory>();

            var station = human.Container.Resolve<SpaceStationFactory>()
                .Create(humanSlot.Id, humanSlot.Faction, layout.GetStationPosition(humanSlot.Id));
            ai.Container.Resolve<SpaceStationFactory>()
                .Create(aiSlot.Id, aiSlot.Faction, layout.GetStationPosition(aiSlot.Id));
            long stationId = locator.Entities.Single(entity => entity.Owner == humanSlot.Id).Id;
            ShipType humanShip = humanRoster.Ships.Keys.OrderBy(type => type).First();
            ShipEntity ship = ShipView(human.Container.Resolve<ShipFactory>().Create(humanSlot.Id, humanShip,
                layout.GetStationPosition(humanSlot.Id) + Vector3.right * 300f));
            MiningFacilityType mineType = humanRoster.MiningFacilities.Keys.OrderBy(type => type).First();
            human.Container.Resolve<MiningFacilityFactory>().Create(humanSlot.Id, mineType,
                layout.GetStationPosition(humanSlot.Id) + Vector3.forward * 300f);

            human.Container.Resolve<EconomyModel>().Restore(4321f, 7f);
            ProductionModel faction = human.Container.Resolve<ProductionModel>();
            faction.CurrentLevel = 2;
            FactionResearchModel research = human.Container.Resolve<FactionResearchModel>();
            ResearchType researchLine = research.ResearchTypes.OrderBy(type => type).First();
            research.Complete(researchLine);
            ShipUnitRequest queued = requests.ConstructUnitRequest(humanRoster.Ships[humanShip], humanShip);
            faction.QueueUnit(queued);
            faction.Advance(queued.FactionData.BuildTime * 0.25f);
            float queuedTimeLeft = faction.QueuedItems.Single().RemainingBuildTime;
            SquadronType reserveType = humanRoster.Squadrons.Keys.OrderBy(type => type).First();
            human.Container.Resolve<ReinforcementDeployment>()
                .Add(requests.ConstructUnitRequest(humanRoster.Squadrons[reserveType], reserveType));
            human.Container.Resolve<SuperWeaponModel>()
                .Restore(TestSuperWeapons.ION_CANNON,
                    SuperWeaponState.Ready, 30f);

            ai.Container.Resolve<EconomyModel>().Restore(99999f, 0f);
            var aiController = ai.Container.Resolve<EnemyProductionService>();
            ShipType aiShip = aiRoster.Ships.Keys.OrderBy(type => type).First();
            aiController.Purchase(ai.Container.Resolve<IUnitRequestFactory>()
                .ConstructUnitRequest(aiRoster.Ships[aiShip], aiShip));
            Assert.That(aiController.PendingBuilds.Count, Is.EqualTo(1), "The AI needs a living station to buy.");
            aiController.Advance(1f);
            float aiBuildLeft = aiController.PendingBuilds.Single().TimeLeft;
            var aiLimits = ai.Container.Resolve<EnemyUnitLimitModel>();
            int aiCapacity = aiLimits.CurrentUnitCapacity;
            float aiMoney = ai.Container.Resolve<EconomyModel>().Money;
            Assert.That(aiMoney, Is.LessThan(99999f), "The purchase was paid.");
            _battle.Container.Resolve<EliminationOutcomeRule>().RestoreObservedBases(new[] { aiSlot.Id });

            _battle.Container.Resolve<SkirmishStateModel>().SetState(BattleState.Running);
            BattleSave saved = BattleSave.FromJson(
                _battle.Container.Resolve<BattleSaveService>().Capture(BattleSaveSlot.Quicksave).ToJson());
            DisposeRoot(_battle);
            BuildSaveBattle();
            human = _battle.GetComponentsInChildren<HumanPlayerScope>(true).Single();
            ai = _battle.GetComponentsInChildren<AiPlayerScope>(true).Single();
            locator = _battle.Container.Resolve<IEntityLocator>();
            Assert.That(locator.Entities, Is.Empty);

            _battle.Container.Resolve<BattleRestorer>().Restore(saved);

            Assert.That(human.Container.Resolve<EconomyModel>().Money, Is.EqualTo(4321f));
            Assert.That(human.Container.Resolve<EconomyModel>().IncomeTimeLeft, Is.EqualTo(7f), "Loading does not pay early.");
            faction = human.Container.Resolve<ProductionModel>();
            Assert.That(faction.CurrentLevel, Is.EqualTo(2));
            Assert.That(human.Container.Resolve<ProductionService>().StationIncomeSource.Income, Is.EqualTo(StationIncome.Get(2,
                human.Container.Resolve<FactionResearchModel>().StationIncomeMultiplier, false)),
                "Income follows the restored station level.");
            Assert.That(human.Container.Resolve<FactionResearchModel>().GetCompletedTiers(researchLine), Is.EqualTo(1));
            ProductionQueueItem restoredItem = faction.QueuedItems.Single();
            Assert.That(restoredItem.UnitRequest.Id, Is.EqualTo(queued.Id));
            Assert.That(restoredItem.RemainingBuildTime, Is.EqualTo(queuedTimeLeft));
            var reinforcements = human.Container.Resolve<ReinforcementModel>();
            Assert.That(reinforcements.Reserve.Single().Value, Is.EqualTo(1));
            Assert.That(reinforcements.CurrentUnitCapacity, Is.EqualTo(humanRoster.Ships[humanShip].UnitCapacity),
                "The restored ship counts against unit capacity again.");
            var superWeapons = human.Container.Resolve<SuperWeaponModel>();
            Assert.That(superWeapons.GetState(TestSuperWeapons.ION_CANNON),
                Is.EqualTo(SuperWeaponState.Ready));
            Assert.That(superWeapons.GetCooldownRemaining(TestSuperWeapons.ION_CANNON),
                Is.EqualTo(30f));
            Assert.That(faction.CanQueueUnit(requests.ConstructUnitRequest(humanRoster.MiningFacilities[mineType], mineType)),
                Is.EqualTo(humanRoster.MiningFacilities[mineType].MaxCount > 1),
                "The restored mining facility holds its structure slot again.");

            Assert.That(ai.Container.Resolve<EconomyModel>().Money, Is.EqualTo(aiMoney), "A paid build is not paid again.");
            aiController = ai.Container.Resolve<EnemyProductionService>();
            Assert.That(aiController.PendingBuilds.Single().TimeLeft, Is.EqualTo(aiBuildLeft));
            aiLimits = ai.Container.Resolve<EnemyUnitLimitModel>();
            Assert.That(aiLimits.CurrentUnitCapacity, Is.EqualTo(aiCapacity), "The paid build keeps its reservation.");
            Assert.That(aiLimits.ShipOrdersCount, Is.EqualTo(1));

            Assert.That(locator.GetEntity(stationId).Owner, Is.EqualTo(humanSlot.Id));
            Assert.That(locator.GetEntity(ship.EntityId), Is.Not.Null);
            Assert.That(locator.Entities.Count, Is.EqualTo(4), "Two stations, the ship and the mining facility.");
            Assert.That(_battle.Container.Resolve<EliminationOutcomeRule>().ObservedBases, Is.EquivalentTo(new[] { aiSlot.Id }));
            Assert.That(station, Is.Not.Null);
        }

        [Test]
        public void SurvivalAttackers_HaveOnlyLifecycleMarkersAndCompleteTheWaveAfterDespawn()
        {
            BuildSaveProject(SurvivalPreset.Create(new SurvivalSettings(TestFactions.REPUBLIC, null,
                TestFactions.SEPARATIST, MapSize.Small, EnemyAiDifficulty.Medium,
                false), TestPlanets.CORUSCANT).Build());
            MapLayout layout = BuildSaveBattle();
            HumanPlayerScope human = _battle.GetComponentsInChildren<HumanPlayerScope>(true).Single();
            PlayerSlot humanSlot = human.Container.Resolve<PlayerSlot>();
            human.Container.Resolve<SpaceStationFactory>()
                .Create(humanSlot.Id, humanSlot.Faction, layout.GetStationPosition(humanSlot.Id));
            var model = _battle.Container.Resolve<SurvivalModel>();
            var director = _battle.Container.Resolve<SurvivalWaveDirector>();
            var miniMap = _battle.Container.Resolve<MiniMapData>();
            IEntityLocator locator = _battle.Container.Resolve<IEntityLocator>();
            int initialMarkers = miniMap.Markers.Count;
            _battle.Container.Resolve<SkirmishStateModel>().SetState(BattleState.Running);

            for (int wave = 1; wave <= 3; wave++)
            {
                model.StartWaveNow();
                director.Tick();
                IEntity attacker = locator.Entities.Single(entity => entity.Owner != humanSlot.Id);
                Assert.That(miniMap.Markers.Count, Is.EqualTo(initialMarkers + 1));
                director.Restore(wave, Array.Empty<UnitTypeId>(), 1, 0);
                director.Tick();
                Assert.That(model.Phase, Is.EqualTo(SurvivalPhase.WaveActive), "A living attacker blocks completion.");
                EntityScope scope = attacker.GetFacade<IEntityTransformFacade>().Transform.parent
                    .GetComponent<EntityScope>();
                scope.Parent.Container.Resolve<EntityScopeOwnership>().Unregister(scope);
                DisposeRoot(scope);
                Assert.That(miniMap.Markers.Count, Is.EqualTo(initialMarkers), "Despawn removes the unit marker.");
                director.Tick();
                Assert.That(model.Phase, Is.EqualTo(SurvivalPhase.Preparation));
                Assert.That(model.WaveIndex, Is.EqualTo(wave + 1));
            }
        }

        [Test]
        public void SurvivalAttackers_ResumeAssaultAfterTheirOrderIsStopped()
        {
            BuildSaveProject(SurvivalPreset.Create(new SurvivalSettings(TestFactions.REPUBLIC, null,
                TestFactions.SEPARATIST, MapSize.Small, EnemyAiDifficulty.Medium,
                false), TestPlanets.CORUSCANT).Build());
            MapLayout layout = BuildSaveBattle();
            HumanPlayerScope human = _battle.GetComponentsInChildren<HumanPlayerScope>(true).Single();
            PlayerSlot slot = human.Container.Resolve<PlayerSlot>();
            human.Container.Resolve<SpaceStationFactory>().Create(slot.Id, slot.Faction, layout.GetStationPosition(slot.Id));
            var model = _battle.Container.Resolve<SurvivalModel>();
            var director = _battle.Container.Resolve<SurvivalWaveDirector>();
            _battle.Container.Resolve<SkirmishStateModel>().SetState(BattleState.Running);
            model.StartWaveNow();
            director.Tick();
            IEntity attacker = _battle.Container.Resolve<IEntityLocator>().Entities.Single(entity => entity.Owner != slot.Id);
            director.Restore(1, Array.Empty<UnitTypeId>(), 1, 0);
            var orders = _battle.Container.Resolve<IUnitOrderService>();
            orders.IssueStop(new[] { attacker });
            Assert.That(attacker.GetFacade<IUnitOrderObserverFacade>().CurrentOrder, Is.EqualTo(UnitOrderType.None));
            var retryTime = typeof(SurvivalWaveDirector).GetField("_nextIdleRetryTime",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            retryTime.SetValue(director, float.PositiveInfinity);
            director.Tick();
            Assert.That(attacker.GetFacade<IUnitOrderObserverFacade>().CurrentOrder, Is.EqualTo(UnitOrderType.None));
            var facing = attacker.GetFacade<IAbilityFacingFacade>();
            facing.BeginAbilityFacing();
            retryTime.SetValue(director, float.NegativeInfinity);
            director.Tick();
            Assert.That(attacker.GetFacade<IUnitOrderObserverFacade>().CurrentOrder, Is.EqualTo(UnitOrderType.None));
            facing.EndAbilityFacing();
            retryTime.SetValue(director, float.NegativeInfinity);
            director.Tick();
            Assert.That(attacker.GetFacade<IUnitOrderObserverFacade>().CurrentOrder, Is.EqualTo(UnitOrderType.AttackMove));
        }

        [Test]
        public void SurvivalAttackers_ProfileRepeatedCompletedOrders()
        {
            BuildSaveProject(SurvivalPreset.Create(new SurvivalSettings(TestFactions.REPUBLIC, null,
                TestFactions.SEPARATIST, MapSize.Small, EnemyAiDifficulty.Medium,
                false), TestPlanets.CORUSCANT).Build());
            MapLayout layout = BuildSaveBattle();
            HumanPlayerScope human = _battle.GetComponentsInChildren<HumanPlayerScope>(true).Single();
            PlayerSlot slot = human.Container.Resolve<PlayerSlot>();
            human.Container.Resolve<SpaceStationFactory>().Create(slot.Id, slot.Faction, layout.GetStationPosition(slot.Id));
            var model = _battle.Container.Resolve<SurvivalModel>();
            var director = _battle.Container.Resolve<SurvivalWaveDirector>();
            var orders = _battle.Container.Resolve<IUnitOrderService>();
            _battle.Container.Resolve<SkirmishStateModel>().SetState(BattleState.Running);
            model.StartWaveNow();
            director.Tick();
            IEntity attacker = _battle.Container.Resolve<IEntityLocator>().Entities.Single(entity => entity.Owner != slot.Id);
            director.Restore(1, Array.Empty<UnitTypeId>(), 1, 0);
            EntityScope scope = attacker.GetFacade<IEntityTransformFacade>().Transform.parent
                .GetComponent<EntityScope>();
            var runner = scope.Container.Resolve<ShipOrderRunner>();
            var attackMove = scope.Container.Resolve<AttackMoveState>();
            var movement = scope.Container.Resolve<IShipMovement>();
            scope.Container.Resolve<ShipMoveModel>().FinishArrival();
            var searchTime = typeof(AttackMoveState)
                .GetField("_nextSearchTime", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var slotField = typeof(AttackMoveState)
                .GetField("_destination", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Transform shipTransform = ((Component)movement).transform;
            // A ship stopped short of its slot tries again; only a stop on the slot completes the order.
            void StopOnSlot()
            {
                movement.Stop();
                Vector3 slotPosition = (Vector3)slotField.GetValue(attackMove);
                slotPosition.y = shipTransform.position.y;
                shipTransform.position = slotPosition;
            }
            int issued = 0;
            orders.OrderIssued += order =>
            {
                if (order.Action == UnitOrderAction.AttackMove) issued++;
            };

            var allocationRecorder = UnityEngine.Profiling.Recorder.Get("GC.Alloc");
            allocationRecorder.FilterToCurrentThread();
            allocationRecorder.enabled = false;
            allocationRecorder.enabled = true;
            var allocationControl = new byte[1024];
            allocationRecorder.enabled = false;
            GC.KeepAlive(allocationControl);
            Assert.That(allocationRecorder.sampleBlockCount, Is.GreaterThan(0), "GC.Alloc recorder positive control.");
            movement.Stop();
            searchTime.SetValue(attackMove, float.PositiveInfinity);
            for (int i = 0; i < 60; i++)
            {
                runner.Tick(1f / 60f);
                director.Tick();
            }
            Assert.That(runner.CurrentOrder, Is.EqualTo(UnitOrderType.AttackMove));
            Assert.That(issued, Is.Zero, "Attack-move waits for its first target search before completing.");
            // Real runner and order service; isolate the no-target, stopped-movement completion path.
            // Force only the search deadline, since EditMode does not advance the player clock.
            StopOnSlot();
            searchTime.SetValue(attackMove, float.NegativeInfinity);
            runner.Tick(1f / 60f);
            Assert.That(runner.CurrentOrder, Is.EqualTo(UnitOrderType.None));
            director.Tick();
            issued = 0;
            const int ITERATIONS = 600;
            var retryTime = typeof(SurvivalWaveDirector).GetField("_nextIdleRetryTime",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            long elapsedTicks = 0;
            long allocated = 0;
            for (int i = 0; i < ITERATIONS; i++)
            {
                StopOnSlot();
                searchTime.SetValue(attackMove, float.NegativeInfinity);
                runner.Tick(1f / 60f);
                // Advance the retry deadline by one simulated frame; EditMode time stays fixed.
                retryTime.SetValue(director, (float)retryTime.GetValue(director) - 1f / 60f);
                allocationRecorder.enabled = true;
                long beforeTicks = System.Diagnostics.Stopwatch.GetTimestamp();
                director.Tick();
                elapsedTicks += System.Diagnostics.Stopwatch.GetTimestamp() - beforeTicks;
                allocationRecorder.enabled = false;
                allocated += allocationRecorder.sampleBlockCount;
            }
            Debug.Log($"Survival repeated completion: {ITERATIONS} director ticks, {issued} orders, " +
                $"{allocated} allocation samples, {elapsedTicks * 1000d / System.Diagnostics.Stopwatch.Frequency:F3} ms. " +
                "Controlled completion stress case, not a measured gameplay frame rate.");
            Assert.That(issued, Is.InRange(35, 41), "Idle retries are bounded to four per simulated second.");

            runner.Stop();
            runner.BeginAbilityFacing();
            retryTime.SetValue(director, float.NegativeInfinity);
            director.Tick();
            Assert.That(runner.CurrentOrder, Is.EqualTo(UnitOrderType.None));
            runner.EndAbilityFacing();
            retryTime.SetValue(director, float.NegativeInfinity);
            director.Tick();
            Assert.That(runner.CurrentOrder, Is.EqualTo(UnitOrderType.AttackMove));

            retryTime.SetValue(director, float.PositiveInfinity);
            _battle.Container.Resolve<PlayerFactoryLookup>().Spawn(attacker.Owner,
                attacker.GetFacade<IUnitTypeFacade>().UnitTypeId,
                attacker.GetFacade<IEntityTransformFacade>().Transform.position + Vector3.right * 100);
            IEntity reinforcement = _battle.Container.Resolve<IEntityLocator>().Entities
                .Single(entity => entity.Owner == attacker.Owner && entity.Id != attacker.Id);
            director.Tick();
            Assert.That(reinforcement.GetFacade<IUnitOrderObserverFacade>().CurrentOrder,
                Is.EqualTo(UnitOrderType.AttackMove), "New spawns bypass the idle retry interval.");
        }

        [Test]
        public void SavedSurvival_ResumesTheWaveInProgressWithoutQueuingItAgain()
        {
            BuildSaveProject(SurvivalPreset.Create(new SurvivalSettings(TestFactions.REPUBLIC, null,
                TestFactions.SEPARATIST, MapSize.Small, EnemyAiDifficulty.Medium,
                false), TestPlanets.CORUSCANT).Build());
            MapLayout layout = BuildSaveBattle();
            HumanPlayerScope human = _battle.GetComponentsInChildren<HumanPlayerScope>(true).Single();
            PlayerSlot humanSlot = human.Container.Resolve<PlayerSlot>();
            human.Container.Resolve<SpaceStationFactory>()
                .Create(humanSlot.Id, humanSlot.Faction, layout.GetStationPosition(humanSlot.Id));
            var model = _battle.Container.Resolve<SurvivalModel>();
            var director = _battle.Container.Resolve<SurvivalWaveDirector>();
            IEntityLocator locator = _battle.Container.Resolve<IEntityLocator>();
            _battle.Container.Resolve<SkirmishStateModel>().SetState(BattleState.Running);
            model.StartWaveNow();
            director.Tick();
            int pending = director.Pending.Count;
            int spawned = director.Spawned;
            Assert.That(spawned, Is.EqualTo(1), "One attacker spawns per tick.");
            Assert.That(pending, Is.GreaterThan(0), "The first wave has more than one unit.");
            long[] attackers = locator.Entities.Where(entity => entity.Owner != humanSlot.Id)
                .Select(entity => entity.Id).ToArray();
            Assert.That(attackers.Length, Is.EqualTo(spawned));

            BattleSave saved = BattleSave.FromJson(
                _battle.Container.Resolve<BattleSaveService>().Capture(BattleSaveSlot.Quicksave).ToJson());
            DisposeRoot(_battle);
            BuildSaveBattle();
            model = _battle.Container.Resolve<SurvivalModel>();
            director = _battle.Container.Resolve<SurvivalWaveDirector>();
            locator = _battle.Container.Resolve<IEntityLocator>();
            _battle.Container.Resolve<BattleRestorer>().Restore(saved);

            Assert.That(model.WaveIndex, Is.EqualTo(1));
            Assert.That(model.Phase, Is.EqualTo(SurvivalPhase.WaveActive));
            Assert.That(director.Wave, Is.EqualTo(1));
            Assert.That(director.Pending.Count, Is.EqualTo(pending));
            Assert.That(director.Spawned, Is.EqualTo(spawned));
            foreach (long attacker in attackers) Assert.That(locator.TryGetEntity(attacker, out _), Is.True);
            _battle.Container.Resolve<SkirmishStateModel>().SetState(BattleState.Running);
            director.Tick();
            Assert.That(director.Pending.Count, Is.LessThanOrEqualTo(pending), "The resumed wave is not queued again.");
            Assert.That(model.Phase, Is.EqualTo(SurvivalPhase.WaveActive));
        }

        [TestCase(BattleFeatures.All, PlayerRole.AiOpponent)]
        [TestCase(BattleFeatures.All & ~BattleFeatures.SuperWeapons, PlayerRole.AiOpponent)]
        [TestCase(BattleFeatures.All & ~BattleFeatures.CaptureSites, PlayerRole.AiOpponent)]
        [TestCase(BattleFeatures.All & ~BattleFeatures.MiningSites, PlayerRole.AiOpponent)]
        [TestCase(BattleFeatures.All & ~BattleFeatures.Economy, PlayerRole.AiOpponent)]
        [TestCase(BattleFeatures.All & ~BattleFeatures.Fog, PlayerRole.AiOpponent)]
        [TestCase(BattleFeatures.All & ~BattleFeatures.DefendPlatforms, PlayerRole.AiOpponent)]
        [TestCase(BattleFeatures.All & ~BattleFeatures.Research, PlayerRole.AiOpponent)]
        [TestCase(BattleFeatures.Economy | BattleFeatures.Fog | BattleFeatures.Research, PlayerRole.AiOpponent)]
        [TestCase(BattleFeatures.None, PlayerRole.AiOpponent)]
        [TestCase(BattleFeatures.None, PlayerRole.WaveAttacker)]
        public void ActualScopes_AllSevenUnitFactoriesBuildForLocalAndAiOwnersAndPoolWithoutRebuilding(BattleFeatures features, PlayerRole opponentRole)
        {
            Assert.That(Application.isPlaying, Is.False);
            MemorySettings repository = new MemorySettings();
            CompletedStartup startup = new CompletedStartup();
            _project = InstantiateScope<ProjectScope>(PROJECT_PREFAB_PATH);
            _battle = InstantiateScope<BattleScope>(SKIRMISH_PREFAB_PATH);
            _battle.parentReference.Object = _project;
            _root.SetActive(true);
            using (LifetimeScope.EnqueueParent(null))
            using (LifetimeScope.Enqueue(builder =>
            {
                if (ReferenceEquals(builder.ApplicationOrigin, _project))
                    builder.RegisterInstance<ISettingsRepository>(repository);
            }))
                _project.Build();
            _project.Session.Battle = SkirmishPreset.Create(TestPlayers.CreateDuel().Players,
                _project.Session.PlanetType, MapSize.Small, _project.Session.VictoryCondition, 1000f, true,
                BattleRuleset.Standard, 0, dockLimit: 0).Build();
            bool superWeapons = (features & BattleFeatures.SuperWeapons) != 0;
            if (features != BattleFeatures.All)
            {
                var current = _project.Session.Battle;
                _project.Session.Battle = new BattleDefinition(current.Mode, current.Map, current.Players,
                    features, current.VictoryCondition, current.StartingMoney);
                if (opponentRole == PlayerRole.WaveAttacker)
                {
                    var wavePlayers = new[] { current.Players[0], new BattlePlayer(current.Slots[1], opponentRole, BattleFeatures.None) };
                    _project.Session.Battle = new BattleDefinition(current.Mode, current.Map, wavePlayers,
                        features, current.VictoryCondition, current.StartingMoney);
                }
            }
            SerializedObject authored = new SerializedObject(_battle);
            // Battle's scene instance supplies this override; the standalone scope prefab leaves it unassigned.
            ReinforcementZoneData reinforcementZoneData = AssetDatabase.GetDependencies(BATTLE_SCENE_PATH)
                .Select(AssetDatabase.LoadAssetAtPath<ReinforcementZoneData>)
                .Single(data => data != null);
            authored.FindProperty("reinforcementZoneData").objectReferenceValue = reinforcementZoneData;
            authored.ApplyModifiedPropertiesWithoutUndo();
            MapGenerationSettings settings = (MapGenerationSettings)authored.FindProperty("settings").objectReferenceValue;
            BattleMapBuilder mapView = (BattleMapBuilder)authored.FindProperty("mapLayoutView").objectReferenceValue;
            typeof(BattleMapBuilder).GetField("_siteData", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(mapView,
                AssetDatabase.LoadAssetAtPath<CaptureSiteData>(
                    "Assets/Settings/Data/Models/CaptureSites/CaptureSiteData.asset"));
            MapLayout layout = new MapLayoutGenerator(settings, mapView.FeatureRadii).Generate(
                _project.Session.MapSize, _project.Session.Players, new System.Random(MAP_SEED), MAP_SEED);
            using (LifetimeScope.Enqueue(builder =>
            {
                if (!ReferenceEquals(builder.ApplicationOrigin, _battle)) return;
                builder.Register<MapSetup>(Lifetime.Singleton).AsImplementedInterfaces().WithParameter(layout);
                builder.RegisterInstance<IBattleStartupSequence>(startup);
            }))
                _battle.Build();
            MapModel map = _battle.Container.Resolve<MapModel>();
            Assert.That(repository.SaveCount, Is.Zero, "The real settings repository must stay outside this fixture.");
            Assert.That(startup.CallCount, Is.EqualTo(1));
            AssetLifetimeScope[] players = _battle.GetComponentsInChildren<AssetLifetimeScope>(true)
                .Where(scope => scope is HumanPlayerScope || scope is AiPlayerScope).ToArray();
            Assert.That(players.Length, Is.EqualTo(2));
            Assert.That(players.OfType<HumanPlayerScope>().Count(), Is.EqualTo(1));
            Assert.That(players.OfType<AiPlayerScope>().Count(), Is.EqualTo(1));
            PlanetComponent planet = _battle.Container.Resolve<PlanetFactory>().Create(
                _project.Session.PlanetType, _project.Session.MapSize, layout.PlanetPosition);
            PlanetScope planetScope = planet.GetComponentInParent<PlanetScope>();
            Assert.That(planetScope.Parent, Is.SameAs(_battle));
            Assert.That(planetScope.Assets, Is.SameAs(_battle.Assets));
            Assert.That(_battle.Assets, Is.Not.SameAs(_project.Assets), "The battle scope owns its own asset cache.");
            Assert.That(_battle.Container.Resolve<IAssetService>(), Is.SameAs(_battle.Assets));
            Assert.That(planetScope.View, Is.SameAs(planet));
            Assert.That(planetScope.Container.Resolve<PlanetData>(), Is.Not.Null);
            bool fog = (features & BattleFeatures.Fog) != 0;
            bool capture = (features & BattleFeatures.CaptureSites) != 0;
            Assert.That(_battle.Container.TryResolve(typeof(ICaptureSiteDirectory), out _), Is.EqualTo(capture));
            Assert.That(_battle.Container.TryResolve(typeof(CaptureSitesSystem), out _), Is.EqualTo(capture));
            Assert.That(_battle.Container.Resolve<IDockAccess>(),
                Is.TypeOf(capture ? typeof(CaptureSitesSystem) : typeof(NoDockAccess)));
            Assert.That(_battle.Container.Resolve<ReinforcementSpawnRule>(), Is.Not.Null);
            Assert.That(_battle.Container.Resolve<BattleOutcomeService>(), Is.Not.Null);
            Assert.That(_battle.Container.Resolve<IVisionService>(), Is.Not.Null);
            Assert.That(_battle.Container.TryResolve(typeof(FogOfWarSystem), out var fogSystem), Is.EqualTo(fog));
            Assert.That(_battle.Container.TryResolve(typeof(MiniMapFogMask), out var fogMask), Is.EqualTo(fog));
            var revealSteps = _battle.Container.Resolve<IReadOnlyList<IBattleRevealStep>>();
            var boundsListeners = _battle.Container.Resolve<IReadOnlyList<IMapBoundsListener>>();
            var overlays = _battle.Container.Resolve<IReadOnlyList<IMiniMapOverlaySource>>();
            Assert.That(revealSteps.OfType<FogOfWarSystem>(), Is.EquivalentTo(fog ? new[] { fogSystem } : Array.Empty<object>()));
            Assert.That(boundsListeners.OfType<FogOfWarSystem>(), Is.EquivalentTo(fog ? new[] { fogSystem } : Array.Empty<object>()));
            Assert.That(overlays, Is.EquivalentTo(fog ? new[] { fogMask } : Array.Empty<object>()));
            if (features != BattleFeatures.All && features != (BattleFeatures.All & ~BattleFeatures.SuperWeapons))
            {
                foreach (AssetLifetimeScope player in players)
                {
                    PlayerSlot slot = player.Container.Resolve<PlayerSlot>();
                    if (opponentRole != PlayerRole.WaveAttacker)
                    {
                        FactionRoster roster = player.Container.Resolve<FactionRoster>();
                        Assert.That(roster.DefendPlatforms.Count > 0, Is.EqualTo((features & BattleFeatures.DefendPlatforms) != 0));
                        Assert.That(roster.ResearchLines.Count > 0, Is.EqualTo((features & BattleFeatures.Research) != 0));
                    }
                    if (_project.Session.Battle.GetPlayer(slot.Id).OwnsStation)
                        Assert.That(_battle.Container.Resolve<IPlayerRegistry>().GetStationSpawner(slot.Id), Is.Not.Null);
                    if (opponentRole == PlayerRole.WaveAttacker && slot.IsAi)
                    {
                        Assert.That(player.Container.TryGetRegistration(typeof(FactionResearchModel), out _), Is.False);
                        Assert.That(player.Container.TryGetRegistration(typeof(EconomyModel), out _), Is.False);
                    }
                    ShipEntity ship = ShipView(player.Container.Resolve<ShipFactory>().Create(slot.Id, TestUnits.ARQUITENS,
                        layout.GetStationPosition(slot.Id)));
                    AssertEntity(ship, player, slot);
                }
                return;
            }
            List<EntityScope> shipScopes = new List<EntityScope>();
            ShipData sharedShipData = null;
            foreach (AssetLifetimeScope player in players)
            {
                Assert.That(player.Container.Resolve<FactionRoster>().SuperWeapons.Count == 0, Is.EqualTo(!superWeapons));
                Type superWeaponDriver = player is AiPlayerScope
                    ? typeof(EnemySuperWeaponController)
                    : typeof(SuperWeaponUiController);
                Assert.That(player.Container.TryGetRegistration(superWeaponDriver, out _), Is.EqualTo(superWeapons));
                Assert.That(player.Container.Resolve<IReadOnlyList<ILifecycleTickable>>()
                    .OfType<SuperWeaponCooldownService>().Count(), Is.EqualTo(superWeapons ? 1 : 0),
                    "Local humans and AI must each have exactly one simulation cooldown ticker.");
                PlayerSlot slot = player.Container.Resolve<PlayerSlot>();
                Vector3 origin = map.GetStationPosition(slot.Id);
                ShipEntity ship = ShipView(player.Container.Resolve<ShipFactory>().Create(slot.Id, TestUnits.ACCLAMATOR, origin));
                EntityScope shipScope = AssertEntity(ship, player, slot);
                shipScopes.Add(shipScope);
                ShipData data = shipScope.Container.Resolve<ShipData>();
                if (sharedShipData == null) sharedShipData = data;
                else Assert.That(data, Is.SameAs(sharedShipData), "Ship data is shared; runtime state belongs to its entity scope.");
                Assert.That(ship.EntityId, Is.EqualTo(shipScope.Container.Resolve<IEntity>().Id));
                AssertVoiceCapability(shipScope, slot);
                AssertDecoratedHealth(shipScope, data);
                AssertRepairable(shipScope, true);
                SquadronType squadronType = player.Container.Resolve<FactionRoster>().Squadrons.Keys.OrderBy(type => type).First();
                _battle.Container.Resolve<FighterPoseBatch>().PostTick();
                Squadron squadron = player.Container.Resolve<SquadronFactory>().Create(
                    slot.Id, squadronType, origin + Vector3.right * 100f, Quaternion.identity);
                EntityScope squadronScope = AssertEntity(squadron, player, slot);
                Assert.That(squadronScope.Container.Resolve<IEntity>().GetFacade<ISquadronFacade>(), Is.SameAs(squadron));
                AssertRepairable(squadronScope, false);
                AssertVoiceCapability(squadronScope, slot);
                int[] poseSlots = AssertFightersBank(squadron);
                AssertPoolRoundTrip(squadron, squadronScope, origin + Vector3.right * 150f);
                Assert.That(AssertFightersBank(squadron), Is.EquivalentTo(poseSlots),
                    "Respawn reuses the released pose slots instead of registering fighters twice.");
                EntityScope station = AssertEntity(player.Container.Resolve<SpaceStationFactory>()
                    .Create(slot.Id, slot.Faction, origin + Vector3.forward * 150f), player, slot);
                AssertDecoratedHealth(station, station.Container.Resolve<SpaceStationData>().ComponentData);
                AssertRepairable(station, true);
                EntityScope mining = AssertEntity(player.Container.Resolve<MiningFacilityFactory>()
                    .Create(slot.Id, TestMiningFacilities.COMMON_MINER, origin + Vector3.forward * 200f), player, slot);
                AssertDecoratedHealth(mining, mining.Container.Resolve<MiningFacilityData>().ComponentData);
                AssertRepairable(mining, true);
                EntityScope asteroidMining = AssertEntity(player.Container.Resolve<MiningFacilityFactory>()
                    .Create(slot.Id, TestMiningFacilities.ASTEROID_MINER, origin + Vector3.forward * 250f), player, slot);
                AssertDecoratedHealth(asteroidMining, asteroidMining.Container.Resolve<MiningFacilityData>().ComponentData);
                EntityScope platform = AssertEntity(player.Container.Resolve<DefendPlatformFactory>()
                    .Create(slot.Id, TestDefendPlatforms.XQ6, origin + Vector3.forward * 300f), player, slot);
                AssertDecoratedHealth(platform, platform.Container.Resolve<DefendPlatformData>().ComponentData);
                AssertRepairable(platform, true);
                Assert.That(platform.Container.Resolve<IEntity>().TryGetFacade(out IRepairSourceFacade _), Is.False,
                    "The armed XQ6 leaves repairs to the XQ6 repair platform.");
                EntityScope repairPlatform = AssertEntity(player.Container.Resolve<DefendPlatformFactory>()
                    .Create(slot.Id, TestDefendPlatforms.XQ6_REPAIR, origin + Vector3.forward * 325f), player, slot);
                DefendPlatformData repairPlatformData = repairPlatform.Container.Resolve<DefendPlatformData>();
                AssertDecoratedHealth(repairPlatform, repairPlatformData.ComponentData);
                AssertRepairable(repairPlatform, true);
                Assert.That(repairPlatform.Container.Resolve<IEntity>().TryGetFacade(out IRepairSourceFacade platformRepair), Is.True,
                    "The XQ6 repair platform repairs allies like the repair satellite.");
                Assert.That(platformRepair.Profile, Is.SameAs(repairPlatformData.RepairProfile));
                EntityScope asteroidPlatform = AssertEntity(player.Container.Resolve<DefendPlatformFactory>()
                    .Create(slot.Id, TestDefendPlatforms.BATTLE_ASTEROID, origin + Vector3.forward * 350f), player, slot);
                AssertDecoratedHealth(asteroidPlatform, asteroidPlatform.Container.Resolve<DefendPlatformData>().ComponentData);
                foreach (DefendPlatformType type in new[] { TestDefendPlatforms.QUAD_LASER_SATELLITE,
                    TestDefendPlatforms.TURBOLASER_SATELLITE, TestDefendPlatforms.ION_SATELLITE,
                    TestDefendPlatforms.MASS_DRIVER_SATELLITE, TestDefendPlatforms.MISSILE_SATELLITE })
                {
                    EntityScope satellite = AssertEntity(player.Container.Resolve<DefendPlatformFactory>()
                        .Create(slot.Id, type, origin + Vector3.forward * (400f + (int)type * 30f)), player, slot);
                    AssertDecoratedHealth(satellite, satellite.Container.Resolve<DefendPlatformData>().ComponentData);
                    Assert.That(satellite.Container.Resolve<HealthModel>().HardPointModels.Length, Is.EqualTo(6));
                    Assert.That(satellite.Container.Resolve<DefendPlatformType>(), Is.EqualTo(type));
                    AssertRepairable(satellite, true);
                    Assert.That(satellite.Container.Resolve<IEntity>().TryGetFacade(out IRepairSourceFacade _), Is.False,
                        "Only data with a repair profile repairs.");
                }
                EntityScope repairSatellite = AssertEntity(player.Container.Resolve<DefendPlatformFactory>()
                    .Create(slot.Id, TestDefendPlatforms.REPAIR_SATELLITE,
                        origin + Vector3.forward * (400f + (int)TestDefendPlatforms.REPAIR_SATELLITE * 30f)), player, slot);
                DefendPlatformData repairData = repairSatellite.Container.Resolve<DefendPlatformData>();
                AssertDecoratedHealth(repairSatellite, repairData.ComponentData);
                AssertRepairable(repairSatellite, true);
                Assert.That(repairSatellite.Container.Resolve<IEntity>().TryGetFacade(out IRepairSourceFacade repairSource), Is.True);
                Assert.That(repairSource.Profile, Is.SameAs(repairData.RepairProfile));
            }
            Assert.That(_entityIds.Count, Is.EqualTo(28));
            CombatModifiers first = shipScopes[0].Container.Resolve<CombatModifiers>();
            CombatModifiers second = shipScopes[1].Container.Resolve<CombatModifiers>();
            first.SetCloaked(true);
            Assert.That(first.IsCloaked, Is.True);
            Assert.That(second.IsCloaked, Is.False, "A different owner must not share mutable entity state.");
            first.SetCloaked(false);
            AssertPlayerOwnershipTeardown(players);
        }

// W8-d lock-in: unit and structure death handlers fire on death only, never on teardown, and the second
        // station frees its slot before the station-lost bookkeeping runs.
        [Test, Category("Economy")]
        public void DeathEvents_PlacedHumanShipFreesCapacityOnDeathButNotOnTeardown()
        {
            DeathEventBattle battle = BuildDeathEventBattle();
            var placements = battle.Human.Container.Resolve<ReinforcementPlacementFactory>();
            var reinforcements = battle.Human.Container.Resolve<ReinforcementModel>();
            ShipType shipType = battle.HumanRoster.Ships.Keys.OrderBy(type => type).First();
            ShipUnitRequest request = battle.Requests.ConstructUnitRequest(battle.HumanRoster.Ships[shipType], shipType);

            // A produced ship reaches the reserve before it is placed.
            battle.Human.Container.Resolve<ReinforcementDeployment>().Add(request);
            int empty = reinforcements.CurrentUnitCapacity;
            IEntity first = SpawnThroughPlacement(placements, request, battle.Home + Vector3.right * 300f);
            int deployed = reinforcements.CurrentUnitCapacity;
            Assert.That(deployed, Is.GreaterThan(empty), "A placed ship counts against unit capacity.");
            KillEntity(first);
            Assert.That(reinforcements.CurrentUnitCapacity, Is.EqualTo(empty), "A dead ship frees its capacity.");

            SpawnThroughPlacement(placements, request, battle.Home + Vector3.left * 300f);
            Assert.That(reinforcements.CurrentUnitCapacity, Is.EqualTo(deployed));
            DisposeRoot(_battle);
            Assert.That(reinforcements.CurrentUnitCapacity, Is.EqualTo(deployed), "Battle teardown is not a death.");
        }

        [Test, Category("EnemyAi")]
        public void DeathEvents_AdoptedAiShipReleasesItsReservationOnDeath()
        {
            DeathEventBattle battle = BuildDeathEventBattle();
            var production = battle.Ai.Container.Resolve<EnemyProductionService>();
            var limits = battle.Ai.Container.Resolve<EnemyUnitLimitModel>();
            ShipType shipType = battle.AiRoster.Ships.Keys.OrderBy(type => type).First();
            var request = battle.Ai.Container.Resolve<IUnitRequestFactory>()
                .ConstructUnitRequest(battle.AiRoster.Ships[shipType], shipType);
            IEntity ship = battle.Ai.Container.Resolve<ShipFactory>()
                .Create(battle.AiSlot.Id, shipType, battle.AiHome + Vector3.right * 300f);
            production.AdoptShip(ship, request);
            int reserved = limits.CurrentUnitCapacity;
            int releases = limits.ReleaseVersion;

            KillEntity(ship);

            Assert.That(limits.ReleaseVersion, Is.GreaterThan(releases), "The AI ship's reservation is released.");
            Assert.That(limits.CurrentUnitCapacity, Is.LessThanOrEqualTo(reserved));
        }

        [Test, Category("Capture")]
        public void DeathEvents_SiteFacilityFreesItsSiteOnDeathOnly()
        {
            DeathEventBattle battle = BuildDeathEventBattle();
            var builder = battle.Human.Container.Resolve<SiteFacilityBuilder>();
            int minesFreed = 0;
            int asteroidsFreed = 0;
            long mineId = builder.Build(SiteFacilityType.Mining, battle.Home + Vector3.forward * 300f,
                () => minesFreed++, _ => { });
            long asteroidId = builder.Build(SiteFacilityType.BattleAsteroid, battle.Home + Vector3.back * 300f,
                () => asteroidsFreed++, _ => { });

            KillEntity(battle.Locator.GetEntity(mineId));
            Assert.That(minesFreed, Is.EqualTo(1), "A destroyed site mine frees its site once.");

            // Takeover shape: the old facility's scope is torn down, then its model takes a late hit.
            IEntity asteroid = battle.Locator.GetEntity(asteroidId);
            HealthModel health = ScopeOf(asteroid).Container.Resolve<HealthModel>();
            ScopeOf(asteroid).DisposeCore();
            LogAssert.ignoreFailingMessages = true;
            health.Kill();
            Assert.That(asteroidsFreed, Is.Zero, "A torn-down facility never frees the site again.");
        }

        [Test, Category("Economy")]
        public void DeathEvents_PlacedHumanPlatformFreesItsStructureSlotOnDeath()
        {
            DeathEventBattle battle = BuildDeathEventBattle();
            var placements = battle.Human.Container.Resolve<ReinforcementPlacementFactory>();
            ProductionModel faction = battle.Human.Container.Resolve<ProductionModel>();
            DefendPlatformType platformType = battle.HumanRoster.DefendPlatforms
                .Where(entry => entry.Value.MaxCount > 0).Select(entry => entry.Key).OrderBy(type => type).First();
            DefendPlatformUnitRequest request = (DefendPlatformUnitRequest)battle.Requests.ConstructUnitRequest(
                battle.HumanRoster.DefendPlatforms[platformType], platformType);
            for (int i = 0; i < request.FactionData.MaxCount; i++) faction.ReserveStructure(request);
            Assert.That(faction.IsUnitLimitReached(request), Is.True);

            IEntity platform = SpawnThroughPlacement(placements, request, battle.Home + Vector3.right * 300f);
            KillEntity(platform);

            Assert.That(faction.IsUnitLimitReached(request), Is.False, "A dead platform frees its slot.");
        }

        [Test, Category("Economy")]
        public void DeathEvents_HumanSecondStationFreesItsSlotBeforeTheStationLossIsRecorded()
        {
            DeathEventBattle battle = BuildDeathEventBattle();
            var placements = battle.Human.Container.Resolve<ReinforcementPlacementFactory>();
            ProductionModel faction = battle.Human.Container.Resolve<ProductionModel>();
            var secondStation = battle.Human.Container.Resolve<SecondStationLevelModel>();
            var levels = battle.Human.Container.Resolve<StationLevelData>();
            var request = new SecondStationUnitRequest(levels.GetSecondStationFactionData(battle.HumanSlot.Faction));
            faction.ReserveStructure(request);
            IEntity station = SpawnThroughPlacement(placements, request, battle.Home + Vector3.right * 600f);
            Assert.That(secondStation.IsBuilt, Is.True);
            bool? slotFreeWhenLost = null;
            secondStation.BuiltChanged += built =>
            {
                if (!built) slotFreeWhenLost = !faction.IsUnitLimitReached(request);
            };

            KillEntity(station);

            Assert.That(slotFreeWhenLost, Is.True, "The slot is released before the station loss is handled.");
        }

        [Test, Category("EnemyAi")]
        public void DeathEvents_AiSecondStationReleasesItsReservationBeforeTheStationLossIsRecorded()
        {
            DeathEventBattle battle = BuildDeathEventBattle();
            var production = battle.Ai.Container.Resolve<EnemyProductionService>();
            var limits = battle.Ai.Container.Resolve<EnemyUnitLimitModel>();
            var secondStation = battle.Ai.Container.Resolve<SecondStationLevelModel>();
            var levels = battle.Ai.Container.Resolve<StationLevelData>();
            var request = new SecondStationUnitRequest(levels.GetSecondStationFactionData(battle.AiSlot.Faction));
            IEntity station = battle.Ai.Container.Resolve<SpaceStationFactory>()
                .CreateSecond(battle.AiSlot.Id, battle.AiSlot.Faction, battle.AiHome + Vector3.right * 600f);
            production.AdoptSecondStation(station, request);
            Assert.That(secondStation.IsBuilt, Is.True);
            int releases = limits.ReleaseVersion;
            bool? releasedWhenLost = null;
            secondStation.BuiltChanged += built =>
            {
                if (!built) releasedWhenLost = limits.ReleaseVersion > releases;
            };

            KillEntity(battle.Locator.Entities.Single(entity =>
                entity.Owner == battle.AiSlot.Id && entity.TryGetFacade(out ISecondStationFacade _)));

            Assert.That(releasedWhenLost, Is.True, "The reservation is released before the station loss is handled.");
        }

        private sealed class DeathEventBattle
        {
            public HumanPlayerScope Human;
            public AiPlayerScope Ai;
            public PlayerSlot HumanSlot;
            public PlayerSlot AiSlot;
            public FactionRoster HumanRoster;
            public FactionRoster AiRoster;
            public IUnitRequestFactory Requests;
            public IEntityLocator Locator;
            public Vector3 Home;
            public Vector3 AiHome;
        }

        private DeathEventBattle BuildDeathEventBattle()
        {
            BuildSaveProject();
            MapLayout layout;
            using (LifetimeScope.Enqueue(builder =>
            {
                if (!ReferenceEquals(builder.ApplicationOrigin, _battle)) return;
                var effects = new StationDeathEffectsStub();
                builder.RegisterInstance<IUnitExplosionService>(effects);
                builder.RegisterInstance<IUnitWreckService>(effects);
            })) layout = BuildSaveBattle();
            var battle = new DeathEventBattle
            {
                Human = _battle.GetComponentsInChildren<HumanPlayerScope>(true).Single(),
                Ai = _battle.GetComponentsInChildren<AiPlayerScope>(true).Single(),
                Locator = _battle.Container.Resolve<IEntityLocator>()
            };
            battle.HumanSlot = battle.Human.Container.Resolve<PlayerSlot>();
            battle.AiSlot = battle.Ai.Container.Resolve<PlayerSlot>();
            battle.HumanRoster = battle.Human.Container.Resolve<FactionRoster>();
            battle.AiRoster = battle.Ai.Container.Resolve<FactionRoster>();
            battle.Requests = battle.Human.Container.Resolve<IUnitRequestFactory>();
            battle.Home = layout.GetStationPosition(battle.HumanSlot.Id);
            battle.AiHome = layout.GetStationPosition(battle.AiSlot.Id);
            battle.Human.Container.Resolve<SpaceStationFactory>().Create(battle.HumanSlot.Id, battle.HumanSlot.Faction, battle.Home);
            battle.Ai.Container.Resolve<SpaceStationFactory>().Create(battle.AiSlot.Id, battle.AiSlot.Faction, battle.AiHome);
            return battle;
        }

        private IEntity SpawnThroughPlacement(ReinforcementPlacementFactory placements, UnitRequest request, Vector3 position)
        {
            IEntityLocator locator = _battle.Container.Resolve<IEntityLocator>();
            var before = new HashSet<IEntity>(locator.Entities);
            Assert.That(placements.TryCreate(request, out IReinforcementPlacement placement), Is.True);
            placement.Spawn(position, Quaternion.identity);
            return locator.Entities.Single(entity => !before.Contains(entity));
        }

        private static ShipEntity ShipView(IEntity entity) => ScopeOf(entity).Container.Resolve<ShipEntity>();

        private static EntityScope ScopeOf(IEntity entity) =>
            entity.GetFacade<IEntityTransformFacade>().Transform.parent.GetComponent<EntityScope>();

        private static void KillEntity(IEntity entity)
        {
            // Unit release schedules Unity's runtime-only Destroy call.
            LogAssert.ignoreFailingMessages = true;
            ScopeOf(entity).Container.Resolve<HealthModel>().Kill();
        }

        private static void DisposeRoot(LifetimeScope scope)
        {
            if (scope == null) return;
            try { scope.DisposeCore(); }
            finally { Object.DestroyImmediate(scope.gameObject); }
        }

        private void AssertPlayerOwnershipTeardown(AssetLifetimeScope[] players)
        {
            IEntityLocator entities = _battle.Container.Resolve<IEntityLocator>();
            EntityScopeOwnership[] owners = players.Select(player => player.Container.Resolve<EntityScopeOwnership>()).ToArray();
            EntityScope[][] children = players.Select(player => player.GetComponentsInChildren<EntityScope>(true)).ToArray();
            PlayerSlot[] slots = players.Select(player => player.Container.Resolve<PlayerSlot>()).ToArray();
            for (int index = 0; index < players.Length; index++)
            {
                Assert.That(owners[index].Count, Is.EqualTo(children[index].Length));
                Assert.That(children[index].Length, Is.GreaterThanOrEqualTo(7), "Active and pooled scopes belong to the player.");
                players[index].DisposeCore();
                Assert.That(owners[index].Count, Is.Zero);
                foreach (EntityScope child in children[index])
                    Assert.That(child.Container, Is.Null, "Entity scopes close before player services leave the battle.");
                Assert.That(entities.Entities.Any(entity => entity.Owner == slots[index].Id), Is.False);
                Assert.That(_battle.Container.Resolve<IEntityLocator>(), Is.SameAs(entities));
                if (index + 1 < players.Length)
                {
                    Assert.That(owners[index + 1].Count, Is.EqualTo(children[index + 1].Length));
                    Assert.That(children[index + 1].All(child => child.Container != null), Is.True);
                    Assert.That(entities.Entities.Any(entity => entity.Owner == slots[index + 1].Id), Is.True);
                }
            }
        }

        private void BuildSaveProject(BattleDefinition battle = null)
        {
            _project = InstantiateScope<ProjectScope>(PROJECT_PREFAB_PATH);
            using (LifetimeScope.EnqueueParent(null))
            using (LifetimeScope.Enqueue(builder =>
            {
                if (ReferenceEquals(builder.ApplicationOrigin, _project))
                    builder.RegisterInstance<ISettingsRepository>(new MemorySettings());
            })) _project.Build();
            _project.Session.Battle = battle ?? SkirmishPreset.Create(TestPlayers.CreateDuel().Players,
                _project.Session.PlanetType, MapSize.Small, _project.Session.VictoryCondition, 1000f, true,
                BattleRuleset.Standard, 0, dockLimit: 0).Build();
        }

        /// <summary>Builds a battle scope for the project's battle; called again, it stands in for the scene a load rebuilds.</summary>
        private MapLayout BuildSaveBattle()
        {
            // The scope prefab must not build itself on instantiation.
            _root.SetActive(false);
            _battle = InstantiateScope<BattleScope>(SKIRMISH_PREFAB_PATH);
            _battle.parentReference.Object = _project;
            _root.SetActive(true);
            var authored = new SerializedObject(_battle);
            authored.FindProperty("reinforcementZoneData").objectReferenceValue = AssetDatabase.GetDependencies(BATTLE_SCENE_PATH)
                .Select(AssetDatabase.LoadAssetAtPath<ReinforcementZoneData>).Single(data => data != null);
            authored.ApplyModifiedPropertiesWithoutUndo();
            var settings = (MapGenerationSettings)authored.FindProperty("settings").objectReferenceValue;
            var mapView = (BattleMapBuilder)authored.FindProperty("mapLayoutView").objectReferenceValue;
            typeof(BattleMapBuilder).GetField("_siteData", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(mapView,
                AssetDatabase.LoadAssetAtPath<CaptureSiteData>(
                    "Assets/Settings/Data/Models/CaptureSites/CaptureSiteData.asset"));
            MapLayout layout = _project.Session.Battle.Map.Type == MapType.Survival
                ? new SurvivalLayoutGenerator(settings, mapView.FeatureRadii).Generate(_project.Session.Battle)
                : new MapLayoutGenerator(settings, mapView.FeatureRadii).Generate(
                    _project.Session.MapSize, _project.Session.Players, new System.Random(MAP_SEED), MAP_SEED);
            using (LifetimeScope.Enqueue(builder =>
            {
                if (!ReferenceEquals(builder.ApplicationOrigin, _battle)) return;
                builder.Register<MapSetup>(Lifetime.Singleton).AsImplementedInterfaces().WithParameter(layout);
                builder.RegisterInstance<IBattleStartupSequence>(new CompletedStartup());
            })) _battle.Build();
            return layout;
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
                project.Install(new ProjectAssetBootstrap(project.Session, PlanetTestAssets.LoadCatalog()));
            return scope;
        }

        private EntityScope AssertEntity(EntityView view, AssetLifetimeScope player, PlayerSlot slot)
        {
            EntityScope scope = view.transform.parent.GetComponent<EntityScope>();
            Assert.That(scope, Is.Not.Null, view.name);
            Assert.That(scope.Parent, Is.SameAs(player));
            Assert.That(scope.Assets, Is.SameAs(_battle.Assets));
            Assert.That(scope.Container.Resolve<PlayerId>(), Is.EqualTo(slot.Id));
            IEntity entity = scope.Container.Resolve<IEntity>();
            Assert.That(entity.Owner, Is.EqualTo(slot.Id));
            Assert.That(_entityIds.Add(entity.Id), Is.True, "Each new entity needs one unique identity.");
            Assert.That(_battle.Container.Resolve<IEntityLocator>().GetEntity(entity.Id), Is.SameAs(entity));
            Assert.That(scope.Container.Resolve<Transform>(EntityBindType.ViewTransform), Is.SameAs(view.transform));
            Assert.That(entity.GetFacade<IEntityTransformFacade>().Transform, Is.SameAs(view.transform));
            Assert.That(entity.Status, Is.SameAs(scope.Container.Resolve<IHealthModelObserver>()));
            Assert.That(entity.Status.HasUnits, Is.True);
            Assert.That(_health.Add(entity.Health()), Is.True, "Health belongs to the newly created entity.");
            Assert.That(_modifiers.Add(scope.Container.Resolve<CombatModifiers>()), Is.True);
            Assert.That(scope.Container.Resolve<ContainerLocal<IReadOnlyList<IMonoComponent>>>().Value.Count,
                Is.GreaterThan(0));
            Assert.That(view.gameObject.activeSelf, Is.True);
            return scope;
        }

        private EntityScope AssertEntity(IEntity entity, AssetLifetimeScope player, PlayerSlot slot) =>
            AssertEntity(entity.GetFacade<IEntityTransformFacade>().Transform.GetComponent<EntityView>(), player, slot);

        private static void AssertVoiceCapability(EntityScope scope, PlayerSlot owner) =>
            Assert.That(scope.Container.Resolve<ContainerLocal<IReadOnlyList<IAudioDialogShipComponent>>>().Value.Count,
                Is.EqualTo(owner.IsAi ? 0 : 1));

        private static void AssertRepairable(EntityScope scope, bool repairable)
        {
            Assert.That(scope.Container.Resolve<IEntity>().TryGetFacade(out IRepairableFacade _), Is.EqualTo(repairable),
                "Ships and structures are repair targets; squadrons are not.");
        }

        private static void AssertDecoratedHealth(EntityScope scope, IHealthData baseData)
        {
            IHealthData decorated = scope.Container.Resolve<IHealthData>();
            Assert.That(decorated, Is.TypeOf<ResearchHealthData>());
            Assert.That(decorated.ShipClass, Is.EqualTo(baseData.ShipClass), "The decoration wraps the entity's own data.");
            Assert.That(decorated.HardPointHealth, Is.SameAs(baseData.HardPointHealth));
            Assert.That(scope.Container.Resolve<HealthModel>(), Is.Not.Null);
        }

        private void AssertPoolRoundTrip(Squadron squadron, EntityScope scope, Vector3 position)
        {
            IEntity entity = scope.Container.Resolve<IEntity>();
            IObjectResolver container = scope.Container;
            LifecycleTickGate gate = container.Resolve<LifecycleTickGate>();
            IReadOnlyList<ILifecycleInitializable> callbacks =
                container.Resolve<ContainerLocal<IReadOnlyList<ILifecycleInitializable>>>().Value;
            int callbackCount = callbacks.Count;
            FighterPoseBatch poses = _battle.Container.Resolve<FighterPoseBatch>();
            poses.PostTick();
            squadron.Stow();
            Assert.That(scope.gameObject.activeSelf, Is.False);
            Assert.That(gate.IsTicking, Is.False);
            Assert.That(_battle.Container.Resolve<IEntityLocator>().TryGetEntity(entity.Id, out _), Is.False);
            position.y = container.Resolve<SquadronData>().Height;
            poses.PostTick();
            squadron.Respawn(position, Quaternion.Euler(0f, 40f, 0f));
            Assert.That(scope.Container, Is.SameAs(container), "Pool reuse retains the built child scope.");
            Assert.That(scope.gameObject.activeSelf, Is.True);
            Assert.That(gate.IsTicking, Is.True);
            Assert.That(_battle.Container.Resolve<IEntityLocator>().GetEntity(entity.Id), Is.SameAs(entity));
            Assert.That(entity.Status.HasUnits, Is.True);
            Assert.That(entity.Health().HardPointModels.All(unit => !unit.IsDestroyed), Is.True);
            Assert.That(callbacks.Count, Is.EqualTo(callbackCount));
            Assert.That(entity.GetFacade<IAbilityCasterFacade>().Entity, Is.SameAs(entity));
        }

        // A fresh squadron initializes while inactive; its pose batch slots must already hold the authored rest.
        private int[] AssertFightersBank(Squadron squadron)
        {
            const float BANK = 30f;
            SquadronFlightComponent flight = squadron.Bindings.SquadronFlight;
            List<FighterHardPoint> fighters = (List<FighterHardPoint>)typeof(SquadronFlightComponent)
                .GetField("fighters", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .GetValue(flight);
            int[] slots = (int[])typeof(SquadronFlightComponent)
                .GetField("_poseSlots", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .GetValue(flight);
            FighterPoseBatch poses = _battle.Container.Resolve<FighterPoseBatch>();
            Assert.That(typeof(SquadronFlightComponent)
                .GetField("_poseBatch", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .GetValue(flight), Is.SameAs(poses));
            Unity.Collections.NativeArray<FighterPose> registeredPoses =
                (Unity.Collections.NativeArray<FighterPose>)typeof(FighterPoseBatch)
                    .GetField("_poses", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .GetValue(poses);
            UnityEngine.Jobs.TransformAccessArray registeredBodies =
                (UnityEngine.Jobs.TransformAccessArray)typeof(FighterPoseBatch)
                    .GetField("_bodies", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .GetValue(poses);
            Assert.That(slots.Length, Is.EqualTo(fighters.Count));
            Assert.That(slots.Distinct().Count(), Is.EqualTo(slots.Length));
            for (int i = 0; i < fighters.Count; i++)
            {
                Quaternion rest = fighters[i].BodyRestRotation;
                Assert.That(Quaternion.Dot(rest, rest), Is.EqualTo(1f).Within(0.001f), fighters[i].name);
                Assert.That(registeredBodies[slots[i]], Is.SameAs(fighters[i].Body), fighters[i].name);
                Assert.That(Quaternion.Angle(registeredPoses[slots[i]].BodyRestRotation, rest),
                    Is.LessThan(0.01f), $"{fighters[i].name}: batch registration preserves the authored rest.");
                poses.Set(slots[i], fighters[i].Position, Vector3.forward, BANK);
            }
            poses.LateTick();
            foreach (FighterHardPoint fighter in fighters)
                Assert.That(Quaternion.Angle(fighter.Body.localRotation,
                    Quaternion.AngleAxis(BANK, Vector3.forward) * fighter.BodyRestRotation), Is.LessThan(0.01f), fighter.name);
            return slots;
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
                typeof(HealthOverlayView).GetMethod("Awake",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .Invoke(_healthOverlay, null);
            }
        }

        private sealed class MemorySettings : ISettingsRepository
        {
            public int SaveCount { get; private set; }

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

            public void Save(SettingsData data) => SaveCount++;
        }

        private sealed class CompletedStartup : IBattleStartupSequence
        {
            public int CallCount { get; private set; }

            public Awaitable RunAsync(CancellationToken cancellationToken)
            {
                CallCount++;
                AwaitableCompletionSource completion = new AwaitableCompletionSource();
                completion.SetResult();
                return completion.Awaitable;
            }

            public Awaitable FinishInBattleAsync(CancellationToken cancellationToken)
            {
                AwaitableCompletionSource completion = new AwaitableCompletionSource();
                completion.SetResult();
                return completion.Awaitable;
            }
        }
    }
}
