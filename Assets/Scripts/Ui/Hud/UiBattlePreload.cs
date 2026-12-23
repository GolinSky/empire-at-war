using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Platform.Assets;
using EmpireAtWar.Ui.Base;
using EmpireAtWar.Ui.Base.Tooltip;
using EmpireAtWar.Ui.Hud.CoreGame;
using EmpireAtWar.Ui.Hud.Economy;
using EmpireAtWar.Ui.Hud.Flow;
using EmpireAtWar.Ui.Hud.Map;
using EmpireAtWar.Ui.Hud.Orders;
using EmpireAtWar.Ui.Hud.PerformanceOverlay;
using EmpireAtWar.Ui.Hud.ShipSelection;
using EmpireAtWar.Ui.Hud.UnitOverlays;
using EmpireAtWar.Ui.Menu;
using EmpireAtWar.Ui.Menu.Settings;

namespace EmpireAtWar.Ui.Hud
{
    /// <summary>HUD data and screen prefabs the battle UI needs while the battle scope builds.</summary>
    public sealed class UiBattlePreload : IBattlePreloadContribution
    {
        public void BeginShared(CachedAssetService assets, GameMode mode)
        {
            assets.BeginPreload<HardPointOverlayData>(nameof(HardPointOverlayData));
            assets.BeginPreload<TooltipSettings>(nameof(TooltipSettings));
            assets.BeginPreload<TooltipIconData>(nameof(TooltipIconData));
            assets.BeginPreload<ShipUiData>(nameof(ShipUiData));
            assets.BeginPreload<MiniMapData>(nameof(MiniMapData));
            BeginScreens(assets, mode);
        }

        // Screen prefab address = class name (UiService.CreateUi<T>).
        private static void BeginScreens(CachedAssetService assets, GameMode mode)
        {
            assets.BeginPreloadComponent<UiService>(nameof(UiService));
            assets.BeginPreloadComponent<FadeUi>(nameof(FadeUi));
            assets.BeginPreloadComponent<PerformanceOverlayUi>(nameof(PerformanceOverlayUi));
            assets.BeginPreloadComponent<CoreGameUi>(nameof(CoreGameUi));
            assets.BeginPreloadComponent<ProductionUi>(nameof(ProductionUi));
            assets.BeginPreloadComponent<ShipBuildUi>(nameof(ShipBuildUi));
            assets.BeginPreloadComponent<ShipUi>(nameof(ShipUi));
            assets.BeginPreloadComponent<ShipGroupUi>(nameof(ShipGroupUi));
            assets.BeginPreloadComponent<ControlGroupUi>(nameof(ControlGroupUi));
            assets.BeginPreloadComponent<EconomyUi>(nameof(EconomyUi));
            assets.BeginPreloadComponent<MiniMapUi>(nameof(MiniMapUi));
            assets.BeginPreloadComponent<ReinforcementUi>(nameof(ReinforcementUi));
            assets.BeginPreloadComponent<PlacementControlsUi>(nameof(PlacementControlsUi));
            assets.BeginPreloadComponent<UnitOrderFeedbackUi>(nameof(UnitOrderFeedbackUi));
            assets.BeginPreloadComponent<FocusFireCounterUi>(nameof(FocusFireCounterUi));
            assets.BeginPreloadComponent<TooltipUi>(nameof(TooltipUi));
            assets.BeginPreloadComponent<PauseMenuUi>(nameof(PauseMenuUi));
            assets.BeginPreloadComponent<SettingsUi>(nameof(SettingsUi));
            assets.BeginPreloadComponent<SaveBrowserUi>(nameof(SaveBrowserUi));
            assets.BeginPreloadComponent<EndGameUi>(nameof(EndGameUi));
            assets.BeginPreloadComponent<HeroUi>(nameof(HeroUi));
            assets.BeginPreloadComponent<MarkerRadialUi>(nameof(MarkerRadialUi));
            if (mode != GameMode.BattleSimulation) assets.BeginPreloadComponent<DockShopUi>(nameof(DockShopUi));
            if (mode == GameMode.Survival) assets.BeginPreloadComponent<SurvivalHudUi>(nameof(SurvivalHudUi));
            if (mode == GameMode.BattleSimulation)
                assets.BeginPreloadComponent<SimulationHudUi>(nameof(SimulationHudUi));
        }
    }
}
