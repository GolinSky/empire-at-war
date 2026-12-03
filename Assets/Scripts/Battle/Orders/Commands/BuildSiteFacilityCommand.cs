using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Orders
{
    public readonly struct BuildSiteFacilityCommand
    {
        public PlayerId Issuer { get; }
        public int SiteIndex { get; }
        public SiteFacilityType FacilityType { get; }

        public BuildSiteFacilityCommand(PlayerId issuer, int siteIndex, SiteFacilityType facilityType)
        {
            Issuer = issuer;
            SiteIndex = siteIndex;
            FacilityType = facilityType;
        }
    }
}
