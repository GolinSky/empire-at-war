using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Core;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Platform.Analytics;
using EmpireAtWar.Platform.Assets;
using EmpireAtWar.Platform.Audio;
using EmpireAtWar.Platform.Camera;
using EmpireAtWar.Platform.Diagnostics;
using EmpireAtWar.Platform.Graphics;
using EmpireAtWar.Platform.Input;
using EmpireAtWar.Platform.Networking;
using EmpireAtWar.Platform.Saves;
using EmpireAtWar.Ui.Base;
using EmpireAtWar.Ui.Hud.CoreGame;
using EmpireAtWar.Ui.Hud.Flow;
using EmpireAtWar.Ui.Hud.Map;
using EmpireAtWar.Ui.Hud.Orders;
using EmpireAtWar.Ui.Hud.PerformanceOverlay;
using EmpireAtWar.Ui.Hud.Shared;
using EmpireAtWar.Ui.Hud.ShipSelection;
using EmpireAtWar.Ui.Hud.UnitOverlays;
using EmpireAtWar.Ui.Menu;
using EmpireAtWar.Ui.Menu.Settings;
using UnityEngine;
using Unity.Profiling;
using global::VContainer;
using global::VContainer.Unity;

namespace EmpireAtWar.Composition
{
    public sealed class BattleScope : AssetLifetimeScope
    {
        private static readonly ProfilerMarker CONFIGURE_MARKER = new ProfilerMarker("BattleScope.Configure");
        [SerializeField] private FogOfWarSystem fogOfWarSystem;
        [SerializeField] private SpawnAreaOverlay spawnAreaOverlay;
        [SerializeField] private ReinforcementZoneData reinforcementZoneData;
        [SerializeField] private UnitOrderSettings unitOrderSettings;
        [SerializeField] private TacticalMarkerSettings tacticalMarkerSettings;
        [SerializeField] private TeamColorPalette teamColorPalette;
        [SerializeField] private UnitHighlightSettings unitHighlightSettings;
        [SerializeField] private HullDamageSettings hullDamageSettings;
        [SerializeField] private ExplosionVfx fighterExplosion;
        [SerializeField] private ExplosionVfx hardPointExplosion;
        [Tooltip("Hull hit blast variants; all are pooled and played in turn.")]
        [SerializeField] private ExplosionVfx[] hullScorchBlasts;
        [SerializeField] private HullBlastLimits hullBlastLimits = new HullBlastLimits();
        [SerializeField] private ExplosionVfx muzzleBlast;
        [SerializeField] private FiringHazeVfx firingHaze;
        [SerializeField] private ImpactVfx impactEffectPrefab;
        [SerializeField] private UnitExplosionVfx unitExplosionPrefab;
        [SerializeField] private UnitExplosionVfx orbitalHitExplosionPrefab;
        [SerializeField] private ShockwaveVfx unitShockwavePrefab;
        [SerializeField] private Material rangeDebugLineMaterial;
        [SerializeField] private Material battleMarkerIconMaterial;
        [SerializeField] private Material battleMarkerFrameMaterial;
        [SerializeField] private ShipSfxData shipSfxData;
        [SerializeField] private InterfaceSfxData interfaceSfxData;
        [SerializeField] private ShipAmbienceData shipAmbienceData;
        [SerializeField] private ShipSfxSources shipSfxSourcesPrefab;
        [SerializeField] private CameraService cameraService;
        [SerializeField] private MapGenerationSettings settings;
        [SerializeField] private BattleMapBuilder mapLayoutView;
        [SerializeField] private HazardEntryCueSpawner hazardEffectsView;
        [SerializeField] private ReinforcementZonesSystem reinforcementZonesSystem;
        [SerializeField] private CaptureSitesSystem captureSitesSystem;
        [SerializeField] private BattleAtmosphere atmosphereView;

        private MiniMapData _miniMapData;

        public FactionCatalog Factions { get; private set; }
        public BattleDefinition Battle { get; private set; }
        public BattleModules Modules { get; private set; }

        protected override void Awake()
        {
            try
            {
                base.Awake();
            }
            catch when (Parent != null)
            {
                // BattleStartupSequence ends the loading frame pacing, and a scope that failed to build never runs it.
                Parent.Container.Resolve<ILoadingFramePacing>().EndLoading();
                throw;
            }
        }

