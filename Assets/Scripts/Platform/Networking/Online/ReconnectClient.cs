using System;
using System.IO;
using UnityEngine;

namespace EmpireAtWar.Platform.Networking
{
    /// <summary>
    /// Client side of reconnect for <see cref="OnlineMatchService"/>: the saved session record and its file, the
    /// recovery status text and the host's rejoin countdown. The rejoin flow itself stays in the service, because it
    /// resets the shared session state.
    /// </summary>
    internal sealed class ReconnectClient
    {
        private readonly SteamPlatform _steam;
        private ReconnectSessionStore _recoveryStore;
        private ReconnectSessionRecord _recovery;
        private float _recoveryDeadline;
        private int _shownRecoverySeconds = -1;

        internal ReconnectClient(SteamPlatform steam)
        {
            _steam = steam;
            _recoveryStore = new ReconnectSessionStore(Application.persistentDataPath);
        }

        internal ReconnectSessionRecord Record => _recovery;
        internal bool HasRecovery => _recovery != null;
        internal bool CanRejoinFromServerBrowser => HasRecovery && _recovery.Transport == ReconnectTransport.Steam &&
            _recovery.LobbyId != 0 && _steam.IsInitialized && _recovery.SteamId == _steam.LocalSteamId;
        internal bool RecoveryFromStartup { get; set; }
        internal string RecoveryStatus { get; set; } = string.Empty;

        /// <summary>Loads the previous launch's record; returns the error to report, or <see cref="OnlineError.None"/>.</summary>
        internal OnlineError LoadAtStartup()
        {
            try
            {
                if (_recoveryStore.TryLoad(out _recovery, out string error))
                {
                    RecoveryFromStartup = true;
                    RecoveryStatus = "Rejoin previous match";
                }
                else if (!string.IsNullOrEmpty(error)) return OnlineError.RecoveryRecordInvalid;
            }
            catch (IOException) { return OnlineError.RecoveryStorageFailed; }
            catch (UnauthorizedAccessException) { return OnlineError.RecoveryStorageFailed; }
            return OnlineError.None;
        }

        /// <summary>Keeps and saves the record; returns the storage error, or <see cref="OnlineError.None"/>.</summary>
        internal OnlineError Save(ReconnectSessionRecord record)
        {
            _recovery = record;
            try { _recoveryStore.Save(_recovery); }
            catch (IOException) { return OnlineError.RecoveryStorageFailed; }
            catch (UnauthorizedAccessException) { return OnlineError.RecoveryStorageFailed; }
            return OnlineError.None;
        }

        /// <summary>Forgets and deletes the record; returns the storage error, or <see cref="OnlineError.None"/>.</summary>
        internal OnlineError Clear()
        {
            _recovery = null;
            RecoveryFromStartup = false;
            RecoveryStatus = string.Empty;
            try { _recoveryStore.Clear(); }
            catch (IOException) { return OnlineError.RecoveryStorageFailed; }
            catch (UnauthorizedAccessException) { return OnlineError.RecoveryStorageFailed; }
            return OnlineError.None;
        }

        internal void SetDeadline(float deadline) => _recoveryDeadline = deadline;

        internal void ResetCountdownText() => _shownRecoverySeconds = -1;

        /// <summary>Updates the countdown status; true when the text changed.</summary>
        internal bool TickCountdown(bool localLoaded)
        {
            if (_recoveryDeadline > 0f)
            {
                int seconds = Mathf.CeilToInt(Mathf.Max(0f, _recoveryDeadline - Time.unscaledTime));
                // The countdown text changes once per second; rebuilding and notifying every frame only allocates.
                if (seconds != _shownRecoverySeconds)
                {
                    _shownRecoverySeconds = seconds;
                    RecoveryStatus = $"{(localLoaded ? "Synchronizing" : "Loading battle")} - host allowed {seconds} s";
                    return true;
                }
            }
            return false;
        }
    }
}
