#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Threading;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Platform.Diagnostics;
using EmpireAtWar.Platform.Graphics;
using EmpireAtWar.Platform.Settings;
using UnityEngine;

namespace EmpireAtWar.Game.DevBattles
{
    /// <summary>
    /// Plays the loading tour of a player started with <see cref="ScenarioArguments.LOADING_TOUR_ARGUMENT"/>: main
    /// menu → skirmish setup screen → battle → main menu, <see cref="ScenarioArguments.LoadingTourCycles"/> times,
    /// then quits the player: 0 = done, 1 = failed. Lives in the project scope, so it outlasts both scenes.
    /// </summary>
    public sealed class LoadingTourRunner : IInitializable
    {
        private const string LOG_PREFIX = "[LoadingTour] ";
        private const double STEP_TIMEOUT_SECONDS = 300d;
        // A screen settles before the next click, so its own work stays out of the next transition.
        private const double CLICK_PAUSE_SECONDS = 1d;
        private const double BATTLE_SECONDS = 10d;
        private const double SECONDS_PER_MS = 0.001d;
        private const int NO_FRAME_RATE_CAP = -1;

        private readonly ScenarioArguments _arguments;
        private readonly SettingsService _settings;
        private readonly DisplaySettingsApplier _display;

        private LoadingTourMenu _menu;
        private LoadingTourBattle _battle;
        private int _menuFrame;
        private int _menuVisits;

        public LoadingTourRunner(ScenarioArguments arguments, SettingsService settings, DisplaySettingsApplier display)
        {
            _arguments = arguments;
            _settings = settings;
            _display = display;
        }

        private static LoadingTransitionCapture Capture => LoadingCheckpoints.Capture;

        private static double Now => Time.realtimeSinceStartupAsDouble;

        public void Initialize()
        {
            _ = MarkSettingsAppliedAsync();
            _ = RunAndQuitAsync(Application.exitCancellationToken);
        }

        // The saved display mode is applied inside this wait; the launch row shows when it ended.
        private async Awaitable MarkSettingsAppliedAsync()
        {
            await _settings.Initialization;
            LoadingCheckpoints.Mark(LoadingCheckpoint.SettingsApplied);
        }

        internal void EnterMenu(LoadingTourMenu menu)
        {
            _menu = menu;
            _menuFrame = Time.frameCount;
            _menuVisits++;
        }

        internal void LeaveMenu() => _menu = null;

        internal void EnterBattle(LoadingTourBattle battle) => _battle = battle;

        internal void LeaveBattle() => _battle = null;

        private async Awaitable RunAndQuitAsync(CancellationToken quitting)
        {
            try
            {
                await RunAsync(quitting);
                Debug.Log(LOG_PREFIX + "done");
                Application.Quit(ScenarioBattleLauncher.EXIT_DONE);
            }
            catch (OperationCanceledException) when (quitting.IsCancellationRequested)
            {
                // The player was closed from outside; the run script sees the missing rows.
            }
            catch (Exception exception)
            {
                // Nobody awaits this run: the log and the exit code report the failure to the run script.
                Debug.LogException(exception);
                Application.Quit(ScenarioBattleLauncher.EXIT_FAILED);
                Capture.Abort();
            }
        }

        private async Awaitable RunAsync(CancellationToken quitting)
        {
            ScenarioFile.BattleSetup battle = ScenarioFile.Read(_arguments.ScenarioPath).battle;
            await WaitForMenuAsync(1, quitting);
            Capture.End(LoadingTransition.LaunchToMenu);
            await ApplyRunSettingsAsync();
            for (int cycle = 1; cycle <= _arguments.LoadingTourCycles; cycle++)
            {
                await PauseAsync(CLICK_PAUSE_SECONDS, quitting);
                await StartBattleAsync(battle, cycle, quitting);
                for (int restart = 0; restart < _arguments.Restarts; restart++)
                {
                    await RestartBattleAsync(cycle, quitting);
                }

                await ReturnToMenuAsync(cycle, quitting);
                Debug.Log($"{LOG_PREFIX}cycle {cycle} of {_arguments.LoadingTourCycles} done");
            }

            await WaitAsync(() => Capture.IsIdle, "the last CSV row", quitting);
        }

