using System;
using System.Collections.Generic;
using System.Globalization;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Platform.Diagnostics;
using UnityEngine;

namespace EmpireAtWar.Battle.Flow
{
    /// <summary>
    /// Writer of persistentDataPath/BattleTelemetry/&lt;scene&gt;_&lt;time&gt;_ai.csv (one file per scene load). Battle code
    /// writes economy (humans included) and zone-owner rows here; EnemyAiTelemetry writes the AI rows through it.
    /// Release builds keep the compact log: only <see cref="_compactKinds"/> event rows, throttled kinds at most once per
    /// player every <see cref="COMPACT_INTERVAL"/> seconds, and only the newest <see cref="COMPACT_FILE_LIMIT"/> files.
    /// </summary>
    public static class AiTelemetryLog
    {
        public const float COMPACT_INTERVAL = 15f;
        private const int COMPACT_FILE_LIMIT = 20;
        private const string FILE_SUFFIX = "_ai.csv";
        private const string HEADER =
            "time,kind,player,faction,state,committed,ownShips,body,rallying,enemyShips,fleetAdvantage," +
            "localAdvantage,localThreat,baseThreat,category,counter,unit,price,money,reason";

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public static readonly bool IsCompact = false;
#else
        public static readonly bool IsCompact = true;
#endif
        private static readonly HashSet<string> _compactKinds = new HashSet<string>
        {
            "deployment", "deploymentBlocked", "deploymentForced", "deploymentEmergency", "economy", "station",
            "siteBuild", "placement", "placementDeferred", "recoveryMode", "surplusShip", "spawnBeacon", "patrolWing",
            "wingZoneLeft", "raidSkip", "captureBlocked", "zoneOwner", "zoneAlloc", "production-wait", "armadaResponse",
            // W57: counter-pick reasons, one order count per group per minute, and D3 drop requests.
            "counter-selection", "groupOrders", "reinforcementDrop",
            // Aggregated by the controller: one row per AI per minute at most, with the refund count.
            "capitalRefunded",
            // One row per AI task group per minute: the fleet's ships by job and grade in release battles too.
            "groupRoster",
            // J2 (battle 20261211_095512): what besieges the station, on and off and every 30 s while it lasts.
            "stationPressure",
            // Merchant Space Dock: captured, lost, a dock ship bought, a change of its capture priority; a few rows a battle.
            "dock"
        };

        /// <summary>Compact kinds written at most once per AI every <see cref="COMPACT_INTERVAL"/> seconds.</summary>
        private static readonly HashSet<string> _throttledKinds = new HashSet<string> { "zoneAlloc", "production-wait" };

        private static readonly TelemetryLog _log = new TelemetryLog(FILE_SUFFIX, HEADER, ClearState,
            "AI battle log stopped", IsCompact ? COMPACT_FILE_LIMIT : 0);
        private static readonly Dictionary<(PlayerId, string), float> _nextAllocation = new Dictionary<(PlayerId, string), float>();

        /// <summary>Raised when the log resets for a new file; writers drop their per-file state.</summary>
        public static event Action Reset;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Install() => _log.Install();

        private static void ClearState()
        {
            _nextAllocation.Clear();
            Reset?.Invoke();
        }

        public static void AppendLine(string line) => _log.AppendLine(line);

        /// <summary>
        /// An event row of <paramref name="kind"/> reaches the file in this build (play mode; a release build only for
        /// compact kinds): rows that cost work to build check it first.
        /// </summary>
        public static bool Writes(string kind) => Application.isPlaying && (!IsCompact || _compactKinds.Contains(kind));

        public static void RecordEvent(PlayerId player, FactionType faction, string kind, string reason)
        {
            if (!Application.isPlaying) return;
            if (IsCompact)
            {
                if (!_compactKinds.Contains(kind)) return;
                if (_throttledKinds.Contains(kind))
                {
                    if (_nextAllocation.TryGetValue((player, kind), out float next) && Time.time < next) return;
                    _nextAllocation[(player, kind)] = Time.time + COMPACT_INTERVAL;
                }
            }
            string[] columns = new string[20];
            columns[0] = Time.time.ToString("F1", CultureInfo.InvariantCulture);
            columns[1] = kind;
            columns[2] = player.ToString();
            columns[3] = FactionLogKeys.Get(faction);
            columns[19] = "\"" + reason.Replace("\"", "\"\"").Replace("\r", " ").Replace("\n", " ") + "\"";
            _log.AppendLine(string.Join(",", columns));
        }

        public static void RecordZoneOwner(PlayerId player, string id, PlayerId previousOwner, PlayerId owner,
            string kind)
        {
            RecordEvent(player, default, "zoneOwner",
                FormattableString.Invariant(
                    $"id={id};kind={kind};from={previousOwner};owner={owner};battleTime={BattleClock.CurrentElapsed:F1}"));
        }
    }
}
