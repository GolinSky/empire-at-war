using System.Collections.Generic;
using EmpireAtWar.Ui.Base;
using EmpireAtWar.Ui.Base.Tooltip;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace EmpireAtWar.Ui.Menu.Settings
{
    public class SettingsUi : BaseUi
    {
        private const string UNSAVED_CHANGES_MESSAGE = "Unsaved changes";
        private const string SETTINGS_SCOPE_MESSAGE = "Changes apply across all categories.";

        private ISettingsModelObserver _model;
        private ISettingsPresenter _presenter;

        [SerializeField] private Button closeButton;
        [SerializeField] private CanvasGroup interactionGroup;
        [SerializeField] private TooltipHoverView tooltipHover;
        [SerializeField] private Button applyButton;
        [SerializeField] private Button discardButton;
        [SerializeField] private Button resetDefaultsButton;
        [SerializeField] private TMP_Text statusText;
        [SerializeField] private SettingsDropdownRow windowModeRow;
        [SerializeField] private SettingsDropdownRow resolutionRow;
        [SerializeField] private SettingsDropdownRow monitorRow;
        [SerializeField] private SettingsDropdownRow refreshRateRow;
        [SerializeField] private SettingsDropdownRow qualityRow;
        [SerializeField] private SettingsDropdownRow frameRateLimitRow;
        [SerializeField] private SettingsToggleRow vSyncRow;
        [SerializeField] private SettingsToggleRow nebulaRow;
        [SerializeField] private SettingsSliderRow renderResolutionRow;
        [SerializeField] private SettingsDropdownRow upscalerRow;
        [SerializeField] private SettingsDropdownRow antiAliasingRow;
        [SerializeField] private SettingsSliderRow masterVolumeRow;
        [SerializeField] private SettingsSliderRow musicVolumeRow;
        [SerializeField] private SettingsSliderRow voiceVolumeRow;
        [SerializeField] private SettingsSliderRow sfxVolumeRow;
        [SerializeField] private SettingsToggleRow muteWhenUnfocusedRow;
        [SerializeField] private SettingsSliderRow panSpeedRow;
        [SerializeField] private SettingsSliderRow zoomSpeedRow;
        [SerializeField] private SettingsToggleRow edgeScrollingRow;
        [SerializeField] private SettingsToggleRow invertZoomRow;
        [SerializeField] private SettingsDropdownRow squadModifierRow;
        [SerializeField] private SettingsToggleRow autoPowerAbilitiesRow;
        [SerializeField] private SettingsToggleRow showHintsRow;
        [SerializeField] private SettingsToggleRow showFpsRow;
        [SerializeField] private Button resetHintsButton;
        [SerializeField] private SettingsToggleRow shareUsageDataRow;
        [SerializeField] private SettingsToggleRow writeBattleLogFilesRow;
        [SerializeField] private SettingsToggleRow detailedConsoleLogsRow;
        [Tooltip("Inactive row cloned once per rebindable binding into its parent.")]
        [SerializeField] private KeyBindingRow keyBindingRowTemplate;
        [SerializeField] private SettingsPromptView promptView;
        private readonly List<KeyBindingRow> _keyBindingRows = new List<KeyBindingRow>();

        private bool _isInitialized;

        public override UiSlot Slot => UiSlot.Modal;

        public TooltipHoverView TooltipHover => tooltipHover;

        public void Initialize()
        {
            if (_isInitialized)
            {
                return;
            }

            closeButton.onClick.AddListener(_presenter.Close);
            applyButton.onClick.AddListener(_presenter.ApplySettings);
            discardButton.onClick.AddListener(_presenter.DiscardChanges);
            resetDefaultsButton.onClick.AddListener(_presenter.ResetToDefaults);

            InitializeRows();
            promptView.Initialize();
            promptView.ActionChosen += _presenter.ChoosePromptAction;
            _isInitialized = true;
            Render();
        }

        public void Dispose()
        {
            if (!_isInitialized)
            {
                return;
            }

            closeButton.onClick.RemoveListener(_presenter.Close);
            applyButton.onClick.RemoveListener(_presenter.ApplySettings);
            discardButton.onClick.RemoveListener(_presenter.DiscardChanges);
            resetDefaultsButton.onClick.RemoveListener(_presenter.ResetToDefaults);

            DisposeRows();
            promptView.ActionChosen -= _presenter.ChoosePromptAction;
            promptView.Dispose();
            _isInitialized = false;
        }

        public void SetModel(ISettingsModelObserver model)
        {
            _model = model;
        }

        public void AssignPresenter(ISettingsPresenter presenter)
        {
            if (_presenter != null)
            {
                throw new System.InvalidOperationException("Presenter is already assigned.");
            }
            _presenter = presenter;
        }

        public void Render()
        {
            interactionGroup.interactable = IsVisible && !_model.IsBusy;
            windowModeRow.Render(_model.WindowMode);
            resolutionRow.Render(_model.Resolution);
            monitorRow.Render(_model.Monitor);
            refreshRateRow.Render(_model.RefreshRate);
            qualityRow.Render(_model.Quality);
            frameRateLimitRow.Render(_model.FrameRateLimit);
            vSyncRow.Render(_model.VSync);
            nebulaRow.Render(_model.NebulaEnabled);
            renderResolutionRow.Render(_model.RenderResolution);
            upscalerRow.Render(_model.Upscaler);
            antiAliasingRow.Render(_model.AntiAliasing);

            masterVolumeRow.Render(_model.MasterVolume);
            musicVolumeRow.Render(_model.MusicVolume);
            voiceVolumeRow.Render(_model.VoiceVolume);
            sfxVolumeRow.Render(_model.SfxVolume);
            muteWhenUnfocusedRow.Render(_model.MuteWhenUnfocused);

            panSpeedRow.Render(_model.PanSpeed);
            zoomSpeedRow.Render(_model.ZoomSpeed);
            edgeScrollingRow.Render(_model.EdgeScrolling);
            invertZoomRow.Render(_model.InvertZoom);
            squadModifierRow.Render(_model.SquadModifier);
            autoPowerAbilitiesRow.Render(_model.AutoPowerAbilities);
            showHintsRow.Render(_model.ShowHints);
            showFpsRow.Render(_model.ShowFps);
            shareUsageDataRow.Render(_model.ShareUsageData);
            writeBattleLogFilesRow.Render(_model.WriteBattleLogFiles);
            detailedConsoleLogsRow.Render(_model.DetailedConsoleLogs);

            RenderKeyBindings();

            applyButton.interactable = _model.IsDirty && !_model.IsBusy;
            discardButton.interactable = _model.IsDirty && !_model.IsBusy;
            closeButton.interactable = !_model.IsBusy;
            resetDefaultsButton.interactable = !_model.IsBusy;
            statusText.text = _model.StatusMessage.Length != 0
                ? _model.StatusMessage
                : _model.IsDirty ? UNSAVED_CHANGES_MESSAGE : SETTINGS_SCOPE_MESSAGE;
            statusText.color = _model.IsDirty ? new Color32(210, 169, 94, 255) : new Color32(123, 156, 175, 255);
            promptView.Render(_model.Prompt);
        }

        private void InitializeRows()
        {
            windowModeRow.Initialize();
            windowModeRow.ValueChanged += _presenter.SelectWindowMode;
            resolutionRow.Initialize();
            resolutionRow.ValueChanged += _presenter.SelectResolution;
            monitorRow.Initialize();
            monitorRow.ValueChanged += _presenter.SelectMonitor;
            refreshRateRow.Initialize();
            refreshRateRow.ValueChanged += _presenter.SelectRefreshRate;
            qualityRow.Initialize();
            qualityRow.ValueChanged += _presenter.SelectQualityPreset;
            frameRateLimitRow.Initialize();
            frameRateLimitRow.ValueChanged += _presenter.SelectFrameRateLimit;
            nebulaRow.Initialize();
            nebulaRow.ValueChanged += _presenter.SetNebulaEnabled;
            renderResolutionRow.Initialize();
            renderResolutionRow.ValueChanged += _presenter.SetRenderResolution;
            upscalerRow.Initialize();
            upscalerRow.ValueChanged += _presenter.SelectUpscaler;
            antiAliasingRow.Initialize();
            antiAliasingRow.ValueChanged += _presenter.SelectAntiAliasing;
            vSyncRow.Initialize();
            vSyncRow.ValueChanged += _presenter.SetVSync;

            masterVolumeRow.Initialize();
            masterVolumeRow.ValueChanged += _presenter.SetMasterVolume;
            musicVolumeRow.Initialize();
            musicVolumeRow.ValueChanged += _presenter.SetMusicVolume;
            voiceVolumeRow.Initialize();
            voiceVolumeRow.ValueChanged += _presenter.SetVoiceVolume;
            sfxVolumeRow.Initialize();
            sfxVolumeRow.ValueChanged += _presenter.SetSfxVolume;
            muteWhenUnfocusedRow.Initialize();
            muteWhenUnfocusedRow.ValueChanged += _presenter.SetMuteWhenUnfocused;

            panSpeedRow.Initialize();
            panSpeedRow.ValueChanged += _presenter.SetPanSpeed;
            zoomSpeedRow.Initialize();
            zoomSpeedRow.ValueChanged += _presenter.SetZoomSpeed;
            edgeScrollingRow.Initialize();
            edgeScrollingRow.ValueChanged += _presenter.SetEdgeScrolling;
            invertZoomRow.Initialize();
            invertZoomRow.ValueChanged += _presenter.SetInvertZoom;
            squadModifierRow.gameObject.SetActive(Application.platform == RuntimePlatform.OSXPlayer || Application.platform == RuntimePlatform.OSXEditor);
            squadModifierRow.Initialize();
            squadModifierRow.ValueChanged += _presenter.SelectSquadModifier;
            autoPowerAbilitiesRow.Initialize();
            autoPowerAbilitiesRow.ValueChanged += _presenter.SetAutoPowerAbilities;
            showHintsRow.Initialize();
            showHintsRow.ValueChanged += _presenter.SetShowHints;
            showFpsRow.Initialize();
            showFpsRow.ValueChanged += _presenter.SetShowFps;
            resetHintsButton.onClick.AddListener(_presenter.ResetHints);
            shareUsageDataRow.Initialize();
            shareUsageDataRow.ValueChanged += _presenter.SetShareUsageData;
            writeBattleLogFilesRow.Initialize();
            writeBattleLogFilesRow.ValueChanged += _presenter.SetWriteBattleLogFiles;
            detailedConsoleLogsRow.Initialize();
            detailedConsoleLogsRow.ValueChanged += _presenter.SetDetailedConsoleLogs;
        }

        private void DisposeRows()
        {
            windowModeRow.ValueChanged -= _presenter.SelectWindowMode;
            windowModeRow.Dispose();
            resolutionRow.ValueChanged -= _presenter.SelectResolution;
            resolutionRow.Dispose();
            monitorRow.ValueChanged -= _presenter.SelectMonitor;
            monitorRow.Dispose();
            refreshRateRow.ValueChanged -= _presenter.SelectRefreshRate;
            refreshRateRow.Dispose();
            qualityRow.ValueChanged -= _presenter.SelectQualityPreset;
            qualityRow.Dispose();
            frameRateLimitRow.ValueChanged -= _presenter.SelectFrameRateLimit;
            frameRateLimitRow.Dispose();
            nebulaRow.ValueChanged -= _presenter.SetNebulaEnabled;
            nebulaRow.Dispose();
            renderResolutionRow.ValueChanged -= _presenter.SetRenderResolution;
            renderResolutionRow.Dispose();
            upscalerRow.ValueChanged -= _presenter.SelectUpscaler;
            upscalerRow.Dispose();
            antiAliasingRow.ValueChanged -= _presenter.SelectAntiAliasing;
            antiAliasingRow.Dispose();
            vSyncRow.ValueChanged -= _presenter.SetVSync;
            vSyncRow.Dispose();

            masterVolumeRow.ValueChanged -= _presenter.SetMasterVolume;
            masterVolumeRow.Dispose();
            musicVolumeRow.ValueChanged -= _presenter.SetMusicVolume;
            musicVolumeRow.Dispose();
            voiceVolumeRow.ValueChanged -= _presenter.SetVoiceVolume;
            voiceVolumeRow.Dispose();
            sfxVolumeRow.ValueChanged -= _presenter.SetSfxVolume;
            sfxVolumeRow.Dispose();
            muteWhenUnfocusedRow.ValueChanged -= _presenter.SetMuteWhenUnfocused;
            muteWhenUnfocusedRow.Dispose();

            panSpeedRow.ValueChanged -= _presenter.SetPanSpeed;
            panSpeedRow.Dispose();
            zoomSpeedRow.ValueChanged -= _presenter.SetZoomSpeed;
            zoomSpeedRow.Dispose();
            edgeScrollingRow.ValueChanged -= _presenter.SetEdgeScrolling;
            edgeScrollingRow.Dispose();
            invertZoomRow.ValueChanged -= _presenter.SetInvertZoom;
            invertZoomRow.Dispose();
            squadModifierRow.ValueChanged -= _presenter.SelectSquadModifier;
            squadModifierRow.Dispose();
            autoPowerAbilitiesRow.ValueChanged -= _presenter.SetAutoPowerAbilities;
            showHintsRow.ValueChanged -= _presenter.SetShowHints;
            showHintsRow.Dispose();
            showFpsRow.ValueChanged -= _presenter.SetShowFps;
            showFpsRow.Dispose();
            resetHintsButton.onClick.RemoveListener(_presenter.ResetHints);
            autoPowerAbilitiesRow.Dispose();
            shareUsageDataRow.ValueChanged -= _presenter.SetShareUsageData;
            shareUsageDataRow.Dispose();
            writeBattleLogFilesRow.ValueChanged -= _presenter.SetWriteBattleLogFiles;
            writeBattleLogFilesRow.Dispose();
            detailedConsoleLogsRow.ValueChanged -= _presenter.SetDetailedConsoleLogs;
            detailedConsoleLogsRow.Dispose();

            foreach (KeyBindingRow row in _keyBindingRows)
            {
                row.Dispose();
            }
        }

        private void RenderKeyBindings()
        {
            IReadOnlyList<KeyBindingRowState> bindings = _model.Bindings;
            while (_keyBindingRows.Count < bindings.Count)
            {
                KeyBindingRow row = Instantiate(keyBindingRowTemplate, keyBindingRowTemplate.transform.parent);
                row.gameObject.SetActive(true);
                row.Initialize(_keyBindingRows.Count, _presenter.StartRebind, _presenter.ResetBinding);
                row.RegisterTooltips(tooltipHover);
                _keyBindingRows.Add(row);
            }

            for (int i = 0; i < _keyBindingRows.Count; i++)
            {
                _keyBindingRows[i].Render(bindings[i]);
            }
        }

        private void OnDestroy()
        {
            Dispose();
        }
    }
}
