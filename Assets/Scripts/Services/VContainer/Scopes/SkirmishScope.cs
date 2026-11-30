using EmpireAtWar.Services.PlayerCommands;
using EmpireAtWar.Components.AttackComponent;
using EmpireAtWar.Components.Ship.Health.HardPointOverlay;
using EmpireAtWar.Controllers.Game;
using EmpireAtWar.Controllers.Factions;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.Entities.CaptureSites;
using EmpireAtWar.Entities.CinematicCamera.Controller;
using EmpireAtWar.Entities.CinematicCamera.Model;
using EmpireAtWar.Entities.CoreGameUi;
using EmpireAtWar.Entities.EndGameUi;
using EmpireAtWar.Entities.ControlGroups;
using EmpireAtWar.Entities.PerformanceOverlay;
using EmpireAtWar.Entities.Game;
using EmpireAtWar.Entities.MainMenu.Settings;
using EmpireAtWar.Entities.Map;
using EmpireAtWar.Entities.Menu;
using EmpireAtWar.Entities.MiniMap;
using EmpireAtWar.Entities.StructureStatusIcons;
using EmpireAtWar.Entities.ShipUi;
using EmpireAtWar.Entities.SuperWeapons;
using EmpireAtWar.Entities.Tooltip;
using EmpireAtWar.Entities.TacticalMarkers;
using EmpireAtWar.Entities.UnitActions.Controller;
using EmpireAtWar.Entities.UnitActions.Model;
using EmpireAtWar.Entities.UnitOrderFeedback;
using EmpireAtWar.Entities.FocusFireCounter;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Models.Economy;
using EmpireAtWar.Models.Factions;
using EmpireAtWar.Models.Health;
using EmpireAtWar.Models.MiniMap;
using EmpireAtWar.Models.Players;
using EmpireAtWar.Models.ReinforcementZones;
using EmpireAtWar.Models.ShipUi;
using EmpireAtWar.Presenters.MiniMap;
using EmpireAtWar.Repository;
using EmpireAtWar.Services.Analytics;
using EmpireAtWar.Services.Diagnostics;
using EmpireAtWar.Services.Audio;
using EmpireAtWar.Services.Battle;
using EmpireAtWar.Services.ControlGroups;
using EmpireAtWar.Services.Input;
using EmpireAtWar.Services.Camera;
using EmpireAtWar.Components.Environment;
using EmpireAtWar.Services.CaptureSites;
using EmpireAtWar.Services.Enemy;
using EmpireAtWar.Entities.EnemyFaction.Models.Combat;
using EmpireAtWar.Services.Fade;
using EmpireAtWar.Services.FogOfWar;
using EmpireAtWar.Services.Layer;
using EmpireAtWar.Services.Networking.Online;
using EmpireAtWar.Services.Player;
using EmpireAtWar.Services.Reinforcement;
using EmpireAtWar.Services.ReinforcementZones;
using EmpireAtWar.Services.Repair;
using EmpireAtWar.Services.Saves;
using EmpireAtWar.Services.ShipAbilities;
using EmpireAtWar.Services.ShipAbilities.Abilities;
using EmpireAtWar.Services.ShipSpawning;
using EmpireAtWar.Services.TeamContacts;
using EmpireAtWar.Services.SpawnBlocking;
using EmpireAtWar.Services.Squadrons;
using EmpireAtWar.Services.Stations;
using EmpireAtWar.Services.SuperWeapons;
using EmpireAtWar.Services.Timing;
using EmpireAtWar.Services.TacticalMarkers;
using EmpireAtWar.Services.UnitExplosion;
using EmpireAtWar.Services.UnitOrders;
using EmpireAtWar.Services.Vision;
using EmpireAtWar.ViewComponents.Health;
using EmpireAtWar.ViewComponents.Weapon;
using EmpireAtWar.Views.SpawnArea;
using EmpireAtWar.Entities.Fade;
using EmpireAtWar.Entities.Saves;
using EmpireAtWar.Services.IdGeneration;
using UnityEngine;
using Unity.Profiling;
using global::VContainer;
using global::VContainer.Unity;

