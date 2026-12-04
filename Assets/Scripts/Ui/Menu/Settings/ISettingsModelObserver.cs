using System;
using System.Collections.Generic;

namespace EmpireAtWar.Ui.Menu.Settings
{
    public interface ISettingsModelObserver
    {
        event Action Changed;

        SettingsChoice Quality { get; }
        SettingsChoice WindowMode { get; }
        SettingsChoice Resolution { get; }
        SettingsChoice Monitor { get; }
        SettingsChoice RefreshRate { get; }
        bool IsBusy { get; }
        SettingsChoice FrameRateLimit { get; }
        bool VSync { get; }
        bool NebulaEnabled { get; }
        float RenderResolution { get; }
        SettingsChoice Upscaler { get; }
        SettingsChoice AntiAliasing { get; }

        float MasterVolume { get; }
        float MusicVolume { get; }
        float VoiceVolume { get; }
        float SfxVolume { get; }
        bool MuteWhenUnfocused { get; }

        float PanSpeed { get; }
        float ZoomSpeed { get; }
        bool EdgeScrolling { get; }
        bool InvertZoom { get; }
        SettingsChoice SquadModifier { get; }

        bool AutoPowerAbilities { get; }
        bool ShowHints { get; }
        bool ShowFps { get; }
        bool ShareUsageData { get; }
        bool WriteBattleLogFiles { get; }
        bool DetailedConsoleLogs { get; }

        IReadOnlyList<KeyBindingRowState> Bindings { get; }

        bool IsDirty { get; }
        string StatusMessage { get; }
        SettingsPrompt Prompt { get; }
    }
}
