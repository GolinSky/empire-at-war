#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Lifecycle;
using UnityEngine;

namespace EmpireAtWar.Game.DevBattles
{
    /// <summary>
    /// Plays the whole scenario file in a player started with <see cref="ScenarioArguments"/>, saves the manifest after
    /// every step and quits the player: 0 = done, 1 = failed. Quitting flushes the telemetry files.
    /// </summary>
    public sealed class ScenarioBattleRunner : IInitializable, ILateDisposable
    {
        private const string LOG_PREFIX = "[Scenario] ";
        private const int POLL_MILLISECONDS = 100;
        // The spawned ships register with the entity locator before the groups get their ids.
        private const int SPAWN_MILLISECONDS = 3000;

        private readonly ScenarioArguments _arguments;
        private readonly ScenarioBattleSteps _steps;
        private readonly SkirmishStateModel _state;
        private readonly CancellationTokenSource _sceneClosed = new CancellationTokenSource();

        public ScenarioBattleRunner(ScenarioArguments arguments, ScenarioBattleSteps steps, SkirmishStateModel state)
        {
            _arguments = arguments;
            _steps = steps;
            _state = state;
        }

        public void Initialize()
        {
            _ = RunAndQuitAsync(_sceneClosed.Token);
        }

        public void LateDispose()
        {
            _sceneClosed.Cancel();
            _sceneClosed.Dispose();
        }

        private async Task RunAndQuitAsync(CancellationToken cancellationToken)
        {
            try
            {
                await RunAsync(cancellationToken);
                Application.Quit(ScenarioBattleLauncher.EXIT_DONE);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // The battle scene is closing. Back in the menu, ScenarioBattleLauncher quits with a failure.
            }
            catch (Exception exception)
            {
                // Nobody awaits this run: the log and the exit code report the failure to run_player.sh.
                Debug.LogException(exception);
                Application.Quit(ScenarioBattleLauncher.EXIT_FAILED);
            }
        }

        private async Task RunAsync(CancellationToken cancellationToken)
        {
            ScenarioFile file = ScenarioFile.Read(_arguments.ScenarioPath);
            var manifest = new ScenarioManifest { scenarioFile = Path.GetFullPath(_arguments.ScenarioPath) };
            while (_state.State != BattleState.Running)
            {
                await Task.Delay(POLL_MILLISECONDS, cancellationToken);
            }

            Record(manifest, _steps.Prepare(file, manifest));
            await Task.Delay(SPAWN_MILLISECONDS, cancellationToken);
            Record(manifest, _steps.AssignGroups(file, manifest));
            for (int index = 0; index < file.steps.Length; index++)
            {
                Record(manifest, await _steps.LineupAsync(file, manifest, index, cancellationToken));
                Record(manifest, await _steps.OrdersAsync(file, manifest, index, cancellationToken));
            }

            // A spectated battle may end by itself before its time is up.
            while (_state.State != BattleState.Ended && BattleClock.CurrentElapsed < file.battle.minGameSeconds)
            {
                await Task.Delay(POLL_MILLISECONDS, cancellationToken);
            }

            Record(manifest, _steps.Finish(manifest));
        }

        private void Record(ScenarioManifest manifest, string line)
        {
            manifest.Save(_arguments.OutFolder);
            Debug.Log(LOG_PREFIX + line);
        }
    }
}
#endif
