#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;

namespace EmpireAtWar.Game.DevBattles
{
    /// <summary>
    /// The command line of a scripted battle (<c>--eaw-scenario &lt;json path&gt; --eaw-out &lt;folder&gt;</c>) or, with
    /// <see cref="LOADING_TOUR_ARGUMENT"/>, of a loading tour.
    /// </summary>
    public sealed class ScenarioArguments
    {
        public const string SCENARIO_ARGUMENT = "--eaw-scenario";
        public const string OUT_ARGUMENT = "--eaw-out";
        /// <summary>Runs the loading tour (<see cref="LoadingTourRunner"/>) instead of the scripted battle.</summary>
        public const string LOADING_TOUR_ARGUMENT = "--eaw-loading-tour";
        public const string SETUP_WAIT_ARGUMENT = "--eaw-setup-wait-ms";
        public const string FRAME_CAP_ARGUMENT = "--eaw-frame-cap";
        /// <summary><c>0</c> turns <c>BattlePerformanceCapture</c> off for the run.</summary>
        public const string BATTLE_CAPTURE_ARGUMENT = "--eaw-battle-capture";
        /// <summary>Unix time of the process start, measured by the run script.</summary>
        public const string LAUNCH_ARGUMENT = "--eaw-launch-utc-ms";
        /// <summary>Milliseconds of squadron building per frame while the battle loads; <c>0</c> = one squadron per frame.</summary>
        public const string SQUADRON_BUDGET_ARGUMENT = "--eaw-squadron-budget-ms";
        /// <summary>Frame rate of loading screens instead of the game's own; <see cref="UNCAPPED"/> = no cap.</summary>
        public const string LOADING_FRAME_CAP_ARGUMENT = "--eaw-loading-frame-cap";
        /// <summary><c>QualitySettings.asyncUploadTimeSlice</c> of the run, in ms.</summary>
        public const string UPLOAD_SLICE_ARGUMENT = "--eaw-upload-slice-ms";
        /// <summary><c>QualitySettings.asyncUploadBufferSize</c> of the run, in MB.</summary>
        public const string UPLOAD_BUFFER_ARGUMENT = "--eaw-upload-buffer-mb";
        /// <summary><c>0</c> stops setup screens from loading the battle's assets early.</summary>
        public const string MENU_PREWARM_ARGUMENT = "--eaw-menu-prewarm";
        /// <summary>Restarts of each battle of the loading tour through the pause menu.</summary>
        public const string RESTARTS_ARGUMENT = "--eaw-restarts";
        /// <summary><c>0</c> makes a restart release the battle's assets and load them again.</summary>
        public const string RESTART_REUSE_ARGUMENT = "--eaw-restart-reuse";
        /// <summary><c>0</c> builds every squadron behind the loading cover instead of most in the battle.</summary>
        public const string FLEET_PREWARM_LATE_ARGUMENT = "--eaw-fleet-prewarm-late";
        /// <summary><c>0</c> builds the shot pools after the map is loaded instead of while it is generated.</summary>
        public const string SHOTS_WITH_MAP_ARGUMENT = "--eaw-shots-with-map";
        public const int UNCAPPED = 0;

        private const string SWITCH_PREFIX = "--eaw-";
        private const int DEFAULT_SETUP_WAIT_MS = 3000;
        private const int DEFAULT_FRAME_CAP = 60;
        private const int BATTLE_CAPTURE_ON = 1;
        private const int MENU_PREWARM_ON = 1;
        private const int NO_RESTARTS = 0;
        private const int RESTART_REUSE_ON = 1;
        private const int FLEET_PREWARM_LATE_ON = 1;
        private const int SHOTS_WITH_MAP_ON = 1;

