using System;
using System.Threading.Tasks;
using EmpireAtWar.Platform.Graphics;
using EmpireAtWar.Platform.Input;
using EmpireAtWar.Platform.Settings;
using EmpireAtWar.Tutorial.Hints;
using EmpireAtWar.Ui.Base;
using UnityEngine;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Ui.Base.Tooltip;

namespace EmpireAtWar.Ui.Menu.Settings
{
    public class SettingsRouteUiController : UiController, ISettingsRoute, ISettingsPresenter, ITickable, ILateDisposable
    {
        private const string APPLIED_MESSAGE = "Settings applied.";
        private const string SAVE_FAILED_MESSAGE = "Settings are active but could not be saved. Apply again to retry.";
        private const string DISCARDED_MESSAGE = "Changes discarded.";
        private const string DEFAULTS_MESSAGE = "Defaults restored. Apply to keep them.";
        private const string DISPLAY_REVERTED_MESSAGE = "Display change reverted.";
        private const string CONFLICTS_MESSAGE = "Resolve key binding conflicts before applying.";

        private readonly ISettingsService _settingsService;
        private readonly IHintProgressRepository _hintProgress;
        private readonly IInputBindings _bindings;
        private SettingsUi _ui;

        private static readonly SettingsPromptAction[] UNSAVED_ACTIONS =
            { SettingsPromptAction.Apply, SettingsPromptAction.Discard, SettingsPromptAction.Stay };
        private readonly SettingsDraftEditor _draftEditor;
        private readonly KeyBindingEditor _keyBindingEditor;
        private readonly SettingsModel _model;
        private readonly TooltipRequests _tooltips;
        private TooltipHoverSubscription _tooltipHover;
        private readonly DisplayChangeConfirmation _displayConfirmation;

        private bool _isOpen;
        private bool _isDisposed;
        private Task _activeOperation = Task.CompletedTask;

        public SettingsRouteUiController(
            IUiService uiService,
            IUiCancelRouter cancelRouter,
            ISettingsService settingsService,
            IInputBindings bindings,
            ITooltipService tooltipService,
            SettingsDraftEditor draftEditor,
            KeyBindingEditor keyBindingEditor, SettingsModel model,
            IHintProgressRepository hintProgress) : base(uiService, cancelRouter)
        {
            _hintProgress = hintProgress;
            _settingsService = settingsService;
            _bindings = bindings;
            _draftEditor = draftEditor;
            _keyBindingEditor = keyBindingEditor;
            _model = model;
            _tooltips = new TooltipRequests(tooltipService);
            _displayConfirmation = new DisplayChangeConfirmation(settingsService, model,
                () => ChoosePromptAction(SettingsPromptAction.Revert));
            GraphicsUpscalerSupport.DlssDisabled += OnDlssDisabled;
        }

        private void OnDlssDisabled()
        {
            if (!_isOpen) return;
            _draftEditor.RefreshUpscalerOptions();
            if (_settingsService.Draft.Graphics.Upscaler == GraphicsUpscaler.Dlss)
                _model.SetStatus("DLSS stopped producing frames. Using Bilinear for this session.");
        }

        public void LateDispose()
        {
            _isDisposed = true;
            GraphicsUpscalerSupport.DlssDisabled -= OnDlssDisabled;
            if (_settingsService.IsAwaitingDisplayConfirmation || _model.IsBusy) _displayConfirmation.RestoreOnDispose(_activeOperation);
            _model.Changed -= Render;
            if (_tooltipHover != null) _tooltipHover.Dispose();
            if (_ui != null)
            {
                _ui.Dispose();
            }
            _tooltipHover = null;
            _ui = null;
            Unfocus();
        }

        public async void Open()
        {
            try { await _settingsService.Initialization; }
            catch (Exception exception) { Debug.LogException(exception); return; }
            if (_isDisposed) return;
            _model.SetStatus(string.Empty);
            _model.SetPrompt(SettingsPrompt.None);
            _draftEditor.Open();
            _keyBindingEditor.Refresh();

            if (_ui == null)
            {
                _ui = CreateUi<SettingsUi>();
                _ui.SetModel(_model);
                _ui.AssignPresenter(this);
                _ui.Initialize();
                _model.Changed += Render;
                _tooltipHover = new TooltipHoverSubscription(
                    _ui.TooltipHover, HandleTooltipHover, _tooltips);
            }
            else
            {
                _ui.Render();
            }

            _ui.Show();
            _isOpen = true;
            Focus();
        }

