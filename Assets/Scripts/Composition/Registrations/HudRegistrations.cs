using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Entities.CinematicCamera.Controller;
using EmpireAtWar.Entities.CinematicCamera.Model;
using EmpireAtWar.Platform.Assets;
using EmpireAtWar.Platform.Input;
using EmpireAtWar.Ui.Base;
using EmpireAtWar.Ui.Base.Tooltip;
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
using global::VContainer;
using global::VContainer.Unity;
using UnityEngine;

namespace EmpireAtWar.Composition
{
    /// <summary>BattleScope runs of HUD registrations, each called where it ran before (order kept).</summary>
    public static class HudRegistrations
    {
        public static void RegisterUnitOverlays(IContainerBuilder builder, IAssetService assets, Transform root)
        {
            AssetRegistrations.RegisterShared<HardPointOverlayData>(builder, assets);
            builder.Register<HardPointOverlayModel>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            GameObject overlayRoot = new GameObject(nameof(HardPointOverlayView));
            overlayRoot.transform.SetParent(root, false);
            builder.RegisterComponent(overlayRoot.AddComponent<HardPointOverlayView>())
                .AsImplementedInterfaces().AsSelf();
            builder.Register<HardPointOverlayPresenter>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<UnitHoverService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<PlayerDisplayNames>(Lifetime.Singleton);
            builder.Register<EntityTooltipContent>(Lifetime.Singleton);
            builder.Register<WorldTooltipPresenter>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
        }

        public static void RegisterFadeAndPerformance(IContainerBuilder builder)
        {
            builder.Register<FadeService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<FadeUiController>(Lifetime.Singleton)
                .AsImplementedInterfaces().AsSelf();
            builder.Register<PerformanceOverlayModel>(Lifetime.Singleton);
            builder.Register<PerformanceOverlayUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
        }

        public static void RegisterSettingsAndPauseMenu(IContainerBuilder builder)
        {
            builder.Register<SettingsModel>(Lifetime.Singleton);
            builder.Register<SettingsDraftEditor>(Lifetime.Singleton);
            builder.Register<KeyBindingEditor>(Lifetime.Singleton);
            builder.Register<SettingsRouteUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<PauseMenuUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<SaveGameRouteUiController>(Lifetime.Singleton)
                .AsImplementedInterfaces().AsSelf();
        }

        public static void RegisterShipUi(IContainerBuilder builder)
        {
            builder.Register<ShipUiModel>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ShipDestroyFlow>(Lifetime.Singleton);
            builder.Register<ShipUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<UnitOrderFeedbackUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<FocusFireCounterUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
        }

        /// <returns>The instantiated minimap data; BattleScope destroys it with the scope.</returns>
        public static MiniMapData RegisterMiniMapAndMarkers(IContainerBuilder builder, IAssetService assets,
            bool isPlayerMatch)
        {
            MiniMapData miniMapData = Object.Instantiate(assets.Load<MiniMapData>(nameof(MiniMapData)));
            builder.RegisterInstance(miniMapData).AsImplementedInterfaces().AsSelf();
            builder.Register<UnitMiniMapMarks>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<MiniMapUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ReinforcementZoneMiniMapPresenter>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<MiniMapAlertPresenter>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<SiteStatusIconSources>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<SiteStatusIconPresenter>(Lifetime.Singleton).AsImplementedInterfaces();
            if (isPlayerMatch)
                builder.Register<BaseMiniMapPresenter>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<CinematicCameraModel>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<CinematicCameraPresenter>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            if (isPlayerMatch)
            {
                builder.Register<MarkerRadialModel>(Lifetime.Singleton);
                builder.Register<WorldMarkerController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
                builder.Register<MarkerInputController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
                builder.Register<MiniMapTacticalMarks>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            }
            return miniMapData;
        }

        public static void RegisterCoreGameAndControlGroups(IContainerBuilder builder)
        {
            builder.Register<EndGameLossCatalog>(Lifetime.Singleton);
            builder.Register<CoreGameUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ControlGroupModel>(Lifetime.Singleton);
            builder.Register<ControlGroupService>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<EmpireAtWar.Platform.Saves.ControlGroupSaveSource>(Lifetime.Singleton)
                .As<EmpireAtWar.Platform.Saves.IBattleSaveSource>();
            builder.Register<ControlGroupInput>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ControlGroupAssignmentFlow>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<ControlGroupIconSelector>(Lifetime.Singleton);
            builder.Register<ControlGroupUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
            builder.Register<UnitActionsUiController>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf();
        }
    }
}
