using System;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Map
{
    public interface ICaptureSiteEvents
    {
        event Action<PlayerId, PlayerId, SiteFacilityType> SiteCaptured;
        event Action<PlayerId, SiteFacilityType> SiteLost;
        event Action<PlayerId, SiteFacilityType> ConstructionStarted;
        event Action<PlayerId, SiteFacilityType> ConstructionCompleted;
    }
}
