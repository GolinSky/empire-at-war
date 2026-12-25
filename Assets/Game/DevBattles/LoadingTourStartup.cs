#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.IO;
using System.Threading;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Platform.Assets;
using EmpireAtWar.Platform.Diagnostics;
using EmpireAtWar.Platform.Graphics;
using UnityEngine;

namespace EmpireAtWar.Game.DevBattles
{
    /// <summary>
    /// Applies the switches that must hold before the first scene loads: the battle capture switch, and for a loading
    /// tour the capture that already measures the launch.
    /// </summary>
    internal static class LoadingTourStartup
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Apply()
        {
            try
            {
                if (!ScenarioArguments.TryParse(Environment.GetCommandLineArgs(), out ScenarioArguments arguments))
                {
                    return;
                }

                BattlePerformanceCapture.IsHitchMonitoringEnabled = arguments.IsBattleCaptureEnabled;
                BattleStartupSequence.SquadronPrewarmBudgetOverride = arguments.SquadronBudgetMs;
                BattleStartupSequence.IsFleetPrewarmDeferred = arguments.IsFleetPrewarmDeferred;
                BattleStartupSequence.BuildsShotsWithMap = arguments.BuildsShotsWithMap;
                GraphicsSettingsApplier.LoadingFrameRateOverride = arguments.LoadingFrameCap;
                BattleAssetPreloader.IsMenuPrewarmEnabled = arguments.IsMenuPrewarmEnabled;
                BattleAssetPreloader.IsRestartReuseEnabled = arguments.IsRestartReuseEnabled;
                if (arguments.IsLoadingTour)
                {
                    var capture = new LoadingTransitionCapture(arguments.OutFolder, RunId(arguments.OutFolder));
                    capture.BeginLaunch(DateTimeOffset.FromUnixTimeMilliseconds(arguments.LaunchUtcMs));
                    capture.Mark(LoadingCheckpoint.EngineStarted);
                    LoadingCheckpoints.Capture = capture;
                    _ = SampleAsync(capture, Application.exitCancellationToken);
                }
            }
            catch (Exception exception)
            {
                // Unity would log it and play on; the run script needs the exit code.
                Debug.LogException(exception);
                Application.Quit(ScenarioBattleLauncher.EXIT_FAILED);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void MarkFirstScene() => LoadingCheckpoints.Mark(LoadingCheckpoint.FirstSceneLoaded);

        /// <summary>The run set and the run: <c>.../baseline/small_01</c> → <c>baseline_small_01</c>.</summary>
        internal static string RunId(string outFolder)
        {
            var folder = new DirectoryInfo(outFolder);
            return folder.Parent.Name + "_" + folder.Name;
        }

        private static async Awaitable SampleAsync(LoadingTransitionCapture capture, CancellationToken quitting)
        {
            try
            {
                while (true)
                {
                    await Awaitable.NextFrameAsync(quitting);
                    capture.Sample();
                }
            }
            catch (OperationCanceledException) when (quitting.IsCancellationRequested)
            {
                capture.Dispose();
            }
            catch (Exception exception)
            {
                // Nobody awaits the sampling: without it the tour's rows are worthless.
                Debug.LogException(exception);
                Application.Quit(ScenarioBattleLauncher.EXIT_FAILED);
            }
        }
    }
}
#endif
