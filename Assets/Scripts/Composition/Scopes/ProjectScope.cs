using System;
using System.Threading;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Core;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Platform.Analytics;
using EmpireAtWar.Platform.Assets;
using EmpireAtWar.Platform.Audio;
using EmpireAtWar.Platform.Diagnostics;
using EmpireAtWar.Platform.Graphics;
using EmpireAtWar.Platform.Input;
using EmpireAtWar.Platform.Networking;
using EmpireAtWar.Platform.Saves;
using EmpireAtWar.Platform.Scenes;
using EmpireAtWar.Platform.Settings;
using EmpireAtWar.Ui.Menu.Skirmish;
using Utilities.ScriptUtils.Time;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Audio;
using VContainer;
using global::VContainer.Unity;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Composition
{
    public sealed class ProjectScope : AssetLifetimeScope
    {
        private static readonly ProfilerMarker CONFIGURE_MARKER = new ProfilerMarker("ProjectScope.Configure");

        [SerializeField] private AudioMixer audioMixer;
        [SerializeField] private UiSfxData uiSfxData;
        [SerializeField] private MapGenerationSettings mapGenerationSettings;
        [SerializeField] private HardPointHealthSettings hardPointHealthSettings;
        [SerializeField] private GameFeaturesData gameFeatures;
        [SerializeField] private GameDefaultsData gameDefaults;
        [Tooltip("Registrations only this game has.")]
        [SerializeField] private GameInstaller gameInstaller;

        private ProjectAssetBootstrap _bootstrap;

        public BattleSession Session { get; private set; } = new BattleSession();
        public IAssetHandleLoader AssetLoader => _bootstrap.Loader;
        public BattleAssetPreloader BattlePreloader => _bootstrap.BattlePreloader;
        public GameInstaller GameInstaller => gameInstaller;

        // Unity event function: only creates the bootstrap and starts it; the loading work lives in ProjectAssetBootstrap.
        protected override void Awake()
        {
            autoRun = false;
            base.Awake();
            Session.GameFeatures = gameFeatures.Enabled;
            Install(new ProjectAssetBootstrap(Session, mapGenerationSettings.PlanetCatalog));
            BuildAfterBootstrapAsync(destroyCancellationToken);
        }

        // Test hook: EditMode does not run Awake, so composition tests install the bootstrap and call Build themselves.
        internal void Install(ProjectAssetBootstrap bootstrap)
        {
            // The battle scene opened directly in the Editor plays this battle; the menus replace it.
            Session.Battle = SkirmishPreset.Default(gameDefaults).LimitedTo(Session.GameFeatures);
            _bootstrap = bootstrap;
            OwnAssets(bootstrap.Assets);
        }

        // The root container cannot build until Addressables are ready, and no awaited Unity entry point exists
        // before it, so this is the one fire-and-forget step. Failures surface as Unity errors after the bootstrap
        // released what it loaded.
        private async void BuildAfterBootstrapAsync(CancellationToken cancellationToken)
        {
            try
            {
                await _bootstrap.RunAsync(cancellationToken);
                LoadingCheckpoints.Mark(LoadingCheckpoint.ProjectAssetsLoaded);
                Build();
                LoadingCheckpoints.Mark(LoadingCheckpoint.ProjectScopeBuilt);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // The scope was destroyed during startup (Play Mode exit, quit): nothing left to build; OnDestroy
                // releases the assets.
            }
        }

        protected override void Configure(IContainerBuilder builder)
        {
            using var marker = CONFIGURE_MARKER.Auto();
            builder.RegisterInstance(Assets);
            builder.RegisterInstance(hardPointHealthSettings.CreateBudget());
            builder.RegisterInstance(Session).AsImplementedInterfaces().AsSelf();
            builder.RegisterInstance(gameDefaults);
            AssetRegistrations.RegisterShared<SceneData>(builder, Assets);// todo: review - why using static helpers here . what's the point
            builder.RegisterInstance(audioMixer);
            builder.RegisterInstance(uiSfxData);
            builder.Register<TimerPoolService>(Lifetime.Singleton);
            builder.Register<TimerPoolTick>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<SaveMigrationSteps>(Lifetime.Singleton);
            builder.Register(resolver => new BattleSaveValidator(Assets, resolver.Resolve<SaveMigrationSteps>(),
                mapGenerationSettings), Lifetime.Singleton);
            builder.RegisterInstance(mapGenerationSettings.PlanetCatalog);
            builder.Register<GameFlow>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.RegisterInstance<IBattlePrewarm>(_bootstrap.BattlePreloader);
            builder.Register<OnlineRecoveryProgress>(Lifetime.Singleton);
            // Steam only while playing and outside test runs: tests build project containers and enter Play Mode
            // repeatedly, and the Steam API cannot be started and stopped reliably inside one Editor process.
            builder.RegisterInstance(new SteamPlatform(
                apiEnabled: Application.isPlaying && !SteamTestIsolation.IsActive));
            // Menu and lobby read the skirmish credit range; loaded on first use, kept for the session.
            builder.Register<IStartingMoneyData>(_ => Assets.Load<EconomyData>(nameof(EconomyData)), Lifetime.Singleton);
            builder.Register<SkirmishLobbySetup>(Lifetime.Singleton).As<ISkirmishLobbySetup>();
            builder.Register<OnlineMatchService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<HostLeftBattleExit>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<SceneLoader>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<JsonSettingsRepository>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf()
                .WithParameter(Application.persistentDataPath);
            builder.Register<JsonBattleSaveRepository>(Lifetime.Singleton).AsImplementedInterfaces()
                .WithParameter(Application.persistentDataPath);
            builder.Register<JsonHintProgressRepository>(Lifetime.Singleton)
                .AsImplementedInterfaces().WithParameter(Application.persistentDataPath);
            builder.Register<DisplaySettingsApplier>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<GraphicsSettingsApplier>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<AudioSettingsApplier>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<AnalyticsConsentApplier>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<DiagnosticsSettingsApplier>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<UnityCrashContext>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<SettingsService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<AudioService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<UiSfxService>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<UiClickListener>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<MusicService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<InputActionsProvider>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<InputBindingService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<CancelInput>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
#if UNITY_EDITOR && !ANALYTICS_EDITOR
            builder.Register<DisabledAnalyticsService>(Lifetime.Singleton).AsImplementedInterfaces();
#elif DEVELOPMENT_BUILD
            if (gameInstaller.SendsAnalytics)
                builder.Register<UgsAnalyticsService>(Lifetime.Singleton).AsImplementedInterfaces();
            else
                builder.Register<DisabledAnalyticsService>(Lifetime.Singleton).AsImplementedInterfaces();
#else
            builder.Register<UgsAnalyticsService>(Lifetime.Singleton).AsImplementedInterfaces();
#endif
            gameInstaller.InstallProject(builder);
            builder.RegisterLifecycle();
        }

        protected override void OnDestroy()
        {
            var failures = new CleanupFailures();
            failures.Attempt(base.OnDestroy);
            failures.Attempt(_bootstrap.Dispose);
            failures.ThrowIfAny();
        }
    }
}