        protected override void Configure(IContainerBuilder builder)
        {
            // Registration order is lifecycle order for ties (OrderedLifecycleCoordinator); every call below keeps
            // its pre-W5-j position. BattleScopeTickOrderSnapshotTests pins Tick, PostTick and LateTick.
            using var configureSample = CONFIGURE_MARKER.Auto();
            base.Configure(builder);
            CachedAssetService assets = Application.isPlaying
                ? ((ProjectScope)Parent).BattlePreloader.TakeAssets()
                : new CachedAssetService(((ProjectScope)Parent).AssetLoader);
            OwnAssets(assets);
            builder.RegisterInstance(Assets);
            Battle = ((ProjectScope)Parent).Session.Battle;
            builder.RegisterInstance(Battle);
            Modules = new BattleModules(Battle, new SuperWeaponsModule(Assets), new EconomyModule(Assets),
                new CaptureSitesModule(Assets, captureSitesSystem), new FogModule(fogOfWarSystem));
            Modules.ConfigureBattle(builder);
            PlayerRegistrations.RegisterRoster(builder, ((ProjectScope)Parent).Session.Players, teamColorPalette);
            OrdersRegistrations.RegisterHighlight(builder, unitHighlightSettings);
            HealthRegistrations.RegisterHullDamage(builder, hullDamageSettings);
            builder.Register<PlayerColors>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            EnemyAiRegistrations.Register(builder, Assets);
            Factions = Assets.Load<FactionCatalog>(nameof(FactionCatalog));
            builder.RegisterInstance(Factions).AsImplementedInterfaces().AsSelf();
            AssetRegistrations.RegisterShared<UnitCatalog>(builder, Assets);
            builder.Register<PlayerScopeBootstrap>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<PlayerFactoryLookup>(Lifetime.Singleton);
            TooltipRegistrations.Register(builder, Assets);
            builder.RegisterInstance(reinforcementZoneData);
            OrdersRegistrations.RegisterMarkersAndOrders(builder, unitOrderSettings, tacticalMarkerSettings);
            OnlineMatchService online = Parent.Container.Resolve<OnlineMatchService>();
            NetworkBattleRegistrations.Register(builder, online, transform);
            OrdersRegistrations.RegisterPlayerInput(builder);
            HudRegistrations.RegisterUnitOverlays(builder, Assets, transform);
            // Mode services keep their entry-point order: after the player scopes, before the battle UI.
            BattleModes.Create(Battle, Assets, online).ConfigureBattle(builder);
            FlowRegistrations.RegisterOutcomeAndSaves(builder);
            UiRegistrations.Register(builder, Assets, transform);
            BattleNotificationRegistrations.Register(builder, Battle);
            HudRegistrations.RegisterFadeAndPerformance(builder);
            EntityRegistrations.RegisterRegistries(builder);
            HudRegistrations.RegisterSettingsAndPauseMenu(builder);
            AbilityRegistrations.Register(builder, Assets, cameraService.SceneCamera, Battle.IsPlayerMatch);
            HudRegistrations.RegisterShipUi(builder);
            EntityRegistrations.RegisterSpawning(builder, Assets, Battle);
            _miniMapData = HudRegistrations.RegisterMiniMapAndMarkers(builder, Assets, Battle.IsPlayerMatch);
            builder.Register<BattleStartupSequence>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<BattleAssetWarmup>(Lifetime.Singleton).AsImplementedInterfaces().WithParameter(assets);
            builder.Register<BattleOrchestrator>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<SkirmishFlowSubscriptions>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
#if !UNITY_EDITOR
            builder.Register<BattleCrashContextTracker>(Lifetime.Singleton).AsImplementedInterfaces();
#endif
            // Simulations are a balance tool, not matches players play.
            if (Battle.IsPlayerMatch)
            {
                builder.Register<MatchAnalyticsTracker>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
                builder.Register<PerformanceAnalyticsSampler>(Lifetime.Singleton).AsImplementedInterfaces();
            }
            HudRegistrations.RegisterCoreGameAndControlGroups(builder);
            BattleDataRegistrations.Register(builder, Assets, Battle.Ruleset);
            builder.Register<LayerService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            HealthRegistrations.RegisterEffectPools(builder, fighterExplosion, hardPointExplosion, hullScorchBlasts,
                hullBlastLimits, muzzleBlast, firingHaze, cameraService.SceneCamera);
            builder.Register<SlowTickService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<BattleAreaService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.RegisterComponent(spawnAreaOverlay).AsImplementedInterfaces().AsSelf();
            SkirmishServiceRegistrations.Register(builder, Assets, transform, impactEffectPrefab,
                unitExplosionPrefab, orbitalHitExplosionPrefab, unitShockwavePrefab, rangeDebugLineMaterial, shipSfxData, interfaceSfxData, shipAmbienceData,
                shipSfxSourcesPrefab, cameraService, battleMarkerIconMaterial, battleMarkerFrameMaterial);
            MapRegistrations.Register(builder, settings, mapLayoutView, reinforcementZonesSystem, atmosphereView);
            builder.RegisterComponent(hazardEffectsView).AsImplementedInterfaces();
            ((ProjectScope)Parent).GameInstaller.InstallBattle(builder);
            LoadingCheckpoints.Mark(LoadingCheckpoint.BattleScopeConfigured);
        }

        // Restart: the battle that is starting is this battle again and takes these assets instead of loading them.
        // Battle is unset when this scope failed while it was built.
        protected override void ReleaseOwnedAssets(CachedAssetService assets)
        {
            if (Battle == null || !((ProjectScope)Parent).BattlePreloader.TryKeep(Battle, assets)) assets.Dispose();
        }

        protected override void OnDestroy()
        {
            var failures = new CleanupFailures();
            failures.Attempt(base.OnDestroy);
            failures.Attempt(() =>
            {
                if (Application.isPlaying) Object.Destroy(_miniMapData);
                else Object.DestroyImmediate(_miniMapData);
            });
            failures.ThrowIfAny();
        }
    }
}
