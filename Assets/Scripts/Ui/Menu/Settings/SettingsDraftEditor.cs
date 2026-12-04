using System;
using EmpireAtWar.Platform.Audio;
using EmpireAtWar.Platform.Graphics;
using EmpireAtWar.Platform.Settings;

namespace EmpireAtWar.Ui.Menu.Settings
{
    /// <summary>Maps settings-screen row edits onto the settings draft and renders the draft into the model.</summary>
    public sealed class SettingsDraftEditor
    {
        private const string UNLIMITED_FRAME_RATE_LABEL = "Unlimited";
        private static readonly string[] SQUAD_MODIFIER_LABELS = { "Control", "Command" };
        private static readonly GraphicsAntiAliasing[] ANTI_ALIASING_MODES =
            (GraphicsAntiAliasing[])Enum.GetValues(typeof(GraphicsAntiAliasing));
        private static readonly string[] ANTI_ALIASING_LABELS =
            Array.ConvertAll(ANTI_ALIASING_MODES, GraphicsAntiAliasingRules.Label);

        private readonly ISettingsService _settingsService;
        private readonly IGraphicsOptions _graphicsOptions;
        private readonly IDisplayOptions _displayOptions;
        private readonly IAudioSettingsPreview _audioPreview;
        private readonly SettingsDisplayEditor _displayEditor;

        private static readonly int[] FRAME_RATE_LIMITS =
        {
            GraphicsSettingsData.UNLIMITED_FRAME_RATE, GraphicsSettingsData.MONITOR_FRAME_RATE, 30, 60, 90, 120, 144, 165, 240,
        };
        private readonly SettingsModel _model;

        private GraphicsUpscaler[] _upscalers = Array.Empty<GraphicsUpscaler>();
        private string[] _upscalerLabels = Array.Empty<string>();


        private SettingsData Draft => _settingsService.Draft;

        public SettingsDraftEditor(
            ISettingsService settingsService,
            IGraphicsOptions graphicsOptions,
            IDisplayOptions displayOptions,
            IAudioSettingsPreview audioPreview,
            SettingsModel model)
        {
            _audioPreview = audioPreview;
            _settingsService = settingsService;
            _graphicsOptions = graphicsOptions;
            _displayOptions = displayOptions;
            _model = model;
            _displayEditor = new SettingsDisplayEditor(displayOptions, settingsService, model);
        }

        /// <summary>Reads monitor modes once per screen opening; edits reuse the cached lists.</summary>
        public void Open()
        {
            _displayEditor.Open();
            RefreshUpscalerOptions();
        }

        public void RefreshUpscalerOptions()
        {
            _upscalers = GraphicsUpscalerSupport.Available;
            _upscalerLabels = Array.ConvertAll(_upscalers, GraphicsUpscalerSupport.Label);
            Refresh();
        }

        public void Refresh()
        {
            GraphicsSettingsData graphics = Draft.Graphics;
            _displayEditor.Refresh();

            _model.SetGraphics(
                new SettingsChoice(
                    _graphicsOptions.QualityPresets,
                    _graphicsOptions.ResolveQualityLevel(graphics.QualityPreset),
                    true),
                _displayEditor.WindowMode,
                _displayEditor.Resolution,
                new SettingsChoice(
                    FormatFrameRateLimits(),
                    Math.Max(0, Array.IndexOf(FRAME_RATE_LIMITS, graphics.FrameRateLimit)),
                    !graphics.VSync),
                graphics.VSync);
            _model.SetRendering(graphics.NebulaEnabled, graphics.RenderResolution,
                new SettingsChoice(_upscalerLabels, Math.Max(0, Array.IndexOf(_upscalers, graphics.Upscaler)), true),
                AntiAliasingChoice(graphics));

            AudioSettingsData audio = Draft.Audio;
            _model.SetAudio(
                audio.MasterVolume,
                audio.MusicVolume,
                audio.VoiceVolume,
                audio.SfxVolume,
                audio.MuteWhenUnfocused);

            CameraSettingsData camera = Draft.Camera;
            _model.SetCamera(
                camera.PanSpeedMultiplier,
                camera.ZoomSpeedMultiplier,
                camera.EdgeScrolling,
                camera.InvertZoom);
            _model.SetSquadModifier(new SettingsChoice(SQUAD_MODIFIER_LABELS, (int)Draft.Input.ControlGroupModifier, true));
            _model.SetGameplay(Draft.Gameplay.AutoPowerAbilities, Draft.Gameplay.ShowHints, Draft.Gameplay.ShowFps);
            _model.SetPrivacy(Draft.Privacy.ShareUsageData);
            _model.SetDiagnostics(Draft.Diagnostics.WriteBattleLogFiles, Draft.Diagnostics.DetailedConsoleLogs);
            _model.SetDirty(_settingsService.IsDirty);
        }

        public void SelectSquadModifier(int index)
        {
            Draft.Input.ControlGroupModifier = (ControlGroupModifier)index;
            Refresh();
        }

        public void SelectQuality(int index)
        {
            Draft.Graphics.QualityPreset = _graphicsOptions.QualityPresets[index];
            Refresh();
        }