        /// <summary>Unsaved changes ask Apply / Discard / Stay instead of closing.</summary>
        public void Close()
        {
            if (_model.IsBusy || _settingsService.IsAwaitingDisplayConfirmation) return;
            if (_settingsService.IsDirty)
            {
                _model.SetPrompt(new SettingsPrompt(
                    kind: SettingsPromptKind.UnsavedChanges, message: "You have unsaved changes.", actions: UNSAVED_ACTIONS));
                return;
            }

            _tooltips.HideAll();
            _isOpen = false;
            _ui.Hide();
            Unfocus();
        }

        // Escape answers the open prompt first; only a screen without a prompt closes.
        protected override bool HandleCancel()
        {
            if (_model.IsBusy) return true;
            switch (_model.Prompt.Kind)
            {
                case SettingsPromptKind.ListeningForKey:
                    break;
                case SettingsPromptKind.BindingConflict:
                    ChoosePromptAction(SettingsPromptAction.Cancel);
                    break;
                case SettingsPromptKind.DisplayConfirmation:
                    ChoosePromptAction(SettingsPromptAction.Revert);
                    break;
                case SettingsPromptKind.UnsavedChanges:
                    ChoosePromptAction(SettingsPromptAction.Stay);
                    break;
                default:
                    Close();
                    break;
            }

            return true;
        }

        public async void ApplySettings() => await RunOperationAsync(ApplySettingsAsync);

        private async Task ApplySettingsAsync()
        {
            if (_bindings.HasConflicts())
            {
                _model.SetStatus(CONFLICTS_MESSAGE);
                return;
            }

            SettingsApplyResult result = await _settingsService.ApplyAsync();
            _draftEditor.Open();
            if (result == SettingsApplyResult.AwaitingDisplayConfirmation)
            {
                _displayConfirmation.Start();
                return;
            }

            ShowApplyResult(result);
        }

        public async void DiscardChanges() => await RunOperationAsync(DiscardChangesAsync);

        private async Task DiscardChangesAsync()
        {
            await _settingsService.DiscardAsync();
            _draftEditor.Open();
            ShowResult(DISCARDED_MESSAGE);
        }

        public async void SelectMonitor(int index)
        {
            await RunOperationAsync(async () =>
            {
                if (_bindings.HasConflicts())
                {
                    _model.SetStatus(CONFLICTS_MESSAGE);
                    return;
                }
                await _settingsService.PreviewMonitorAsync(index);
                _draftEditor.Open();
                _displayConfirmation.Start();
            });
        }

        public void SelectRefreshRate(int index) => _draftEditor.SelectRefreshRate(index);

        private async Task RunOperationAsync(Func<Task> operation)
        {
            if (_model.IsBusy || _isDisposed) return;
            TaskCompletionSource<bool> completion = new TaskCompletionSource<bool>();
            _activeOperation = completion.Task;
            _model.SetBusy(true);
            try
            {
                await operation();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                try
                {
                    await _settingsService.RevertDisplayAsync();
                    _draftEditor.Open();
                }
                catch (Exception restoreException) { Debug.LogException(restoreException); }
                _model.SetPrompt(SettingsPrompt.None);
                _model.SetStatus("Could not change display settings. See the log for details.");
            }
            finally
            {
                _model.SetBusy(false);
                completion.SetResult(true);
            }
        }

        public void ResetToDefaults()
        {
            _settingsService.ResetDraftToDefaults();
            _draftEditor.Open();
            _draftEditor.PreviewAudio();
            _keyBindingEditor.ResetAll();
            ShowResult(DEFAULTS_MESSAGE);
        }

        public void SelectQualityPreset(int index) => _draftEditor.SelectQuality(index);

        public void SelectWindowMode(int index) => _draftEditor.SelectWindowMode(index);

        public void SelectResolution(int index) => _draftEditor.SelectResolution(index);

        public void SelectFrameRateLimit(int index) => _draftEditor.SelectFrameRateLimit(index);

        public void SetNebulaEnabled(bool isOn) => _draftEditor.SetNebulaEnabled(isOn);

        public void SetRenderResolution(float resolution) => _draftEditor.SetRenderResolution(resolution);

        public void SelectUpscaler(int index) => _draftEditor.SelectUpscaler(index);

        public void SelectAntiAliasing(int index) => _draftEditor.SelectAntiAliasing(index);

        public void SetVSync(bool isOn) => _draftEditor.SetVSync(isOn);

        public void SetMasterVolume(float volume) => _draftEditor.SetMasterVolume(volume);

        public void SetMusicVolume(float volume) => _draftEditor.SetMusicVolume(volume);

        public void SetVoiceVolume(float volume) => _draftEditor.SetVoiceVolume(volume);

