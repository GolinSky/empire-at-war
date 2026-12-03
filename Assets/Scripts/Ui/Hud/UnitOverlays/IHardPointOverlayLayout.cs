using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Ui.Hud.UnitOverlays
{
    public interface IHardPointOverlayLayout
    {
        bool TryGetMarkerTop(IEntity ship, out float screenTop);
    }
}