namespace EmpireAtWar.Services.VContainer
{
    public sealed class SkirmishScope : AssetLifetimeScope
    {
        private static readonly ProfilerMarker CONFIGURE_MARKER = new ProfilerMarker("SkirmishScope.Configure");
        // Prewarmed effects; resize from the "[VfxPools]" peak/grown log line written when a battle closes.
        private const int HARD_POINT_EXPLOSION_PREWARM = 16;
        // One blast per main-battery salvo, ~2 s each.
        private const int MUZZLE_BLAST_PREWARM = 32;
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
        [SerializeField] private ExplosionVfx hullScorchBlast;
        [SerializeField] private HullBlastLimits hullBlastLimits = new HullBlastLimits();
        [SerializeField] private ExplosionVfx muzzleBlast;
        [SerializeField] private ImpactEffectView impactEffectPrefab;
        [SerializeField] private UnitExplosionView unitExplosionPrefab;
        [SerializeField] private UnitExplosionView orbitalHitExplosionPrefab;
        [SerializeField] private ShockwaveView unitShockwavePrefab;
        [SerializeField] private Material rangeDebugLineMaterial;
        [SerializeField] private Material battleMarkerIconMaterial;
        [SerializeField] private Material battleMarkerFrameMaterial;
        [SerializeField] private ShipSfxData shipSfxData;
        [SerializeField] private InterfaceSfxData interfaceSfxData;
        [SerializeField] private ShipAmbienceData shipAmbienceData;
        [SerializeField] private ShipSfxSources shipSfxSourcesPrefab;
        [SerializeField] private CameraService cameraService;
        [SerializeField] private MapGenerationSettings settings;
        [SerializeField] private MapLayoutView mapLayoutView;
        [SerializeField] private HazardEffectsView hazardEffectsView;
        [SerializeField] private ReinforcementZonesSystem reinforcementZonesSystem;
        [SerializeField] private CaptureSitesSystem captureSitesSystem;
        [SerializeField] private BattleAtmosphereView atmosphereView;

        private MiniMapData _miniMapData;

        public FactionCatalog Factions { get; private set; }
        public BattleDefinition Battle { get; private set; }
        public BattleModules Modules { get; private set; }

