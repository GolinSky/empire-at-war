using System;
using kcp2k;
using Mirror;
using Mirror.FizzySteam;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Platform.Networking
{
    /// <summary>
    /// The persistent network object of <see cref="OnlineMatchService"/>: the Mirror manager and the KCP, Steam and
    /// multiplex transports (created on <see cref="EnterOnline"/>), plus the delayed host and client stops.
    /// </summary>
    internal sealed class OnlineTransport
    {
        private readonly SteamPlatform _steam;
        private readonly Action _serverStarted;
        private readonly Action<NetworkConnectionToClient> _serverClientDisconnected;
        private readonly Action _clientStarted;
        private readonly Action _clientDisconnected;
        private GameObject _root;
        private OnlineNetworkManager _manager;
        private KcpTransport _kcp;
        private FizzySteamworks _fizzy;
        private MultiplexTransport _multiplex;
        private float _stopHostAt;
        private float _stopClientAt;

        internal OnlineTransport(SteamPlatform steam, Action serverStarted,
            Action<NetworkConnectionToClient> serverClientDisconnected, Action clientStarted, Action clientDisconnected)
        {
            _steam = steam;
            _serverStarted = serverStarted;
            _serverClientDisconnected = serverClientDisconnected;
            _clientStarted = clientStarted;
            _clientDisconnected = clientDisconnected;
        }

        internal bool IsCreated => _root != null;

        /// <summary>The KCP port: friends use it with Join by IP; a rejoin restores the saved one.</summary>
        internal ushort Port
        {
            get => _kcp.Port;
            set => _kcp.Port = value;
        }

        /// <summary>Creates the persistent network object; called when the player picks Online.</summary>
        internal void EnterOnline()
        {
            if (_stopHostAt > 0f)
            {
                _stopHostAt = 0f;
                _manager.StopHost();
            }
            if (_stopClientAt > 0f)
            {
                _stopClientAt = 0f;
                _manager.StopClient();
            }
            if (_root != null) return;
            _root = new GameObject("OnlineNetwork");
            _root.SetActive(false);
            Object.DontDestroyOnLoad(_root);
            _kcp = _root.AddComponent<KcpTransport>();
            _fizzy = _root.AddComponent<FizzySteamworks>();
            _multiplex = _root.AddComponent<MultiplexTransport>();
            ApplySteamTransport();
            _manager = _root.AddComponent<OnlineNetworkManager>();
            _manager.autoCreatePlayer = false;
            // Leave transport capacity for an authenticated rejoin before the old connection times out.
            _manager.maxConnections = OnlineLobby.MAX_MEMBERS * 2;
            _manager.transport = _kcp;
            _manager.ServerStarted += _serverStarted;
            _manager.ServerClientDisconnected += _serverClientDisconnected;
            _manager.ClientStarted += _clientStarted;
            _manager.ClientDisconnected += _clientDisconnected;
            _root.SetActive(true);
        }

        // A Steam lobby host listens on direct IP and the Steam relay at once; Steam may start after this object exists.
        internal void ApplySteamTransport()
        {
            _fizzy.enabled = _steam.IsInitialized;
            _multiplex.transports = _steam.IsInitialized ? new Transport[] { _kcp, _fizzy } : new Transport[] { _kcp };
        }

        /// <summary>Runs the host and client stops that wait for a reliable announcement to flush.</summary>
        internal void TickDelayedStops()
        {
            if (_stopHostAt > 0f && Time.unscaledTime >= _stopHostAt)
            {
                _stopHostAt = 0f;
                _manager.StopHost();
            }
            if (_stopClientAt > 0f && Time.unscaledTime >= _stopClientAt)
            {
                _stopClientAt = 0f;
                _manager.StopClient();
            }
        }

        internal void StartHost(bool steamLobby)
        {
            _manager.UseTransport(steamLobby ? _multiplex : _kcp);
            _manager.StartHost();
        }

        internal void StartClient(ReconnectTransport transport, string host)
        {
            _manager.UseTransport(transport == ReconnectTransport.Steam ? _fizzy : _kcp);
            _manager.networkAddress = host;
            _manager.StartClient();
        }

        internal void StopClient() => _manager.StopClient();

        internal void StopHostAt(float time) => _stopHostAt = time;

        internal void StopClientAt(float time) => _stopClientAt = time;

        internal void Destroy()
        {
            if (_root != null) Object.Destroy(_root);
        }
    }
}
