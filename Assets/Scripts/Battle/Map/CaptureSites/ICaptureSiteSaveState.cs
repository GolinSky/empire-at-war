using System.Collections.Generic;

namespace EmpireAtWar.Battle.Map
{
    public interface ICaptureSiteSaveState
    {
        IReadOnlyList<CaptureSite> SitePresenters { get; }
    }
}