        protected override void Configure(IContainerBuilder builder)
        {
            using var configureSample = CONFIGURE_MARKER.Auto();
            base.Configure(builder);
            CachedAssetService assets = Application.isPlaying
                ? ((ProjectScope)Parent).BattlePreloader.TakeAssets()
                : new CachedAssetService(((ProjectScope)Parent).AssetLoader);
            OwnAssets(assets);
            builder.RegisterInstance(Assets);
            Battle = ((ProjectScope)Parent).GameData.Battle;
            builder.RegisterInstance(Battle);
            Modules = new BattleModules(Battle, new SuperWeaponsModule(Assets), new EconomyModule(Assets),
                new CaptureSitesModule(Assets, captureSitesSystem), new FogModule(fogOfWarSystem));
            Modules.ConfigureBattle(builder);
            builder.Register<SkirmishStateModel>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            PlayerRoster roster = new PlayerRoster(((ProjectScope)Parent).GameData.Players);
            builder.RegisterInstance(roster).AsImplementedInterfaces().AsSelf();
            builder.Register<PlayerRegistry>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.RegisterInstance(teamColorPalette);
            builder.Register<TeamColorService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.RegisterInstance(unitHighlightSettings);
            builder.Register<UnitHighlightService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.RegisterInstance(hullDamageSettings);
            builder.Register<HullDamageService>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<PlayerColors>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<TeamIntelRegistry>(Lifetime.Singleton);
            builder.Register<AiWorldSnapshot>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<TeamHostileIntelService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<TeamAiPictureRegistry>(Lifetime.Singleton);
            builder.Register<EnemyAiScheduler>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.RegisterInstance<IEnemyHitAndRunSettings>(
                Assets.Load<EnemyHitAndRunSettings>(nameof(EnemyHitAndRunSettings)));
            Factions = Assets.Load<FactionCatalog>(nameof(FactionCatalog));
            builder.RegisterInstance(Factions).AsImplementedInterfaces().AsSelf();
            builder.Register<PlayerScopeBootstrap>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<PlayerFactoryLookup>(Lifetime.Singleton);
            TooltipRegistrations.Register(builder, Assets);
            builder.Register<TooltipLifecyclePresenter>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.RegisterInstance(reinforcementZoneData);
            builder.RegisterInstance(unitOrderSettings);
            builder.RegisterInstance(tacticalMarkerSettings);
            builder.Register<TacticalMarkerTargets>(Lifetime.Singleton);
            builder.Register<TacticalMarkerRegistry>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<TacticalMarkerReplies>(Lifetime.Singleton);
            builder.Register<PaceClusterMergeService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<FocusFireCaps>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<FocusFireSlots>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<UnitOrderService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<PlayerCommandHandlers>(Lifetime.Singleton);
            OnlineMatchService online = Parent.Container.Resolve<OnlineMatchService>();
            NetworkBattleRegistrations.Register(builder, online, transform);
            builder.Register<PlayerUnitOrders>(Lifetime.Singleton).As<IPlayerUnitOrders>();
            builder.Register<UnitActionTargetingModel>(Lifetime.Singleton);
            builder.Register<PlayerOrderInputHandler>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<OrderCursorService>(Lifetime.Singleton).As<IOrderCursorService>();
            AssetRegistrations.RegisterShared<HardPointOverlayData>(builder, Assets);
            builder.Register<HardPointOverlayModel>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            GameObject overlayRoot = new GameObject(nameof(HardPointOverlayView));
            overlayRoot.transform.SetParent(transform, false);
            builder.RegisterComponent(overlayRoot.AddComponent<HardPointOverlayView>())
                .AsImplementedInterfaces().AsSelf();
            builder.Register<HardPointOverlayPresenter>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<UnitHoverService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<PlayerDisplayNames>(Lifetime.Singleton);
            builder.Register<WorldTooltipPresenter>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            // Mode services keep their entry-point order: after the player scopes, before the battle UI.
            BattleModes.Create(Battle, Assets, online).ConfigureBattle(builder);
            builder.Register<BattleClock>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<BattleLossTracker>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<BattleVictoryService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<UnitSaveService>(Lifetime.Singleton);
            builder.Register<PlayerSaveRegistry>(Lifetime.Singleton).AsSelf().As<IBattleSaveSource>();
            builder.Register<BattleSaveService>(Lifetime.Singleton);
            builder.Register<BattleSaveActions>(Lifetime.Singleton);
            builder.Register<BattleRestorer>(Lifetime.Singleton);
            builder.Register<BattleRestoreStep>(Lifetime.Singleton);
            UiRegistrations.Register(builder, Assets, transform);
            BattleNotificationRegistrations.Register(builder, Battle);
            builder.Register<FadeService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<FadeUiController>(Lifetime.Singleton)
                .AsImplementedInterfaces().AsSelf();
            builder.Register<PerformanceOverlayModel>(Lifetime.Singleton);
            builder.Register<PerformanceOverlayUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<EntityLocator>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<UniqueIdGenerator>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<StationRegistry>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<SquadronRegistry>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<SquadronLauncher>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<SettingsModel>(Lifetime.Singleton);
            builder.Register<SettingsDraftEditor>(Lifetime.Singleton);
            builder.Register<KeyBindingEditor>(Lifetime.Singleton);
            builder.Register<SettingsRouteUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<PauseMenuRouteUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<SaveGameRouteUiController>(Lifetime.Singleton)
                .AsImplementedInterfaces().AsSelf();
            AssetRegistrations.RegisterShared<ShipUiData>(builder, Assets);
            AssetRegistrations.RegisterShared<ShipAbilityCatalog>(builder, Assets);
            builder.Register<HarmonicBombEffects>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf()
                .WithParameter(cameraService.SceneCamera);
            builder.Register<HarmonicBombService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<RepairService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<FieldRepairService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<GravityWellEffects>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf()
                .WithParameter(cameraService.SceneCamera);
            builder.Register<ShipAbilityDependencies>(Lifetime.Singleton);
            builder.Register<ShipAbilityAutoUse>(Lifetime.Singleton);
            builder.Register<ShipAbilityFactory>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ShipAbilityService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<UnitCombatProfileCatalog>(Lifetime.Singleton);
            builder.Register<UnitSheetCatalog>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<UnitRosterTooltips>(Lifetime.Singleton);
            builder.Register<ForceCompositionBuilder>(Lifetime.Singleton);
            builder.Register<AutoPowerCombatSnapshot>(Lifetime.Singleton);
            builder.Register<AbilityTargetCoordinator>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            if (Battle.Mode != GameMode.BattleSimulation)
                builder.Register<PlayerAutoPowerService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<SuperWeaponTargetingModel>(Lifetime.Singleton);
            builder.Register<SuperWeaponOriginRegistry>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ShipUiModel>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ShipDestroyFlow>(Lifetime.Singleton);
            builder.Register<ShipUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<UnitOrderFeedbackUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<FocusFireCounterUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ShipSpawnClearance>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ShipSpawnReachability>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ShipSpawnPoints>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<TeamContactService>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<ReinforcementSpawnRule>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<StructureSpawnClearance>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf()
                .WithParameter(new[]
                {
                    Assets.LoadComponent<BoxCollider>("DefendPlatformView"),
                    Assets.LoadComponent<BoxCollider>("MiningFacilityView")
                });
            _miniMapData = Object.Instantiate(Assets.Load<MiniMapData>(nameof(MiniMapData)));
            builder.RegisterInstance(_miniMapData).AsImplementedInterfaces().AsSelf();
            builder.Register<MiniMapUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ReinforcementZoneMiniMapPresenter>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<MiniMapAlertPresenter>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<StructureStatusIconSources>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<StructureStatusIconPresenter>(Lifetime.Singleton).AsImplementedInterfaces();
            if (Battle.Mode != GameMode.BattleSimulation)
                builder.Register<BaseMiniMapPresenter>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<CinematicCameraModel>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<CinematicCameraPresenter>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            if (Battle.Mode != GameMode.BattleSimulation)
            {
                builder.Register<MarkerRadialModel>(Lifetime.Singleton);
                builder.Register<WorldMarkerController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
                builder.Register<MarkerInputController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
                builder.Register<MiniMapMarkerPresenter>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            }
            builder.Register<BattleStartupSequence>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<BattleAssetWarmup>(Lifetime.Singleton).AsImplementedInterfaces().WithParameter(assets);
            builder.Register<SkirmishOrchestrator>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<SkirmishFlowSubscriptions>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
#if !UNITY_EDITOR
            builder.Register<BattleCrashContextTracker>(Lifetime.Singleton).AsImplementedInterfaces();
#endif
            // Simulations are a balance tool, not matches players play.
            if (Battle.Mode != GameMode.BattleSimulation)
            {
                builder.Register<MatchAnalyticsTracker>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
                builder.Register<PerformanceAnalyticsSampler>(Lifetime.Singleton).AsImplementedInterfaces();
            }
            builder.Register<EndGameLossCatalog>(Lifetime.Singleton);
            builder.Register<CoreGameUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ControlGroupModel>(Lifetime.Singleton);
            builder.Register<ControlGroupService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ControlGroupSaveSource>(Lifetime.Singleton).As<IBattleSaveSource>();
            builder.Register<ControlGroupInput>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ControlGroupAssignmentFlow>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ControlGroupIconSelector>(Lifetime.Singleton);
            builder.Register<ControlGroupUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<UnitActionsPresenter>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            BattleDataRegistrations.Register(builder, Assets);
            builder.Register<LayerService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<FighterExplosionPool>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf()
                .WithParameter(fighterExplosion);
            builder.Register<HardPointExplosionPool>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf()
                .WithParameter(hardPointExplosion).WithParameter(cameraService.SceneCamera)
                .WithParameter("prewarmCount", HARD_POINT_EXPLOSION_PREWARM);
            builder.Register<HullScorchBlastPool>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf()
                .WithParameter(hullScorchBlast).WithParameter(cameraService.SceneCamera)
                .WithParameter(hullBlastLimits);
            builder.Register<MuzzleBlastPool>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf()
                .WithParameter(muzzleBlast).WithParameter(cameraService.SceneCamera)
                .WithParameter("prewarmCount", MUZZLE_BLAST_PREWARM);
            builder.Register<SlowTickService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<BattleAreaService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.RegisterComponent(spawnAreaOverlay).AsImplementedInterfaces().AsSelf();
            SkirmishServiceRegistrations.Register(builder, Assets, transform, impactEffectPrefab,
                unitExplosionPrefab, orbitalHitExplosionPrefab, unitShockwavePrefab, rangeDebugLineMaterial, shipSfxData, interfaceSfxData, shipAmbienceData,
                shipSfxSourcesPrefab, cameraService, battleMarkerIconMaterial, battleMarkerFrameMaterial);
            MapRegistrations.Register(builder, settings, mapLayoutView, reinforcementZonesSystem, atmosphereView);
            builder.RegisterComponent(hazardEffectsView).AsImplementedInterfaces();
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
