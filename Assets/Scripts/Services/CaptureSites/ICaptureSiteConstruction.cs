using EmpireAtWar.Battle.Players;
using EmpireAtWar.Entities.CaptureSites;

namespace EmpireAtWar.Services.CaptureSites
{
    public interface ICaptureSiteConstruction
    {
        bool TryStartConstruction(int siteIndex, PlayerId owner, SiteFacilityType type);
    }
}
