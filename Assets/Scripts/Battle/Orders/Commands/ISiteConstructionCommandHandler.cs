using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Orders
{
    public interface ISiteConstructionCommandHandler
    {
        /// <summary>Builds on a site owned by the payer or an ally, paid by the payer.</summary>
        bool TryStartAlliedConstruction(int siteIndex, PlayerId payer, SiteFacilityType facilityType);
    }
}
