using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Platform.Audio;
using EmpireAtWar.Ui.Base;
using EmpireAtWar.Ui.Menu;
using EmpireAtWar.Ui.Menu.Main;
using EmpireAtWar.Ui.Menu.Online;
using EmpireAtWar.Ui.Menu.Play;
using EmpireAtWar.Ui.Menu.ServerBrowser;
using EmpireAtWar.Ui.Menu.Settings;
using EmpireAtWar.Ui.Menu.Simulation;
using EmpireAtWar.Ui.Menu.SinglePlayer;
using EmpireAtWar.Ui.Menu.Skirmish;
using EmpireAtWar.Ui.Menu.Survival;
using EmpireAtWar.Ui.Menu.Tutorial;
using UnityEngine;
using global::VContainer;
using global::VContainer.Unity;
using SurvivalModel = EmpireAtWar.Ui.Menu.Survival.SurvivalModel;
using ILifecycleInitializable = EmpireAtWar.Lifecycle.IInitializable;
using ILifecycleLateDisposable = EmpireAtWar.Lifecycle.ILateDisposable;
using ILifecycleLateTickable = EmpireAtWar.Lifecycle.ILateTickable;

namespace EmpireAtWar.Composition
{
    public sealed class MainMenuScope : AssetLifetimeScope
    {
        [SerializeField] private TeamColorPalette teamColorPalette;
        [SerializeField] private InterfaceSfxData interfaceSfxData;

        protected override void Configure(IContainerBuilder builder)
        {
            base.Configure(builder);
            TooltipRegistrations.Register(builder, Assets);
            UiRegistrations.Register(builder, Assets, transform);
            builder.Register<FadeUiController>(Lifetime.Singleton)
                .AsImplementedInterfaces().AsSelf();
            builder.Register<PlayRouteUiController>(Lifetime.Singleton)
                .AsImplementedInterfaces().AsSelf();
            builder.Register<SinglePlayerRouteUiController>(Lifetime.Singleton)
                .AsImplementedInterfaces().AsSelf();
            builder.Register<LoadGameRouteUiController>(Lifetime.Singleton)
                .AsImplementedInterfaces().AsSelf();
            builder.Register<MainMenuUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<MainMenuOrchestrator>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.RegisterInstance(teamColorPalette);
            builder.RegisterInstance(interfaceSfxData);
            builder.Register<MenuFactionSfxService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<SkirmishModel>(Lifetime.Singleton);
            builder.RegisterInstance(Assets.Load<FactionCatalog>(nameof(FactionCatalog)));
            AssetRegistrations.RegisterShared<UnitCatalog>(builder, Assets);
            builder.Register<SimulationDraft>(Lifetime.Singleton);
            builder.Register<SimulationMenuLauncher>(Lifetime.Singleton).As<ISimulationLauncher>();
            builder.Register<SimulationSetupUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<SurvivalModel>(Lifetime.Singleton);
            builder.Register<SurvivalRouteUiController>(Lifetime.Singleton)
                .AsImplementedInterfaces().AsSelf();
            builder.Register<SettingsModel>(Lifetime.Singleton);
            builder.Register<SettingsDraftEditor>(Lifetime.Singleton);
            builder.Register<KeyBindingEditor>(Lifetime.Singleton);
            builder.Register<SkirmishRouteUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<SteamPopupService>(Lifetime.Singleton).As<ISteamPopupService>();
            builder.Register<OnlineRouteUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ServerBrowserRouteUiController>(Lifetime.Singleton)
                .AsImplementedInterfaces().AsSelf();
            builder.Register(resolver =>
            {
                GameDefaultsData defaults = resolver.Resolve<GameDefaultsData>();
                return new TutorialSetupModel(defaults, resolver.Resolve<FactionCatalog>()
                    .Get(defaults.TutorialPlayerFaction).TutorialOpponent.FactionType);
            }, Lifetime.Singleton);
            builder.Register<TutorialSetupHintsUiController>(Lifetime.Singleton)
                .As<ILifecycleLateTickable, ILifecycleLateDisposable>().AsSelf();
            // The tutorial route reuses the Skirmish setup view; its presenter interface stays unregistered.
            builder.Register<TutorialRouteUiController>(Lifetime.Singleton)
                .As<ITutorialRoute, ILifecycleLateDisposable>();
            // Lobby screens reuse the setup views; their presenter interfaces stay unregistered.
            builder.Register<OnlineSkirmishLobbyUiController>(Lifetime.Singleton)
                .As<IOnlineSkirmishLobbyScreen, ILifecycleInitializable, ILifecycleLateDisposable>();
            builder.Register<OnlineSurvivalLobbyUiController>(Lifetime.Singleton)
                .As<IOnlineSurvivalLobbyScreen, ILifecycleInitializable, ILifecycleLateDisposable>();
            builder.Register<SettingsRouteUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            ScenarioRegistrations.RegisterMenu(builder);
#endif
        }
    }
}
