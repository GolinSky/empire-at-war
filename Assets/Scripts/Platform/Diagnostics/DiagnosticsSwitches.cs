namespace EmpireAtWar.Platform.Diagnostics
{
    /// <summary>
    /// The player's Diagnostics settings, read by every log file writer and by the informational console lines.
    /// Set only by <see cref="DiagnosticsSettingsApplier"/>; on until settings load.
    /// </summary>
    public static class DiagnosticsSwitches
    {
        public static bool WriteBattleLogFiles { get; private set; } = true;
        public static bool DetailedConsoleLogs { get; private set; } = true;

        internal static void Apply(bool writeBattleLogFiles, bool detailedConsoleLogs)
        {
            WriteBattleLogFiles = writeBattleLogFiles;
            DetailedConsoleLogs = detailedConsoleLogs;
        }
    }
}
