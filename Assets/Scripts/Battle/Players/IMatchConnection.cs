using System;

namespace EmpireAtWar.Battle.Players
{
    /// <summary>This machine's connection to the match host (meaningful for an online client).</summary>
    public interface IMatchConnection
    {
        event Action Disconnected;

        bool IsConnected { get; }
    }
}
