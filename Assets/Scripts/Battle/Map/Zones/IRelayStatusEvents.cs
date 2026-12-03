using System;

namespace EmpireAtWar.Battle.Map
{
    public interface IRelayStatusEvents : IReinforcementZoneSource
    {
        event Action<RelayOwnershipChange> RelayOwnershipChanged;
        event Action RelaySourcesChanged;
    }
}
