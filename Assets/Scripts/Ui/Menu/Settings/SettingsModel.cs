using System;
using System.Collections.Generic;
using EmpireAtWar.Core;

namespace EmpireAtWar.Ui.Menu.Settings
{
    /// <summary>Render state of the settings screen. Values mirror the settings draft; the presenter writes them.</summary>
    public class SettingsModel : Model, ISettingsModelObserver
    {
        public event Action Changed;

        public SettingsChoice Quality { get; private set; } = SettingsChoice.Empty;
        public SettingsChoice WindowMode { get; private set; } = SettingsChoice.Empty;
        public SettingsChoice Resolution { get; private set; } = SettingsChoice.Empty;
        public SettingsChoice Monitor { get; private set; } = SettingsChoice.Empty;
        public SettingsChoice RefreshRate { get; private set; } = SettingsChoice.Empty;
        public bool IsBusy { get; private set; }
        public SettingsChoice FrameRateLimit { get; private set; } = SettingsChoice.Empty;
        public bool VSync { get; private set; }
        public bool NebulaEnabled { get; private set; }
        public float RenderResolution { get; private set; } = 1f;
        public SettingsChoice Upscaler { get; private set; } = SettingsChoice.Empty;
        public SettingsChoice AntiAliasing { get; private set; } = SettingsChoice.Empty;

        public float MasterVolume { get; private set; }
        public float MusicVolume { get; private set; }
        public float VoiceVolume { get; private set; }
        public float SfxVolume { get; private set; }
        public bool MuteWhenUnfocused { get; private set; }

        public float PanSpeed { get; private set; }
        public float ZoomSpeed { get; private set; }
        public bool EdgeScrolling { get; private set; }
        public bool InvertZoom { get; private set; }
        public SettingsChoice SquadModifier { get; private set; } = SettingsChoice.Empty;

        public void SetSquadModifier(SettingsChoice choice)
        {
            SquadModifier = choice;
            Changed?.Invoke();
        }

        public bool AutoPowerAbilities { get; private set; }
        public bool ShowHints { get; private set; }
        public bool ShowFps { get; private set; }
        public bool ShareUsageData { get; private set; }
        public bool WriteBattleLogFiles { get; private set; }
        public bool DetailedConsoleLogs { get; private set; }

        public IReadOnlyList<KeyBindingRowState> Bindings { get; private set; } = new KeyBindingRowState[0];

        public bool IsDirty { get; private set; }
        public string StatusMessage { get; private set; } = string.Empty;
        public SettingsPrompt Prompt { get; private set; } = SettingsPrompt.None;

        public void SetGraphics(
            SettingsChoice quality,
            SettingsChoice windowMode,
            SettingsChoice resolution,
            SettingsChoice frameRateLimit,
            bool vSync)
        {
            Quality = quality;
            WindowMode = windowMode;
            Resolution = resolution;
            FrameRateLimit = frameRateLimit;
            VSync = vSync;
            Changed?.Invoke();
        }

        public void SetBusy(bool isBusy)
        {
            IsBusy = isBusy;
            Changed?.Invoke();
        }

        public void SetDisplayOptions(SettingsChoice monitor, SettingsChoice refreshRate)
        {
            Monitor = monitor;
            RefreshRate = refreshRate;
            Changed?.Invoke();
        }

        public void SetRendering(bool nebulaEnabled, float renderResolution, SettingsChoice upscaler,
            SettingsChoice antiAliasing)
        {
            NebulaEnabled = nebulaEnabled;
            RenderResolution = renderResolution;
            Upscaler = upscaler;
            AntiAliasing = antiAliasing;
            Changed?.Invoke();
        }

        public void SetAudio(
            float masterVolume,
            float musicVolume,
            float voiceVolume,
            float sfxVolume,
            bool muteWhenUnfocused)
        {
            MasterVolume = masterVolume;
            MusicVolume = musicVolume;
            VoiceVolume = voiceVolume;
            SfxVolume = sfxVolume;
            MuteWhenUnfocused = muteWhenUnfocused;
            Changed?.Invoke();
        }

        public void SetCamera(float panSpeed, float zoomSpeed, bool edgeScrolling, bool invertZoom)
        {
            PanSpeed = panSpeed;
            ZoomSpeed = zoomSpeed;
            EdgeScrolling = edgeScrolling;
            InvertZoom = invertZoom;
            Changed?.Invoke();
        }

        public void SetGameplay(bool autoPowerAbilities, bool showHints, bool showFps)
        {
            AutoPowerAbilities = autoPowerAbilities;
            ShowHints = showHints;
            ShowFps = showFps;
            Changed?.Invoke();
        }

        public void SetPrivacy(bool shareUsageData)
        {
            ShareUsageData = shareUsageData;
            Changed?.Invoke();
        }

        public void SetDiagnostics(bool writeBattleLogFiles, bool detailedConsoleLogs)
        {
            WriteBattleLogFiles = writeBattleLogFiles;
            DetailedConsoleLogs = detailedConsoleLogs;
            Changed?.Invoke();
        }

        public void SetBindings(IReadOnlyList<KeyBindingRowState> bindings)
        {
            Bindings = bindings;
            Changed?.Invoke();
        }

        public void SetDirty(bool isDirty)
        {
            IsDirty = isDirty;
            Changed?.Invoke();
        }

        public void SetStatus(string statusMessage)
        {
            StatusMessage = statusMessage;
            Changed?.Invoke();
        }

        public void SetPrompt(SettingsPrompt prompt)
        {
            Prompt = prompt;
            Changed?.Invoke();
        }
    }
}
