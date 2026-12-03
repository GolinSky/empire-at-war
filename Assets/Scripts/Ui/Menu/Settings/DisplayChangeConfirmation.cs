using System;
using System.Threading.Tasks;
using EmpireAtWar.Platform.Settings;
using UnityEngine;

namespace EmpireAtWar.Ui.Menu.Settings
{
    /// <summary>
    /// Countdown after a display change: shows the remaining seconds and asks the presenter to revert on expiry.
    /// </summary>
    internal sealed class DisplayChangeConfirmation
    {
        private readonly ISettingsService _settingsService;
        private readonly SettingsModel _model;
        private readonly Action _revert;
        private readonly DisplayConfirmationCountdown _countdown = new DisplayConfirmationCountdown();

        public DisplayChangeConfirmation(ISettingsService settingsService, SettingsModel model, Action revert)
        {
            _settingsService = settingsService;
            _model = model;
            _revert = revert;
        }

        public void Start()
        {
            _countdown.Start(Time.unscaledTime,
                $"{Screen.mainWindowDisplayInfo.name} · {Screen.width} x {Screen.height} · " +
                $"{Screen.currentResolution.refreshRateRatio.value:0.##} Hz · {Screen.fullScreenMode}");
            Update();
        }

        public void Update()
        {
            float now = Time.unscaledTime;
            if (_countdown.IsExpired(now))
            {
                _revert();
                return;
            }

            if (_countdown.TryUpdatePrompt(now, out SettingsPrompt prompt))
            {
                _model.SetPrompt(prompt);
            }
        }

        public async void RestoreOnDispose(Task activeOperation)
        {
            try
            {
                await activeOperation;
                await _settingsService.RevertDisplayAsync();
            }
            catch (Exception exception) { Debug.LogException(exception); }
        }
    }
}
