namespace EmpireAtWar.Ui.Menu.Settings
{
    public interface ISettingsPresenter
    {
        void Close();

        void ApplySettings();

        void DiscardChanges();

        void ResetToDefaults();

        void SelectQualityPreset(int index);

        void SelectWindowMode(int index);

        void SelectResolution(int index);
        void SelectMonitor(int index);
        void SelectRefreshRate(int index);

        void SelectFrameRateLimit(int index);

        void SetVSync(bool isOn);
        void SetNebulaEnabled(bool isOn);
        void SetRenderResolution(float resolution);
        void SelectUpscaler(int index);
        void SelectAntiAliasing(int index);

        void SetMasterVolume(float volume);

        void SetMusicVolume(float volume);

        void SetVoiceVolume(float volume);

        void SetSfxVolume(float volume);

        void SetMuteWhenUnfocused(bool isOn);

        void SetPanSpeed(float multiplier);

        void SetZoomSpeed(float multiplier);

        void SetEdgeScrolling(bool isOn);

        void SetInvertZoom(bool isOn);

        void SelectSquadModifier(int index);

        void SetAutoPowerAbilities(bool isOn);

        void SetShowHints(bool isOn);

        void SetShowFps(bool isOn);

        /// <summary>Forgets which hints were seen; applies at once, from the next match.</summary>
        void ResetHints();

        void SetShareUsageData(bool isOn);

        void SetWriteBattleLogFiles(bool isOn);

        void SetDetailedConsoleLogs(bool isOn);

        void StartRebind(int row);

        void ResetBinding(int row);

        void ChoosePromptAction(SettingsPromptAction action);
    }
}
