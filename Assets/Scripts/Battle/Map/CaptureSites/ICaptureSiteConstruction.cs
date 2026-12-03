using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Map
{
    public interface ICaptureSiteConstruction
    {
        bool TryStartConstruction(int siteIndex, PlayerId owner, SiteFacilityType type);
    }
}