        public void SelectWindowMode(int index)
        {
            _displayEditor.SelectWindowMode(index);
            Refresh();
        }

        public void SelectResolution(int index)
        {
            _displayEditor.SelectResolution(index);
            Refresh();
        }

        public void SelectRefreshRate(int index)
        {
            _displayEditor.SelectRefreshRate(index);
            Refresh();
        }

        public void SelectFrameRateLimit(int index)
        {
            Draft.Graphics.FrameRateLimit = FRAME_RATE_LIMITS[index];
            Refresh();
        }

        public void SetNebulaEnabled(bool isOn)
        {
            Draft.Graphics.NebulaEnabled = isOn;
            Refresh();
        }

        public void SetRenderResolution(float resolution)
        {
            Draft.Graphics.RenderResolution = resolution;
            Refresh();
        }

        public void SelectUpscaler(int index)
        {
            Draft.Graphics.Upscaler = _upscalers[index];
            Refresh();
        }

        public void SelectAntiAliasing(int index)
        {
            Draft.Graphics.AntiAliasing = ANTI_ALIASING_MODES[index];
            Refresh();
        }

        // A temporal upscaler runs its own anti-aliasing: the row shows that and stays locked; the saved choice
        // returns when a non-temporal upscaler is picked.
        private static SettingsChoice AntiAliasingChoice(GraphicsSettingsData graphics)
        {
            if (GraphicsAntiAliasingRules.UpscalerOwnsAntiAliasing(graphics.Upscaler))
            {
                return new SettingsChoice(
                    new[] { $"By {GraphicsUpscalerSupport.Label(graphics.Upscaler)}" }, 0, false);
            }

            return new SettingsChoice(ANTI_ALIASING_LABELS,
                Math.Max(0, Array.IndexOf(ANTI_ALIASING_MODES, graphics.AntiAliasing)), true);
        }

        public void SetVSync(bool isOn)
        {
            Draft.Graphics.VSync = isOn;
            Refresh();
        }

        public void SetMasterVolume(float volume)
        {
            Draft.Audio.MasterVolume = volume;
            PreviewAudio();
        }

        public void SetMusicVolume(float volume)
        {
            Draft.Audio.MusicVolume = volume;
            PreviewAudio();
        }

        public void SetVoiceVolume(float volume)
        {
            Draft.Audio.VoiceVolume = volume;
            PreviewAudio();
        }

        public void SetSfxVolume(float volume)
        {
            Draft.Audio.SfxVolume = volume;
            PreviewAudio();
        }

        public void SetMuteWhenUnfocused(bool isOn)
        {
            Draft.Audio.MuteWhenUnfocused = isOn;
            PreviewAudio();
        }

        /// <summary>Volumes are heard while editing; Discard re-applies the saved volumes.</summary>
        public void PreviewAudio()
        {
            _audioPreview.Preview(Draft.Audio);
            Refresh();
        }

        public void SetPanSpeed(float multiplier)
        {
            Draft.Camera.PanSpeedMultiplier = multiplier;
            Refresh();
        }

        public void SetZoomSpeed(float multiplier)
        {
            Draft.Camera.ZoomSpeedMultiplier = multiplier;
            Refresh();
        }

        public void SetEdgeScrolling(bool isOn)
        {
            Draft.Camera.EdgeScrolling = isOn;
            Refresh();
        }

        public void SetInvertZoom(bool isOn)
        {
            Draft.Camera.InvertZoom = isOn;
            Refresh();
        }

        public void SetAutoPowerAbilities(bool isOn)
        {
            Draft.Gameplay.AutoPowerAbilities = isOn;
            Refresh();
        }

        public void SetShowHints(bool isOn)
        {
            Draft.Gameplay.ShowHints = isOn;
            Refresh();
        }

        public void SetShowFps(bool isOn)
        {
            Draft.Gameplay.ShowFps = isOn;
            Refresh();
        }

        public void SetShareUsageData(bool isOn)
        {
            Draft.Privacy.Answer(isOn);
            Refresh();
        }

        public void SetWriteBattleLogFiles(bool isOn)
        {
            Draft.Diagnostics.WriteBattleLogFiles = isOn;
            Refresh();
        }

        public void SetDetailedConsoleLogs(bool isOn)
        {
            Draft.Diagnostics.DetailedConsoleLogs = isOn;
            Refresh();
        }

        private string[] FormatFrameRateLimits()
        {
            string[] labels = new string[FRAME_RATE_LIMITS.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                labels[i] = FRAME_RATE_LIMITS[i] == GraphicsSettingsData.UNLIMITED_FRAME_RATE
                    ? UNLIMITED_FRAME_RATE_LABEL
                    : FRAME_RATE_LIMITS[i] == GraphicsSettingsData.MONITOR_FRAME_RATE
                        ? $"Monitor ({DisplayRateText.FormatRate(_displayOptions.CurrentRefreshRate)})"
                        : $"{FRAME_RATE_LIMITS[i]} FPS";
            }

            return labels;
        }
    }
}
