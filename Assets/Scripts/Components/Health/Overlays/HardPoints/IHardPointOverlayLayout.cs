using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Components.Ship.Health.HardPointOverlay
{
    public interface IHardPointOverlayLayout
    {
        bool TryGetMarkerTop(IEntity ship, out float screenTop);
    }
}
