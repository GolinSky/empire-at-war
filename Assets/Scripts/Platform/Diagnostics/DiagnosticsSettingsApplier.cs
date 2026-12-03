using EmpireAtWar.Platform.Settings;

namespace EmpireAtWar.Platform.Diagnostics
{
    /// <summary>Pushes the saved Diagnostics settings into <see cref="DiagnosticsSwitches"/>.</summary>
    public sealed class DiagnosticsSettingsApplier : ISettingsApplier
    {
        public void Apply(SettingsData settings) =>
            DiagnosticsSwitches.Apply(settings.Diagnostics.WriteBattleLogFiles, settings.Diagnostics.DetailedConsoleLogs);
    }
}
