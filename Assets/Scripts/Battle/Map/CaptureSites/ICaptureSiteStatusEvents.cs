using System;

namespace EmpireAtWar.Battle.Map
{
    public interface ICaptureSiteStatusEvents : ICaptureSiteDirectory
    {
        event Action<CaptureSiteStatusChange> StatusChanged;
    }
}
