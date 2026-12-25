using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Platform.Networking.Online.Messages;
using Mirror;
using EmpireAtWar.Platform.Diagnostics;
using UnityEngine;

namespace EmpireAtWar.Platform.Networking
{
    /// <summary>
    /// Project-lifetime online coordinator: Steam, the Mirror manager (created only on <see cref="EnterOnline"/>),
    /// the lobby (members, ready ticks, the host's setup snapshot), the battle start handshake and disconnect
    /// grace. Offline play never touches Mirror.
    /// </summary>
    public sealed class OnlineMatchService : IInitializable, ITickable, ILateDisposable, INetworkPlayerDirectory,
        IOnlineLocalSlot
    {
        public const float RECONNECT_GRACE_SECONDS = ReconnectReservations.GRACE_SECONDS;
        // 8: the lobby snapshot and the battle setup carry the skirmish ruleset.
        // 10: a fifth faction (Underworld) can be picked.
        // 11: the battle setup carries a dock limit; Medium and Large maps hold several Merchant Space Docks.
        // 12: on Medium and Large maps the two docks of a two-sided battle sit near the sides' stations.
        internal const int LOBBY_PROTOCOL_VERSION = 12;
        private const float CONNECT_TIMEOUT_SECONDS = 30f;
        private const float KICK_DISCONNECT_DELAY = 0.5f;

        private readonly IGameFlow _gameCommand;
        private readonly OnlineRecoveryProgress _recoveryProgress;
        private readonly SteamPlatform _steam;
        private readonly ISkirmishLobbySetup _lobbySetup;
        private readonly GameDefaultsData _defaults;
        private readonly OnlineLobby _lobby = new OnlineLobby();
        private readonly HashSet<int> _loaded = new HashSet<int>();
        private readonly List<(NetworkConnectionToClient Connection, float At)> _pendingKicks =
            new List<(NetworkConnectionToClient, float)>();
        private readonly OnlineTransport _transport;
        private readonly ReconnectHost _reconnectHost;
        private readonly ReconnectClient _reconnectClient;
        private string _battleJson;
        private bool _leaving;
        private bool _inLobby;
        private bool _matchEnded;
        private bool _recovering;
        private bool _localLoaded;
        private bool _awaitingSteamHost;
        private float _connectDeadline;
        private int _attempt;
        private ReconnectTransport _clientTransport;
        private string _clientHost;
        private ulong _clientLobby;

        public bool HasRecovery => _reconnectClient.HasRecovery;
        public bool CanRejoinFromServerBrowser => _reconnectClient.CanRejoinFromServerBrowser;
        public bool RecoveryFromStartup => _reconnectClient.RecoveryFromStartup;
        public bool IsReconnecting => _recovering && Role == OnlineRole.Client && !HasBegun;
        public string RecoveryStatus => _reconnectClient.RecoveryStatus;

        public OnlineMatchService(IGameFlow gameCommand, OnlineRecoveryProgress recoveryProgress, SteamPlatform steam,
            ISkirmishLobbySetup lobbySetup, GameDefaultsData defaults)
        {
            _defaults = defaults;
            _lobbySetup = lobbySetup;
            _gameCommand = gameCommand;
            _recoveryProgress = recoveryProgress;
            _steam = steam;
            _transport = new OnlineTransport(steam, RegisterServerHandlers, OnServerDisconnect, RegisterClientHandlers,
                OnClientDisconnect);
            _reconnectHost = new ReconnectHost(_lobby, _loaded, Reject, BroadcastLobby,
                player => PlayerAbandoned?.Invoke(player), BattleStartFor);
            _reconnectClient = new ReconnectClient(steam);
        }

        public event Action Changed;
        /// <summary>Client: the host dropped during a battle; the battle returns to the menu.</summary>
        public event Action HostLeft;
        public event Action BattleBegun;
        /// <summary>Host: a client finished loading (start or rejoin); the battle sends it the baseline.</summary>
        public event Action<NetworkConnectionToClient> ClientLoaded;
        /// <summary>Host: a player stayed away past <see cref="RECONNECT_GRACE_SECONDS"/>; AI takes their slot.</summary>
        public event Action<PlayerId> PlayerAbandoned;
        /// <summary>Host: a client asked to change its own Skirmish row.</summary>
        public event Action<int, LobbySlotEditMessage> SlotEditRequested;

        public OnlineRole Role { get; private set; }
        public OnlineError LastError { get; private set; }
        public SteamPlatform Steam => _steam;
        public IReadOnlyList<LobbyMember> Members => _lobby.Members;
        public int LocalConnectionId { get; private set; }
        public int LocalSlotIndex { get; private set; } = -1;
        /// <summary>The setup screen the host picked; clients learn it from the first lobby state.</summary>
        public LobbyMode Mode { get; private set; }
        /// <summary>The host setup screen's lobby snapshot (JSON); empty until the host publishes one.</summary>
        public string SetupJson { get; private set; } = string.Empty;
        /// <summary>Client: the host accepted this PC and sent the lobby; host: always once hosting.</summary>
        public bool IsInLobby => Role == OnlineRole.Host || _inLobby;
        public bool AllReady => _lobby.AllReady;
        public bool IsSteamLobby => _steam.InLobby;
        /// <summary>Host: the KCP port friends use with Join by IP.</summary>
        public ushort Port => _transport.Port;
        public bool IsInBattle { get; private set; }
        public bool HasBegun { get; private set; }
        public int BattleGeneration { get; private set; }
        /// <summary>A restart is reloading the battle scene; the closing scene keeps the session.</summary>
        public bool IsReloading { get; private set; }
        public bool AllClientsLoaded
        {
            get
            {
                foreach (LobbyMember member in _lobby.Members)
                {
                    if (member.Connected && member.ConnectionId != OnlineLobby.HOST_CONNECTION_ID &&
                        !_loaded.Contains(member.ConnectionId)) return false;
                }

                return true;
            }
        }

        public void Initialize()
        {
            OnlineError recoveryError = _reconnectClient.LoadAtStartup();
            if (recoveryError != OnlineError.None) LastError = recoveryError;
            if (StartSteam()) _steam.TryJoinFromLaunchArgs();
        }

        /// <summary>Online screen: Steam started after the game, so Steam lobbies, invites and the Server Browser come back.</summary>
        public void RetrySteam()
        {
            if (Role != OnlineRole.None || _steam.IsInitialized)
                throw new InvalidOperationException("Steam can be retried only while it is off and outside a lobby.");
            LastError = StartSteam() ? OnlineError.None : OnlineError.SteamNotRunning;
            NotifyChanged();
        }

        private bool StartSteam()
        {
            if (!_steam.TryInitialize()) return false;
            _steam.JoinedHost += JoinSteamHost;
            _steam.TryBeginJoin = BeginSteamJoin;
            _steam.Failed += OnSteamFailed;
            // The Steam lobby (invite button) and in-game invites arrive later through Steam callbacks.
            _steam.HostLobbyReady += OnSteamLobbyReady;
            _steam.InviteReceived += NotifyChanged;
            _steam.AvatarLoaded += NotifyChanged;
            if (_transport.IsCreated) _transport.ApplySteamTransport();
            return true;
        }

        public void Tick()
        {
            _steam.Tick();
            for (int i = _pendingKicks.Count - 1; i >= 0; i--)
            {
                if (Time.unscaledTime < _pendingKicks[i].At) continue;
                _pendingKicks[i].Connection.Disconnect();
                _pendingKicks.RemoveAt(i);
            }

            _transport.TickDelayedStops();
            if (Role == OnlineRole.Client && !IsInBattle && _connectDeadline > 0f &&
                Time.unscaledTime >= _connectDeadline)
            {
                Fail(OnlineError.ConnectionFailed);
                DisconnectClient();
            }
            if (IsReconnecting && _reconnectClient.TickCountdown(_localLoaded)) NotifyChanged();
            if (Role == OnlineRole.Host) _reconnectHost.ExpireReservations();
        }

        public void LateDispose()
        {
            // Quitting the application is not an explicit Leave: the saved record survives for the next launch's
            // Rejoin previous match, and no LobbyLeaveMessage revokes the credential on the host.
            if (Role == OnlineRole.Host) Leave();
            else if (Role == OnlineRole.Client) StopClientWithoutLeave();
            _steam.Shutdown();
            _transport.Destroy();
        }

        /// <summary>Creates the persistent network object; called when the player picks Online.</summary>
        public void EnterOnline() => _transport.EnterOnline();

        /// <summary>
        /// Hosts a Skirmish lobby reachable by IP; a <paramref name="steamLobby"/> (Steam required) is also listed in
        /// the Server Browser and takes Steam invites. The host picks the mode in the lobby (<see cref="SwitchLobbyMode"/>).
        /// </summary>
        public void HostLobby(bool steamLobby)
        {
            if (steamLobby && !_steam.IsInitialized)
                throw new InvalidOperationException("A Steam lobby needs Steam running.");
            Leave();
            EnterOnline();
            ResetMatch(OnlineRole.Host);
            _reconnectHost.BeginMatch();
            Mode = LobbyMode.Skirmish;
            int capacity = CapacityOf(Mode);
            _lobby.Reset(_steam.PersonaName, _steam.LocalSteamId, capacity);
            _transport.StartHost(steamLobby);
            if (steamLobby) _steam.CreateLobby(capacity, Mode.ToString());
            BroadcastLobby();
        }

        /// <summary>Host, in the lobby: Survival seats fewer members, so it is refused while too many are in.</summary>
        public bool CanSwitchLobbyMode(LobbyMode mode) => Role == OnlineRole.Host && !IsInBattle &&
            mode != LobbyMode.None && _lobby.Members.Count <= CapacityOf(mode);

        /// <summary>Host: every member sees the new mode's setup screen and confirms ready again.</summary>
        public void SwitchLobbyMode(LobbyMode mode)
        {
            if (!CanSwitchLobbyMode(mode))
                throw new InvalidOperationException($"The lobby cannot switch to {mode} now.");
            if (mode == Mode) return;
            Mode = mode;
            SetupJson = string.Empty;
            _lobby.ChangeCapacity(CapacityOf(mode));
            if (_steam.IsInitialized) _steam.UpdateHostedLobby(_lobby.Capacity, mode.ToString());
            BroadcastLobby();
        }

        /// <summary>Server Browser: joins a listed Steam lobby; the join reports through <see cref="Changed"/>.</summary>
        public void JoinListedLobby(SteamLobbyListing lobby)
        {
            ClearError();
            _steam.Join(lobby.Id);
        }

        public void JoinByIp(string address)
        {
            if (HasRecovery && _reconnectClient.Record.Transport == ReconnectTransport.Kcp &&
                string.Equals(_reconnectClient.Record.Host, address, StringComparison.OrdinalIgnoreCase))
            {
                EnterOnline();
                if (_reconnectClient.Record.Port == _transport.Port)
                {
                    Reconnect();
                    return;
                }
            }
            Leave();
            StartClient(ReconnectTransport.Kcp, address, 0);
        }

        private void StartClient(ReconnectTransport transport, string host, ulong lobby)
        {
            EnterOnline();
            ResetMatch(OnlineRole.Client);
            _clientTransport = transport;
            _clientHost = host;
            _clientLobby = lobby;
            _connectDeadline = Time.unscaledTime + CONNECT_TIMEOUT_SECONDS;
            _transport.StartClient(transport, host);
            NotifyChanged();
        }

        public void Reconnect()
        {
            if (!HasRecovery || IsReconnecting || Role != OnlineRole.None) return;
            if (_reconnectClient.Record.Transport == ReconnectTransport.Steam && !_steam.IsInitialized)
            {
                Fail(OnlineError.SteamNotRunning);
                return;
            }
            if (_reconnectClient.Record.Transport == ReconnectTransport.Steam &&
                _reconnectClient.Record.SteamId != _steam.LocalSteamId)
            {
                ClearRecovery();
                Fail(OnlineError.ReconnectRejected);
                return;
            }
            _recovering = true;
            _reconnectClient.RecoveryStatus = "Connecting - checking session";
            _reconnectClient.SetDeadline(0f);
            EnterOnline();
            _transport.Port = _reconnectClient.Record.Port;
            StartClient(_reconnectClient.Record.Transport, _reconnectClient.Record.Host, _reconnectClient.Record.LobbyId);
        }

        public void DismissRecovery()
        {
            bool wasInBattle = IsInBattle;
            Leave();
            if (LastError != OnlineError.RecoveryStorageFailed) LastError = OnlineError.None;
            NotifyChanged();
            if (wasInBattle) HostLeft?.Invoke();
        }

        public void SuspendBattle()
        {
            if (Role != OnlineRole.Client || !IsInBattle || !HasRecovery || _matchEnded) return;
            _reconnectClient.RecoveryFromStartup = false;
            ReturnToRecovery("You left the battle. Rejoin before the host's 5-minute window ends.");
        }

        public void CancelReconnect()
        {
            if (!IsReconnecting || IsInBattle) return;
            ReturnToRecovery("Reconnect to check the host's session, or Leave to dismiss it.");
        }

        private void ReturnToRecovery(string status)
        {
            StopClientWithoutLeave();
            _steam.Leave();
            _steam.ClearPresence();
            ResetMatch(OnlineRole.None);
            LastError = OnlineError.None;
            _reconnectClient.RecoveryStatus = status;
            NotifyChanged();
        }

        private void StopClientWithoutLeave()
        {
            _attempt++;
            _awaitingSteamHost = false;
            _recovering = false;
            NetworkClient.OnConnectedEvent -= SendHello;
            _leaving = true;
            _transport.StopClient();
            _leaving = false;
        }

        public void Leave()
        {
            ClearRecovery();
            CloseSession();
        }

        /// <summary>
        /// Lobby Leave or Back while joining. A saved battle from another host stays recoverable; leaving the saved
        /// battle's own session or rejoin attempt dismisses it like <see cref="Leave"/>.
        /// </summary>
        public void LeaveLobby()
        {
            if (!HasRecovery || IsInBattle || _recovering)
            {
                Leave();
                return;
            }
            _reconnectClient.RecoveryStatus = "Reconnect to check the host's session, or Leave to dismiss it.";
            CloseSession();
        }

        private void CloseSession()
        {
            _attempt++;
            _awaitingSteamHost = false;
            _recovering = false;
            NetworkClient.OnConnectedEvent -= SendHello;
            _leaving = true;
            if (Role == OnlineRole.Host)
            {
                foreach (NetworkConnectionToClient connection in NetworkServer.connections.Values)
                    if (connection != NetworkServer.localConnection)
                        connection.Send(new LobbyRejectedMessage { Reason = OnlineError.HostLeft });
                // Allow the reliable announcement to flush before closing the transport.
                _transport.StopHostAt(Time.unscaledTime + KICK_DISCONNECT_DELAY);
            }
            else if (Role == OnlineRole.Client)
            {
                if (NetworkClient.isConnected)
                {
                    NetworkClient.Send(new LobbyLeaveMessage());
                    _transport.StopClientAt(Time.unscaledTime + KICK_DISCONNECT_DELAY);
                }
                else _transport.StopClient();
            }
            _steam.Leave();
            _steam.ClearPresence();
            _leaving = false;
            ResetMatch(OnlineRole.None);
            NotifyChanged();
        }

        private void ClearRecovery()
        {
            // _recovering promises the record is set (SendHello reads its MatchId): clear both together.
            _recovering = false;
            OnlineError storageError = _reconnectClient.Clear();
            if (storageError != OnlineError.None) LastError = storageError;
        }

        public void MarkMatchEnded()
        {
            _matchEnded = true;
            _reconnectHost.ClearReservations();
            ClearRecovery();
        }

        public void SetReady(bool ready) => NetworkClient.Send(new LobbyReadyMessage { Ready = ready });

        /// <summary>Client: asks the host to change this PC's Skirmish row.</summary>
        public void SendSlotEdit(int faction, int team, int color) =>
            NetworkClient.Send(new LobbySlotEditMessage { Faction = faction, Team = team, Color = color });

        /// <summary>Host: the setup screen changed; every client gets the new snapshot.</summary>
        public void PublishSetup(string setupJson)
        {
            if (setupJson == SetupJson) return;
            SetupJson = setupJson;
            BroadcastLobby();
        }

        /// <summary>The member leaves the lobby at once, so its row frees before the delayed disconnect.</summary>
        public void Kick(int connectionId)
        {
            if (!NetworkServer.connections.TryGetValue(connectionId, out NetworkConnectionToClient connection)) return;
            if (_lobby.TryGetMember(connectionId, out LobbyMember member))
            {
                _reconnectHost.Revoke(_lobby.GetReconnectCredential(connectionId), OnlineError.Kicked);
                _reconnectHost.RemoveReservation(member.SlotIndex);
                if (IsInBattle) PlayerAbandoned?.Invoke(new PlayerId(member.SlotIndex));
            }
            _lobby.Remove(connectionId);
            _loaded.Remove(connectionId);
            Reject(connection, OnlineError.Kicked);
            BroadcastLobby();
        }

        public bool TryGetLocalSlot(out PlayerId player)
        {
            player = PlayerId.None;
            if (!IsInBattle) return false;
            player = new PlayerId(LocalSlotIndex);
            return true;
        }

        /// <summary>Host: this PC's IPv4 addresses, shown so friends can Join by IP.</summary>
        public IReadOnlyList<string> LocalAddresses() => Dns.GetHostAddresses(Dns.GetHostName())
            .Where(address => address.AddressFamily == AddressFamily.InterNetwork)
            .Select(address => address.ToString())
            .ToArray();

        public void ClearError()
        {
            LastError = OnlineError.None;
            NotifyChanged();
        }

        /// <summary>
        /// Host, Skirmish: every member already sits in a Human row; <paramref name="memberSlots"/> maps each
        /// member's connection id to its slot index in <paramref name="battle"/>.
        /// </summary>
        public void StartSkirmish(BattleDefinition battle, IReadOnlyDictionary<int, int> memberSlots)
        {
            _lobby.AssignSlots(memberSlots);
            StartBattle(battle);
        }

        /// <summary>Host, Survival: adds a co-op human per member (<see cref="OnlineLineup"/>), host first.</summary>
        public bool TryStartSurvival(BattleDefinition setup)
        {
            if (!OnlineLineup.TryFit(setup, _lobby.Members.Count, out BattleDefinition battle, out OnlineError error))
            {
                Fail(error);
                return false;
            }

            if (!_lobby.TryAssignSlots(battle.Slots)) throw new InvalidOperationException(
                "The fitted line-up must hold a Human slot for every lobby member.");
            StartBattle(battle);
            return true;
        }

        private void StartBattle(BattleDefinition battle)
        {
            ClearError();
            if (_steam.IsInitialized) _steam.SetHostedLobbyInBattle(true);
            _battleJson = JsonUtility.ToJson(BattleSetupSave.From(battle));
            foreach (LobbyMember member in _lobby.Members)
            {
                if (member.ConnectionId == OnlineLobby.HOST_CONNECTION_ID) LocalSlotIndex = member.SlotIndex;
                else
                    NetworkServer.connections[member.ConnectionId].Send(
                        BattleStartFor(member.ConnectionId, member.SlotIndex));
            }

            BeginBattleLoad();
            _gameCommand.StartBattle(battle);
        }

        /// <summary>
        /// Host, in battle: every connected member reloads the same battle with its slot; members still in their
        /// reconnect grace get it when they rejoin.
        /// </summary>
        public void RestartMatch(BattleDefinition battle)
        {
            if (Role != OnlineRole.Host || !IsInBattle)
                throw new InvalidOperationException("Only the host restarts an online battle.");
            _battleJson = JsonUtility.ToJson(BattleSetupSave.From(battle));
            foreach (LobbyMember member in _lobby.Members)
            {
                if (member.ConnectionId == OnlineLobby.HOST_CONNECTION_ID ||
                    !NetworkServer.connections.TryGetValue(member.ConnectionId, out NetworkConnectionToClient connection))
                    continue;
                connection.Send(BattleStartFor(member.ConnectionId, member.SlotIndex));
            }

            _matchEnded = false;
            IsReloading = true;
            BeginBattleLoad();
            _gameCommand.StartBattle(battle);
        }

        /// <summary>The battle scope's session; the offline one when no online match is loading.</summary>
        public IMatchSession CreateSession(Func<IMatchSession> offline) =>
            IsInBattle ? new OnlineSession(Role == OnlineRole.Host, new PlayerId(LocalSlotIndex)) : offline();

        /// <summary>The battle scene finished loading on this PC.</summary>
        public void NotifyLocalLoaded()
        {
            if (Role == OnlineRole.Client)
            {
                _localLoaded = true;
                _reconnectClient.ResetCountdownText();
                _reconnectClient.RecoveryStatus = "Synchronizing";
                NetworkClient.Send(new BattleLoadedMessage());
                NotifyChanged();
            }
        }

        /// <summary>Host: clients have loaded (or Force Start); client: the host's begin message arrived.</summary>
        public void MarkBegun()
        {
            _steam.SetStatus(Mode == LobbyMode.Survival ? "Survival co-op battle" : "Skirmish battle");
            IsReloading = false;
            HasBegun = true;
            if (Role == OnlineRole.Client)
            {
                NetworkClient.Send(new BattleSynchronizedMessage());
                _recovering = false;
                _reconnectClient.RecoveryFromStartup = false;
                _reconnectClient.RecoveryStatus = "Playing";
            }
            BattleBegun?.Invoke();
            NotifyChanged();
        }

        /// <summary>Host: this remote client reported the battle scene loaded, so it has the battle handlers.
        /// Never true for the host's own local connection.</summary>
        public bool IsBattleLoaded(NetworkConnectionToClient connection) => _loaded.Contains(connection.connectionId);

        public bool TryGetPlayer(int connectionId, out PlayerId player)
        {
            player = PlayerId.None;
            if (!_lobby.TryGetMember(connectionId, out LobbyMember member) || member.SlotIndex < 0) return false;
            player = new PlayerId(member.SlotIndex);
            return true;
        }

        private void RegisterServerHandlers()
        {
            NetworkServer.RegisterHandler<LobbyHelloMessage>(OnHello);
            NetworkServer.RegisterHandler<LobbyReadyMessage>(OnReady);
            NetworkServer.RegisterHandler<LobbySlotEditMessage>(OnSlotEdit);
            NetworkServer.RegisterHandler<BattleLoadedMessage>(OnClientLoaded);
            NetworkServer.RegisterHandler<BattleSynchronizedMessage>(OnClientSynchronized);
            NetworkServer.RegisterHandler<LobbyLeaveMessage>(OnClientLeave);
        }

        private void OnClientLeave(NetworkConnectionToClient connection, LobbyLeaveMessage message)
        {
            if (Role != OnlineRole.Host || !_lobby.TryGetMember(connection.connectionId, out LobbyMember member)) return;
            _reconnectHost.Revoke(_lobby.GetReconnectCredential(connection.connectionId), OnlineError.ReconnectRejected);
            _lobby.Remove(connection.connectionId);
            _loaded.Remove(connection.connectionId);
            _reconnectHost.RemoveReservation(member.SlotIndex);
            if (IsInBattle) PlayerAbandoned?.Invoke(new PlayerId(member.SlotIndex));
            connection.Disconnect();
            BroadcastLobby();
        }

        private void OnClientSynchronized(NetworkConnectionToClient connection, BattleSynchronizedMessage message)
        {
            if (Role != OnlineRole.Host) return;
            _reconnectHost.ExpireReservations();
            if (HasBegun && _loaded.Contains(connection.connectionId) &&
                TryGetPlayer(connection.connectionId, out PlayerId player))
                _reconnectHost.CompleteReservation(player.Index);
        }

        private void RegisterClientHandlers()
        {
            int attempt = _attempt;
            NetworkClient.RegisterHandler<LobbyStateMessage>(message =>
            {
                if (attempt == _attempt && Role == OnlineRole.Client) OnLobbyState(message);
            });
            NetworkClient.RegisterHandler<LobbyRejectedMessage>(message =>
            {
                if (attempt != _attempt || Role != OnlineRole.Client) return;
                if (_recovering || IsInBattle) ClearRecovery();
                Fail(message.Reason);
                DisconnectClient();
            });
            NetworkClient.RegisterHandler<BattleStartMessage>(message =>
            {
                if (attempt == _attempt && Role == OnlineRole.Client) OnBattleStart(message);
            });
            NetworkClient.RegisterHandler<BattleBeginMessage>(_ =>
            {
                if (attempt == _attempt && Role == OnlineRole.Client && IsInBattle) MarkBegun();
            });
            if (Role == OnlineRole.Client) NetworkClient.OnConnectedEvent += SendHello;
        }

        private void SendHello()
        {
            NetworkClient.OnConnectedEvent -= SendHello;
            NetworkClient.Send(new LobbyHelloMessage
                { Name = _steam.PersonaName, Version = Application.version, SteamId = _steam.LocalSteamId,
                    Protocol = LOBBY_PROTOCOL_VERSION, MatchId = _recovering ? _reconnectClient.Record.MatchId : string.Empty,
                    Credential = _recovering ? _reconnectClient.Record.Credential : string.Empty });
        }

        private void OnHello(NetworkConnectionToClient connection, LobbyHelloMessage hello)
        {
            if (Role != OnlineRole.Host) return;
            if (hello.Version != Application.version || hello.Protocol != LOBBY_PROTOCOL_VERSION)
            {
                Reject(connection, OnlineError.VersionMismatch);
                return;
            }

            if (!string.IsNullOrEmpty(hello.Credential))
            {
                _reconnectHost.ExpireReservations();
                if (hello.MatchId != _reconnectHost.MatchId || _matchEnded || !IsInBattle)
                {
                    Reject(connection, OnlineError.MatchEnded);
                    return;
                }
                _reconnectHost.Rejoin(connection, hello);
                return;
            }
            if (IsInBattle)
            {
                Reject(connection, OnlineError.BattleInProgress);
                return;
            }
            if (_lobby.TryGetMember(connection.connectionId, out _)) return;

            if (_lobby.IsFull)
            {
                Reject(connection, OnlineError.LobbyFull);
                return;
            }

            _lobby.Add(connection.connectionId, hello.Name, VerifiedSteamId(connection));
            BroadcastLobby();
        }

        private void OnReady(NetworkConnectionToClient connection, LobbyReadyMessage message)
        {
            if (Role != OnlineRole.Host || IsInBattle) return;
            _lobby.SetReady(connection.connectionId, message.Ready);
            BroadcastLobby();
        }

        private void OnSlotEdit(NetworkConnectionToClient connection, LobbySlotEditMessage message)
        {
            if (Role == OnlineRole.Host && !IsInBattle && _lobby.TryGetMember(connection.connectionId, out _))
                SlotEditRequested?.Invoke(connection.connectionId, message);
        }

        private void OnClientLoaded(NetworkConnectionToClient connection, BattleLoadedMessage message)
        {
            if (Role != OnlineRole.Host) return;
            _reconnectHost.ExpireReservations();
            if (!IsInBattle || !_lobby.TryGetMember(connection.connectionId, out _)) return;
            if (!_loaded.Add(connection.connectionId)) return;
            ClientLoaded?.Invoke(connection);
            NotifyChanged();
        }

        private void OnServerDisconnect(NetworkConnectionToClient connection)
        {
            if (Role != OnlineRole.Host) return;
            _loaded.Remove(connection.connectionId);
            if (IsInBattle && _lobby.TryGetMember(connection.connectionId, out LobbyMember member))
            {
                _lobby.MarkDisconnected(connection.connectionId);
                if (member.SlotIndex >= 0 && !_matchEnded) _reconnectHost.MarkDisconnected(member.SlotIndex);
            }
            else
            {
                _lobby.Remove(connection.connectionId);
            }

            BroadcastLobby();
        }

        private void OnLobbyState(LobbyStateMessage message)
        {
            _lobby.Replace(message.Members);
            LocalConnectionId = message.YourConnectionId;
            Mode = message.Mode;
            SetupJson = message.SetupJson;
            _inLobby = true;
            _connectDeadline = 0f;
            if (!IsInBattle) _steam.SetStatus(LobbyStatus());
            NotifyChanged();
        }

        private void OnBattleStart(BattleStartMessage message)
        {
            _connectDeadline = 0f;
            _reconnectClient.SetDeadline(_recovering ? Time.unscaledTime + message.RecoverySeconds : 0f);
            _reconnectClient.ResetCountdownText();
            OnlineError saveError = _reconnectClient.Save(new ReconnectSessionRecord
            {
                Transport = _clientTransport, Host = _clientHost, Port = _transport.Port, LobbyId = _clientLobby,
                SteamId = _clientTransport == ReconnectTransport.Steam ? _steam.LocalSteamId : 0UL,
                MatchId = message.MatchId, Credential = message.Credential, SlotIndex = message.LocalSlotIndex
            });
            if (saveError != OnlineError.None) Fail(saveError);
            _reconnectClient.RecoveryStatus = "Loading battle";
            BattleDefinition battle = JsonUtility.FromJson<BattleSetupSave>(message.SetupJson)
                .Rebuild(_defaults.SurvivalPlanet);
            // A start that arrives during a battle is the host's restart.
            IsReloading = IsInBattle;
            LocalSlotIndex = message.LocalSlotIndex;
            BeginBattleLoad();
            NotifyChanged();
            _gameCommand.StartBattle(battle);
        }

        private void OnClientDisconnect()
        {
            if (_leaving || Role != OnlineRole.Client) return;
            bool wasInBattle = IsInBattle;
            NetworkClient.OnConnectedEvent -= SendHello;
            // No lobby state yet: the host was never reached.
            if (LastError == OnlineError.None) LastError = _inLobby || HasRecovery ? OnlineError.ConnectionLost : OnlineError.ConnectionFailed;
            _attempt++;
            _awaitingSteamHost = false;
            _recovering = false;
            if (HasRecovery) _reconnectClient.RecoveryStatus = "Reconnect to check the host's session, or Leave to dismiss it.";
            _steam.Leave();
            _steam.ClearPresence();
            ResetMatch(OnlineRole.None);
            NotifyChanged();
            if (wasInBattle) HostLeft?.Invoke();
        }

        private void DisconnectClient()
        {
            // Mirror's manager completes transport cleanup before this service resets its state.
            _transport.StopClient();
            if (Role == OnlineRole.Client) OnClientDisconnect();
        }

        private void JoinSteamHost(string hostSteamId)
        {
            if (!_awaitingSteamHost) return;
            _awaitingSteamHost = false;
            // Keep the previous battle recoverable while joining an unrelated Steam lobby.
            _recovering = HasRecovery && _reconnectClient.Record.Transport == ReconnectTransport.Steam &&
                _reconnectClient.Record.LobbyId == _steam.LobbyId && _reconnectClient.Record.Host == hostSteamId;
            if (_recovering)
            {
                if (_reconnectClient.Record.SteamId != _steam.LocalSteamId)
                {
                    ClearRecovery();
                    Fail(OnlineError.ReconnectRejected);
                    DisconnectClient();
                    return;
                }
                _reconnectClient.SetDeadline(0f);
                _reconnectClient.RecoveryStatus = "Connecting - checking session";
            }
            StartClient(ReconnectTransport.Steam, hostSteamId, _steam.LobbyId);
        }

        private bool BeginSteamJoin(ulong lobbyId)
        {
            if (IsInBattle)
            {
                ulong currentLobby = Role == OnlineRole.Host ? _steam.LobbyId : _clientLobby;
                if (lobbyId != 0 && lobbyId == currentLobby) return false;
                if (Role == OnlineRole.Client && HasRecovery) SuspendBattle();
                else Leave();
                HostLeft?.Invoke();
            }
            if (Role == OnlineRole.Client) StopClientWithoutLeave();
            else if (Role == OnlineRole.Host) Leave();
            _steam.Leave();
            EnterOnline();
            ResetMatch(OnlineRole.Client);
            _awaitingSteamHost = true;
            _connectDeadline = Time.unscaledTime + CONNECT_TIMEOUT_SECONDS;
            NotifyChanged();
            return true;
        }

        private void OnSteamFailed(OnlineError error)
        {
            Fail(error);
            if (Role == OnlineRole.Client) DisconnectClient();
        }

        // Fizzy returns the authenticated remote CSteamID; KCP returns a dotted/IPv6 address.
        // Never trust the SteamId supplied in LobbyHelloMessage.
        private static ulong VerifiedSteamId(NetworkConnectionToClient connection) =>
            ulong.TryParse(connection.address, out ulong steamId) ? steamId : 0UL;

        private BattleStartMessage BattleStartFor(int connectionId, int slot, float recoverySeconds = 0f) =>
            new BattleStartMessage
            {
                SetupJson = _battleJson, LocalSlotIndex = slot, MatchId = _reconnectHost.MatchId,
                Credential = _lobby.GetReconnectCredential(connectionId), RecoverySeconds = recoverySeconds
            };

        private void Reject(NetworkConnectionToClient connection, OnlineError reason)
        {
            if (DiagnosticsSwitches.DetailedConsoleLogs) Debug.Log($"[Online] Connection {connection.connectionId} rejected: {reason}.");
            connection.Send(new LobbyRejectedMessage { Reason = reason });
            _pendingKicks.Add((connection, Time.unscaledTime + KICK_DISCONNECT_DELAY));
        }

        private static int CapacityOf(LobbyMode mode) =>
            mode == LobbyMode.Survival ? OnlineLineup.MAX_SURVIVAL_HUMANS : OnlineLobby.MAX_MEMBERS;

        private string LobbyStatus() => $"In {Mode} lobby {_lobby.Members.Count}/{_lobby.Capacity}";

        // Seat every accepted member before publishing; lobby correctness must not depend on a visible UI.
        private void SynchronizeSkirmishSetup()
        {
            SetupJson = _lobbySetup.Seat(SetupJson, OnlineLobby.HOST_CONNECTION_ID, _steam.PersonaName, _lobby.Members
                .Where(member => member.Connected)
                .Select(member => new SkirmishLobbySeat(member.ConnectionId, member.Name, member.Ready, member.SteamId))
                .ToList());
        }

        private void BroadcastLobby()
        {
            if (Role == OnlineRole.Host && !IsInBattle)
            {
                if (Mode == LobbyMode.Skirmish) SynchronizeSkirmishSetup();
                _steam.SetStatus(LobbyStatus());
            }
            LobbyMember[] members = new LobbyMember[_lobby.Members.Count];
            for (int i = 0; i < members.Length; i++) members[i] = _lobby.Members[i];
            foreach (NetworkConnectionToClient connection in NetworkServer.connections.Values)
            {
                if (connection == NetworkServer.localConnection || !_lobby.TryGetMember(connection.connectionId, out _)) continue;
                connection.Send(new LobbyStateMessage
                {
                    Members = members, YourConnectionId = connection.connectionId, Mode = Mode, SetupJson = SetupJson
                });
            }

            NotifyChanged();
        }

        private void BeginBattleLoad()
        {
            BattleGeneration++;
            IsInBattle = true;
            _localLoaded = false;
            HasBegun = false;
            _loaded.Clear();
        }

        private void ResetMatch(OnlineRole role)
        {
            BattleGeneration++;
            Role = role;
            IsInBattle = false;
            HasBegun = false;
            IsReloading = false;
            _inLobby = false;
            Mode = LobbyMode.None;
            SetupJson = string.Empty;
            LocalSlotIndex = -1;
            _loaded.Clear();
            _pendingKicks.Clear();
            _reconnectHost.Reset();
            _matchEnded = false;
            _connectDeadline = 0f;
            if (role != OnlineRole.None) LastError = OnlineError.None;
        }

        private void OnSteamLobbyReady(string hostSteamId) => NotifyChanged();

        private void NotifyChanged()
        {
            _recoveryProgress.Set(IsReconnecting, RecoveryStatus);
            Changed?.Invoke();
        }

        private void Fail(OnlineError error)
        {
            LastError = error;
            NotifyChanged();
        }
    }
}
