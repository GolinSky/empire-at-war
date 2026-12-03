using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Services.Networking.Online.Messages;
using Mirror;
using EmpireAtWar.Platform.Diagnostics;
using UnityEngine;

namespace EmpireAtWar.Platform.Networking
{
    /// <summary>
    /// Host side of reconnect for <see cref="OnlineMatchService"/>: the match id, the seats held for disconnected
    /// players, revoked credentials, reservation expiry and the credential (rejoin) branch of the lobby hello.
    /// </summary>
    internal sealed class ReconnectHost
    {
        private readonly OnlineLobby _lobby;
        private readonly HashSet<int> _loaded;
        private readonly Action<NetworkConnectionToClient, OnlineError> _reject;
        private readonly Action _broadcastLobby;
        private readonly Action<PlayerId> _playerAbandoned;
        private readonly Func<int, int, float, BattleStartMessage> _battleStartFor;
        private readonly ReconnectReservations _reservations = new ReconnectReservations();
        private readonly Dictionary<string, OnlineError> _revokedCredentials = new Dictionary<string, OnlineError>();
        private string _matchId;

        internal ReconnectHost(OnlineLobby lobby, HashSet<int> loaded, Action<NetworkConnectionToClient, OnlineError> reject,
            Action broadcastLobby, Action<PlayerId> playerAbandoned, Func<int, int, float, BattleStartMessage> battleStartFor)
        {
            _lobby = lobby;
            _loaded = loaded;
            _reject = reject;
            _broadcastLobby = broadcastLobby;
            _playerAbandoned = playerAbandoned;
            _battleStartFor = battleStartFor;
        }

        internal string MatchId => _matchId;

        internal void BeginMatch() => _matchId = Guid.NewGuid().ToString("N");

        internal void ExpireReservations()
        {
            if (_reservations.Count == 0) return;
            foreach (int slot in _reservations.Expired(Time.unscaledTime))
            {
                LobbyMember member = _lobby.Members.First(candidate => candidate.SlotIndex == slot);
                _revokedCredentials[_lobby.GetReconnectCredential(member.ConnectionId)] = OnlineError.ReconnectExpired;
                _reservations.Remove(slot);
                _lobby.RemoveAbandoned(slot);
                _loaded.Remove(member.ConnectionId);
                if (NetworkServer.connections.TryGetValue(member.ConnectionId, out NetworkConnectionToClient connection))
                    _reject(connection, OnlineError.ReconnectExpired);
                _broadcastLobby();
                _playerAbandoned(new PlayerId(slot));
            }
        }

        /// <summary>
        /// Host: a hello with a credential for this match. Rebinds the saved seat to the new connection and sends the
        /// battle start, or rejects the connection.
        /// </summary>
        internal void Rejoin(NetworkConnectionToClient connection, LobbyHelloMessage hello)
        {
            if (_revokedCredentials.TryGetValue(hello.Credential, out OnlineError revoked))
            {
                _reject(connection, revoked);
                return;
            }
            if (!_lobby.TryRebind(hello.Credential, VerifiedSteamId(connection), hello.Name,
                connection.connectionId, out int slot, out int previousConnection))
            {
                _reject(connection, OnlineError.ReconnectRejected);
                return;
            }
            if (!_reservations.TryAccept(slot, Time.unscaledTime))
                throw new InvalidOperationException("Expired reservations must be removed before rebind.");
            _loaded.Remove(previousConnection);
            if (previousConnection != connection.connectionId &&
                NetworkServer.connections.TryGetValue(previousConnection, out NetworkConnectionToClient stale))
                stale.Disconnect();
            if (DiagnosticsSwitches.DetailedConsoleLogs) Debug.Log($"[Online] Rejoin accepted for slot {slot}; remaining {_reservations.Remaining(slot, Time.unscaledTime):F0}s.");
            connection.Send(_battleStartFor(connection.connectionId, slot,
                _reservations.Remaining(slot, Time.unscaledTime)));
            _broadcastLobby();
        }

        internal void Revoke(string credential, OnlineError reason) => _revokedCredentials[credential] = reason;

        internal void RemoveReservation(int slot) => _reservations.Remove(slot);

        internal void MarkDisconnected(int slot) => _reservations.MarkDisconnected(slot, Time.unscaledTime);

        internal void CompleteReservation(int slot) => _reservations.Complete(slot);

        internal void ClearReservations() => _reservations.Clear();

        internal void Reset()
        {
            _reservations.Clear();
            _revokedCredentials.Clear();
        }

        // Copy of OnlineMatchService.VerifiedSteamId (W7: merge). Fizzy returns the authenticated remote CSteamID;
        // KCP returns a dotted/IPv6 address. Never trust the SteamId supplied in LobbyHelloMessage.
        private static ulong VerifiedSteamId(NetworkConnectionToClient connection) =>
            ulong.TryParse(connection.address, out ulong steamId) ? steamId : 0UL;
    }
}