        public void SetSfxVolume(float volume) => _draftEditor.SetSfxVolume(volume);

        public void SetMuteWhenUnfocused(bool isOn) => _draftEditor.SetMuteWhenUnfocused(isOn);

        public void SetPanSpeed(float multiplier) => _draftEditor.SetPanSpeed(multiplier);

        public void SetZoomSpeed(float multiplier) => _draftEditor.SetZoomSpeed(multiplier);

        public void SetEdgeScrolling(bool isOn) => _draftEditor.SetEdgeScrolling(isOn);

        public void SetInvertZoom(bool isOn) => _draftEditor.SetInvertZoom(isOn);

        public void SelectSquadModifier(int index) => _draftEditor.SelectSquadModifier(index);

        public void SetAutoPowerAbilities(bool isOn) => _draftEditor.SetAutoPowerAbilities(isOn);

        public void SetShowHints(bool isOn) => _draftEditor.SetShowHints(isOn);

        public void SetShowFps(bool isOn) => _draftEditor.SetShowFps(isOn);

        public void ResetHints() => _hintProgress.Reset();

        public void SetShareUsageData(bool isOn) => _draftEditor.SetShareUsageData(isOn);

        public void SetWriteBattleLogFiles(bool isOn) => _draftEditor.SetWriteBattleLogFiles(isOn);

        public void SetDetailedConsoleLogs(bool isOn) => _draftEditor.SetDetailedConsoleLogs(isOn);

        public void StartRebind(int row) => _keyBindingEditor.StartRebind(row);

        public void ResetBinding(int row) => _keyBindingEditor.ResetBinding(row);

        public async void ChoosePromptAction(SettingsPromptAction action)
        {
            if (_model.IsBusy) return;
            switch (action)
            {
                case SettingsPromptAction.Keep:
                    ShowApplyResult(_settingsService.KeepDisplay());
                    break;
                case SettingsPromptAction.Revert:
                    await RunOperationAsync(async () =>
                    {
                        await _settingsService.RevertDisplayAsync();
                        _draftEditor.Open();
                        ShowResult(DISPLAY_REVERTED_MESSAGE);
                    });
                    break;
                case SettingsPromptAction.Replace:
                    _keyBindingEditor.ResolveConflict(ConflictResolution.Replace);
                    break;
                case SettingsPromptAction.Swap:
                    _keyBindingEditor.ResolveConflict(ConflictResolution.Swap);
                    break;
                case SettingsPromptAction.Cancel:
                    _keyBindingEditor.ResolveConflict(ConflictResolution.Cancel);
                    break;
                case SettingsPromptAction.Apply:
                    _model.SetPrompt(SettingsPrompt.None);
                    await RunOperationAsync(ApplySettingsAsync);
                    CloseIfSaved();
                    break;
                case SettingsPromptAction.Discard:
                    await RunOperationAsync(DiscardChangesAsync);
                    CloseIfSaved();
                    break;
                case SettingsPromptAction.Stay:
                    _model.SetPrompt(SettingsPrompt.None);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(action), action, null);
            }
        }

        public void Tick()
        {
            if (_settingsService.IsAwaitingDisplayConfirmation && !_model.IsBusy)
            {
                _displayConfirmation.Update();
            }
        }

        private void HandleTooltipHover(object key, TooltipAnchor anchor, object source) {
            if (key is ValueTuple<int, bool> binding)
            {
                _tooltips.Show(source, key, anchor, () => _isOpen, () =>
                    SettingsTooltips.DescribeBinding(_model.Bindings[binding.Item1], binding.Item2));
                return;
            }
            _tooltips.Show(source, key, anchor, () => _isOpen, () =>
                new TooltipContent(title: (string)key, description: SettingsTooltips.Describe((string)key, _model)));
        }

        private void ShowApplyResult(SettingsApplyResult result)
        {
            ShowResult(result == SettingsApplyResult.SaveFailed ? SAVE_FAILED_MESSAGE : APPLIED_MESSAGE);
        }

        // Apply from the unsaved-changes prompt closes only once nothing is left pending.
        private void CloseIfSaved()
        {
            if (!_settingsService.IsDirty && !_settingsService.IsAwaitingDisplayConfirmation)
            {
                Close();
            }
        }

        private void ShowResult(string message)
        {
            _model.SetPrompt(SettingsPrompt.None);
            _draftEditor.Refresh();
            _keyBindingEditor.Refresh();
            _model.SetStatus(message);
        }

        private void Render()
        {
            if (_ui != null) _ui.Render();
        }
    }
}