        private ScenarioArguments(string[] commandLine)
        {
            ScenarioPath = ValueOf(commandLine, SCENARIO_ARGUMENT);
            OutFolder = ValueOf(commandLine, OUT_ARGUMENT);
            SetupWaitMs = (int)NumberOf(commandLine, SETUP_WAIT_ARGUMENT, DEFAULT_SETUP_WAIT_MS);
            FrameCap = (int)NumberOf(commandLine, FRAME_CAP_ARGUMENT, DEFAULT_FRAME_CAP);
            IsBattleCaptureEnabled = NumberOf(commandLine, BATTLE_CAPTURE_ARGUMENT, BATTLE_CAPTURE_ON) != 0;
            IsMenuPrewarmEnabled = NumberOf(commandLine, MENU_PREWARM_ARGUMENT, MENU_PREWARM_ON) != 0;
            Restarts = (int)NumberOf(commandLine, RESTARTS_ARGUMENT, NO_RESTARTS);
            IsRestartReuseEnabled = NumberOf(commandLine, RESTART_REUSE_ARGUMENT, RESTART_REUSE_ON) != 0;
            IsFleetPrewarmDeferred = NumberOf(commandLine, FLEET_PREWARM_LATE_ARGUMENT, FLEET_PREWARM_LATE_ON) != 0;
            BuildsShotsWithMap = NumberOf(commandLine, SHOTS_WITH_MAP_ARGUMENT, SHOTS_WITH_MAP_ON) != 0;
            SquadronBudgetMs = OptionalNumberOf(commandLine, SQUADRON_BUDGET_ARGUMENT);
            LoadingFrameCap = OptionalNumberOf(commandLine, LOADING_FRAME_CAP_ARGUMENT);
            UploadSliceMs = OptionalNumberOf(commandLine, UPLOAD_SLICE_ARGUMENT);
            UploadBufferMb = OptionalNumberOf(commandLine, UPLOAD_BUFFER_ARGUMENT);
            Switches = SwitchesOf(commandLine);
            if (!Has(commandLine, LOADING_TOUR_ARGUMENT))
            {
                return;
            }

            LoadingTourCycles = (int)NumberOf(commandLine, LOADING_TOUR_ARGUMENT);
            if (LoadingTourCycles == 0)
            {
                throw new ArgumentException($"{LOADING_TOUR_ARGUMENT} needs at least one cycle.");
            }

            LaunchUtcMs = NumberOf(commandLine, LAUNCH_ARGUMENT);
        }

        public string ScenarioPath { get; }
        public string OutFolder { get; }
        /// <summary>Battles of the loading tour; 0 = no tour.</summary>
        public int LoadingTourCycles { get; }
        public bool IsLoadingTour => LoadingTourCycles > 0;
        /// <summary>Time the loading tour stays on the setup screen before it presses Start.</summary>
        public int SetupWaitMs { get; }
        /// <summary>Frame rate of the loading tour with vSync off; <see cref="UNCAPPED"/> = no cap.</summary>
        public int FrameCap { get; }
        public bool IsBattleCaptureEnabled { get; }
        public bool IsMenuPrewarmEnabled { get; }
        public int Restarts { get; }
        public bool IsRestartReuseEnabled { get; }
        public bool IsFleetPrewarmDeferred { get; }
        public bool BuildsShotsWithMap { get; }
        /// <summary>Null = the game's own value.</summary>
        public int? SquadronBudgetMs { get; }
        /// <summary>Null = the game's own loading frame rate.</summary>
        public int? LoadingFrameCap { get; }
        /// <summary>Null = the quality level's value.</summary>
        public int? UploadSliceMs { get; }
        /// <summary>Null = the quality level's value.</summary>
        public int? UploadBufferMb { get; }
        public long LaunchUtcMs { get; }
        /// <summary>Every <c>--eaw-*</c> switch as given, with its value.</summary>
        public string[] Switches { get; }

        /// <summary>
        /// False without <see cref="SCENARIO_ARGUMENT"/> and <see cref="LOADING_TOUR_ARGUMENT"/>; a missing or invalid
        /// value is an error.
        /// </summary>
        public static bool TryParse(string[] commandLine, out ScenarioArguments arguments)
        {
            arguments = null;
            if (!Has(commandLine, SCENARIO_ARGUMENT) && !Has(commandLine, LOADING_TOUR_ARGUMENT)) return false;
            arguments = new ScenarioArguments(commandLine);
            return true;
        }

        private static bool Has(string[] commandLine, string name) => Array.IndexOf(commandLine, name) >= 0;

        private static string ValueOf(string[] commandLine, string name)
        {
            int index = Array.IndexOf(commandLine, name);
            if (index < 0 || index + 1 >= commandLine.Length)
            {
                throw new ArgumentException($"A scripted battle needs {name} <value>.");
            }

            return commandLine[index + 1];
        }

        private static long NumberOf(string[] commandLine, string name, int defaultValue) =>
            Has(commandLine, name) ? NumberOf(commandLine, name) : defaultValue;

        private static int? OptionalNumberOf(string[] commandLine, string name) =>
            Has(commandLine, name) ? (int)NumberOf(commandLine, name) : (int?)null;

        private static long NumberOf(string[] commandLine, string name)
        {
            string value = ValueOf(commandLine, name);
            // NumberStyles.None: digits only, so a sign, a decimal point or the next switch is an error.
            if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long number))
            {
                throw new ArgumentException($"{name} needs a whole number, not '{value}'.");
            }

            return number;
        }

        private static string[] SwitchesOf(string[] commandLine)
        {
            var switches = new List<string>();
            for (int i = 0; i < commandLine.Length; i++)
            {
                if (commandLine[i].StartsWith(SWITCH_PREFIX, StringComparison.Ordinal))
                {
                    switches.Add(i + 1 < commandLine.Length ? commandLine[i] + " " + commandLine[i + 1] : commandLine[i]);
                }
            }

            return switches.ToArray();
        }
    }
}
#endif
