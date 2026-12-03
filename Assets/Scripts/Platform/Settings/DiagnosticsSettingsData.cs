using System;
using UnityEngine;

namespace EmpireAtWar.Platform.Settings
{
    /// <summary>Log and telemetry switches; both on by default so a new install behaves as before.</summary>
    [Serializable]
    public sealed class DiagnosticsSettingsData
    {
        [SerializeField] private bool writeBattleLogFiles = true;
        [SerializeField] private bool detailedConsoleLogs = true;

        /// <summary>Battle CSV and JSON files: AI, orders, auto-power, squadrons, map, network, navigation failures.</summary>
        public bool WriteBattleLogFiles
        {
            get => writeBattleLogFiles;
            set => writeBattleLogFiles = value;
        }

        /// <summary>Informational console lines from AI, online play and Steam in release builds.</summary>
        public bool DetailedConsoleLogs
        {
            get => detailedConsoleLogs;
            set => detailedConsoleLogs = value;
        }

        public bool Matches(DiagnosticsSettingsData other)
        {
            return writeBattleLogFiles == other.writeBattleLogFiles && detailedConsoleLogs == other.detailedConsoleLogs;
        }
    }
}