        private async Awaitable StartBattleAsync(ScenarioFile.BattleSetup battle, int cycle, CancellationToken quitting)
        {
            _menu.ClickPlay();
            await PauseAsync(CLICK_PAUSE_SECONDS, quitting);
            _menu.ClickSinglePlayer();
            await PauseAsync(CLICK_PAUSE_SECONDS, quitting);

            Capture.Begin(LoadingTransition.SkirmishScreenOpen, cycle);
            _menu.ClickSkirmish();
            await Awaitable.NextFrameAsync(quitting);
            Capture.End(LoadingTransition.SkirmishScreenOpen);

            _menu.ChooseBattle(battle);
            await PauseAsync(_arguments.SetupWaitMs * SECONDS_PER_MS, quitting);
            Capture.Begin(LoadingTransition.MenuToBattle, cycle);
            _menu.ClickStart();
            await WaitAsync(() => !Capture.IsRunning(LoadingTransition.MenuToBattle) || IsBackInMenu(cycle),
                "the battle to be revealed", quitting);
            if (IsBackInMenu(cycle))
            {
                throw new InvalidOperationException("The battle returned to the main menu instead of starting.");
            }
        }

        private async Awaitable RestartBattleAsync(int cycle, CancellationToken quitting)
        {
            await PauseAsync(BATTLE_SECONDS, quitting);
            _battle.OpenPauseMenu();
            await PauseAsync(CLICK_PAUSE_SECONDS, quitting);
            Capture.Begin(LoadingTransition.BattleRestart, cycle);
            _battle.ClickRestart();
            await WaitAsync(() => !Capture.IsRunning(LoadingTransition.BattleRestart) || IsBackInMenu(cycle),
                "the restarted battle to be revealed", quitting);
            if (IsBackInMenu(cycle))
            {
                throw new InvalidOperationException("The restart returned to the main menu instead of starting.");
            }
        }

        private async Awaitable ReturnToMenuAsync(int cycle, CancellationToken quitting)
        {
            await PauseAsync(BATTLE_SECONDS, quitting);
            _battle.OpenPauseMenu();
            await PauseAsync(CLICK_PAUSE_SECONDS, quitting);
            Capture.Begin(LoadingTransition.BattleToMenu, cycle);
            _battle.ClickExit();
            await WaitForMenuAsync(cycle + 1, quitting);
            Capture.End(LoadingTransition.BattleToMenu);
        }

        // The saved settings finish applying first; the overrides hold for this run and are not saved.
        private async Awaitable ApplyRunSettingsAsync()
        {
            await _settings.Initialization;
            await ScenarioBattleLauncher.ApplyWindowAsync(_display);
            QualitySettings.vSyncCount = 0;
            ApplyFrameCap(_arguments.FrameCap);
            if (_arguments.UploadSliceMs.HasValue) QualitySettings.asyncUploadTimeSlice = _arguments.UploadSliceMs.Value;
            if (_arguments.UploadBufferMb.HasValue) QualitySettings.asyncUploadBufferSize = _arguments.UploadBufferMb.Value;
            new LoadingRunInfo(LoadingTourStartup.RunId(_arguments.OutFolder), _arguments.ScenarioPath,
                _arguments.LoadingTourCycles, _arguments.Switches).Save(_arguments.OutFolder);
        }

        /// <summary>Usable = every menu service is initialized and one frame with the menu was rendered.</summary>
        private Awaitable WaitForMenuAsync(int visit, CancellationToken quitting) => WaitAsync(
            () => _menu != null && _menuVisits == visit && Time.frameCount > _menuFrame, "the main menu", quitting);

        private bool IsBackInMenu(int cycle) => _menuVisits > cycle;

        private static void ApplyFrameCap(int frameCap) =>
            Application.targetFrameRate = frameCap == ScenarioArguments.UNCAPPED ? NO_FRAME_RATE_CAP : frameCap;

        private static async Awaitable PauseAsync(double seconds, CancellationToken quitting)
        {
            double end = Now + seconds;
            do
            {
                await Awaitable.NextFrameAsync(quitting);
            }
            while (Now < end);
        }

        private static async Awaitable WaitAsync(Func<bool> isDone, string goal, CancellationToken quitting)
        {
            double deadline = Now + STEP_TIMEOUT_SECONDS;
            while (!isDone())
            {
                if (Now > deadline)
                {
                    throw new TimeoutException($"Waited {STEP_TIMEOUT_SECONDS} s for {goal}.");
                }

                await Awaitable.NextFrameAsync(quitting);
            }
        }
    }
}
#endif
