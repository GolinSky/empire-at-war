using System;
using EmpireAtWar.Battle.Players;
using Mirror;

namespace EmpireAtWar.Platform.Networking
{
    /// <summary>The Mirror client connection state.</summary>
    public sealed class MirrorMatchConnection : IMatchConnection
    {
        public event Action Disconnected
        {
            add => NetworkClient.OnDisconnectedEvent += value;
            remove => NetworkClient.OnDisconnectedEvent -= value;
        }

        public bool IsConnected => NetworkClient.isConnected;
    }
}
