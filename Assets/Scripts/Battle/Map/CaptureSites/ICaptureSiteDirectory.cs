using System;
using System.Collections.Generic;

namespace EmpireAtWar.Battle.Map
{
    public interface ICaptureSiteDirectory
    {
        event Action SitesChanged;
        IReadOnlyList<ICaptureSite> Sites { get; }
    }
}
