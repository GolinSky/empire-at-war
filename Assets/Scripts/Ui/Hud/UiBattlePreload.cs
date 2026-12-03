using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Platform.Assets;
using EmpireAtWar.Ui.Base.Tooltip;
using EmpireAtWar.Ui.Hud.Map;
using EmpireAtWar.Ui.Hud.ShipSelection;
using EmpireAtWar.Ui.Hud.UnitOverlays;

namespace EmpireAtWar.Ui.Hud
{
    /// <summary>HUD data the battle UI reads while the battle scope builds.</summary>
    public sealed class UiBattlePreload : IBattlePreloadContribution
    {
        public void BeginShared(CachedAssetService assets)
        {
            assets.BeginPreload<HardPointOverlayData>(nameof(HardPointOverlayData));
            assets.BeginPreload<TooltipSettings>(nameof(TooltipSettings));
            assets.BeginPreload<TooltipIconData>(nameof(TooltipIconData));
            assets.BeginPreload<ShipUiData>(nameof(ShipUiData));
            assets.BeginPreload<MiniMapData>(nameof(MiniMapData));
        }
    }
}
