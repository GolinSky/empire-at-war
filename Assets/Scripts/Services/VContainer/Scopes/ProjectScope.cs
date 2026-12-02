using System;
using System.Threading;
using EmpireAtWar.Entities.Fade;
using EmpireAtWar.Entities.Game;
using EmpireAtWar.Entities.MainMenu.Main;
using EmpireAtWar.Entities.Map;
using EmpireAtWar.Entities.Tooltip;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Models.Audio;
using EmpireAtWar.Models.Factions;
using EmpireAtWar.Models.Health;
using EmpireAtWar.Repository;
using EmpireAtWar.Services.Analytics;
using EmpireAtWar.Services.Diagnostics;
using EmpireAtWar.Services.Audio;
using EmpireAtWar.Services.Graphics;
using EmpireAtWar.Services.Input;
using EmpireAtWar.Services.Networking.Online;
using EmpireAtWar.Services.Networking;
using EmpireAtWar.Services.SceneService;
using EmpireAtWar.Services.Saves;
using EmpireAtWar.Services.Settings;
using EmpireAtWar.Services.Timing;
using EmpireAtWar.Ui.Base;
using EmpireAtWar.Services.Tutorial;
using Utilities.ScriptUtils.Time;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Audio;
using VContainer;
using global::VContainer.Unity;
using CoroutineHost = EmpireAtWar.Services.CoroutineService.CoroutineService;
using SceneLoader = EmpireAtWar.Services.SceneService.SceneService;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Services.VContainer
{
    public sealed class ProjectScope : AssetLifetimeScope
    {
        private static readonly ProfilerMarker CONFIGURE_MARKER = new ProfilerMarker("ProjectScope.Configure");

        [SerializeField] private CoroutineHost coroutineService;
        [SerializeField] private AudioMixer audioMixer;
        [SerializeField] private UiSfxData uiSfxData;
        [SerializeField] private MapGenerationSettings mapGenerationSettings;
        [SerializeField] private HardPointHealthSettings hardPointHealthSettings;

        private AddressableHandleLoader _assetLoader;

        public GameData GameData { get; private set; }
        public IAssetHandleLoader AssetLoader => _assetLoader;
        public BattleAssetPreloader BattlePreloader { get; private set; }

        //todo: review async for awake is bad practive as awake is event function
        protected override async void Awake()
        {
            autoRun = false;
            base.Awake();
            CancellationToken cancellationToken = destroyCancellationToken;
            _assetLoader = new AddressableHandleLoader();
            CachedAssetService assets = new CachedAssetService(_assetLoader);
            OwnAssets(assets);
            try
            {
                await _assetLoader.InitializeAsync(cancellationToken);
                BattlePreloader = new BattleAssetPreloader(_assetLoader);
                assets.BeginPreload<GameData>(nameof(GameData));
                assets.BeginPreload<SceneData>(nameof(SceneData));
                assets.BeginPreload<MusicAudioData>(nameof(MusicAudioData));
                //todo: review "MusicSource" -magic string + BeginPreload with GameObject but not specific type - no addressables key (asset mapping)
                assets.BeginPreload<GameObject>("MusicSource");
                BeginMainMenuPreload(assets);
                await assets.CompletePreloadsAsync(cancellationToken);
                GameData = Instantiate(assets.Load<GameData>(nameof(GameData)));//todo:why GameData instantiated here
                                                                                //- even if BattlePreloader needed it -
                                                                                //we need find another way to do it - not mix dependency injection and monobehaviour instantiation
                SceneType scene = assets.Load<SceneData>(nameof(SceneData)).GetCurrentScene();
                if (scene == SceneType.Battle)
                    await BattlePreloader.PrepareAsync(GameData.Battle, GameData.PendingBattleSave != null, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                Build();
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                //todo: review - investigate do we need handle this specific exception - and why we have it empty
            }
            catch
            {
                if (BattlePreloader != null) BattlePreloader.Dispose();
                assets.Dispose();
                _assetLoader.Dispose();
                throw;
            }
        }

        protected override void Configure(IContainerBuilder builder)
        {
            using var marker = CONFIGURE_MARKER.Auto();
            builder.RegisterInstance(Assets);
            builder.RegisterInstance(hardPointHealthSettings.CreateBudget());
            builder.RegisterInstance(GameData).AsImplementedInterfaces().AsSelf();
            AssetRegistrations.RegisterShared<SceneData>(builder, Assets);// todo: review - why using static helpers here . what's the point
            builder.RegisterComponent(coroutineService).AsImplementedInterfaces().AsSelf();
            builder.RegisterInstance(audioMixer);
            builder.RegisterInstance(uiSfxData);
            builder.Register<TimerPoolService>(Lifetime.Singleton);
            builder.Register<TimerPoolTick>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.RegisterInstance(new BattleSaveValidator(Assets, mapGenerationSettings));
            builder.Register<GameController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<OnlineRecoveryProgress>(Lifetime.Singleton);
            // Steam only while playing and outside test runs: tests build project containers and enter Play Mode
            // repeatedly, and the Steam API cannot be started and stopped reliably inside one Editor process.
            builder.RegisterInstance(new SteamPlatform(
                apiEnabled: Application.isPlaying && !SteamTestIsolation.IsActive));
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
#else
            builder.Register<UgsAnalyticsService>(Lifetime.Singleton).AsImplementedInterfaces();
#endif
            builder.RegisterLifecycle();
        }

        private static void BeginMainMenuPreload(CachedAssetService assets)
        {
            //todo:review we AssetMappingData but still use nameof for type
            assets.BeginPreload<FactionCatalog>(nameof(FactionCatalog));
            assets.BeginPreload<TooltipSettings>(nameof(TooltipSettings));
            assets.BeginPreload<TooltipIconData>(nameof(TooltipIconData));
            //todo:review - why BeginPreload use GameObject type - why not specific impl
            assets.BeginPreload<GameObject>(nameof(UiService));
            assets.BeginPreload<GameObject>(nameof(MainMenuUi));
            assets.BeginPreload<GameObject>(nameof(FadeUi));
            assets.BeginPreload<GameObject>(nameof(TooltipUi));
        }

        protected override void OnDestroy()
        {
            var failures = new CleanupFailures();
            failures.Attempt(base.OnDestroy);
            if (BattlePreloader != null) failures.Attempt(BattlePreloader.Dispose);
            if (_assetLoader != null) failures.Attempt(_assetLoader.Dispose);
            failures.Attempt(() =>
            {
                if (Application.isPlaying) Destroy(GameData);
                else DestroyImmediate(GameData);
            });
            failures.ThrowIfAny();
        }
    }
}
