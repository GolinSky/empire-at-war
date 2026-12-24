#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace EmpireAtWar.Platform.Diagnostics
{
    /// <summary>
    /// <c>transitions.csv</c>, read by <c>Tools/LoadingAudit/compare.py</c>. Empty cell = the step was not reached;
    /// <c>unavailable</c> = this player has no such recorder.
    /// </summary>
    internal sealed class LoadingTransitionCsv
    {
        internal const string FILE_NAME = "transitions.csv";
        internal const string UNAVAILABLE = "unavailable";

        /// <summary>One column per <see cref="LoadingCheckpoint"/>, in enum order; ms after the request.</summary>
        internal static readonly string[] CHECKPOINT_COLUMNS =
        {
            "engine_started_ms", "first_scene_loaded_ms", "addressables_initialized_ms", "project_assets_loaded_ms", "project_scope_built_ms",
            "settings_applied_ms",
            "loading_scene_loaded_ms", "loading_scene_first_frame_ms", "preload_batch_1_ms", "preload_batch_2_ms",
            "preload_batch_3_ms", "target_scene_load_started_ms", "target_scene_activated_ms",
            "battle_scope_configured_ms", "map_loaded_ms", "shots_prewarmed_ms", "stations_spawned_ms",
            "squadrons_prewarmed_ms", "start_gate_passed_ms", "fade_out_started_ms"
        };

        private const string TIME_FORMAT = "F3";
        private const string WHOLE_FORMAT = "F0";
        private const string FRAME_SEPARATOR = "|";
        private const string FRAME_PART_SEPARATOR = ":";
        private const string TIME_COLUMN_SUFFIX = "_ms";
        private const double NANOSECONDS_PER_MS = 1_000_000d;
        private const double BYTES_PER_MB = 1_048_576d;

        private readonly string _path;
        private readonly string _runId;

        /// <summary>Starts the file with its header line.</summary>
        internal LoadingTransitionCsv(string folder, string runId)
        {
            _path = Path.Combine(folder, FILE_NAME);
            _runId = runId;
            Directory.CreateDirectory(folder);
            File.WriteAllText(_path, Header() + "\n");
        }

        /// <summary>Opens, writes and closes the file, so a crash keeps the rows before it.</summary>
        internal void Append(LoadingTransitionRow row) => File.AppendAllText(_path, Format(_runId, row) + "\n");

        internal static string Header()
        {
            var columns = new List<string> { "run_id", "cycle", "transition", "completed" };
            columns.AddRange(CHECKPOINT_COLUMNS);
            columns.Add("end_ms");
            columns.Add("longest_frame_ms");
            columns.Add("longest_frame_at_ms");
            columns.Add("longest_frames");
            columns.Add("frames_over_33ms");
            foreach ((string column, _) in LoadingBuiltinRecorders.COSTS)
            {
                columns.Add(column);
            }

            columns.Add("blocking_waits");
            columns.Add("blocking_wait_ms");
            columns.Add("log_messages");
            foreach ((string column, _) in LoadingBuiltinRecorders.MEMORY)
            {
                columns.Add(column + "_before_mb");
                columns.Add(column + "_after_mb");
                columns.Add(column + "_peak_mb");
            }

            return string.Join(",", columns);
        }

        internal static string Format(string runId, LoadingTransitionRow row)
        {
            var cells = new List<string>
            {
                runId, Integer(row.Cycle), row.Transition.ToString(), row.IsCompleted ? "true" : "false"
            };
            foreach (double? checkpoint in row.CheckpointMs)
            {
                cells.Add(Time(checkpoint));
            }

            cells.Add(Time(row.EndMs));
            cells.Add(Time(row.LongestFrameMs));
            cells.Add(Time(row.LongestFrameAtMs));
            cells.Add(Frames(row.LongestFrames));
            cells.Add(Integer(row.SlowFrames));
            for (int i = 0; i < row.Costs.Length; i++)
            {
                cells.Add(Cost(LoadingBuiltinRecorders.COSTS[i].Column, row.Costs[i]));
            }

            cells.Add(Integer(row.BlockingWaits));
            cells.Add(Time(row.BlockingWaitMs));
            cells.Add(Integer(row.LogMessages));
            for (int i = 0; i < row.MemoryBefore.Length; i++)
            {
                cells.Add(Megabytes(row.MemoryBefore[i]));
                cells.Add(Megabytes(row.MemoryAfter[i]));
                cells.Add(Megabytes(row.MemoryPeak[i]));
            }

            return string.Join(",", cells);
        }

        private static string Integer(long value) => value.ToString(CultureInfo.InvariantCulture);

        // "end:length" in whole ms, longest first: 3441:2722|4100:310.
        private static string Frames(IReadOnlyList<(double Ms, double AtMs)> frames)
        {
            var cells = new List<string>(frames.Count);
            foreach ((double ms, double atMs) in frames)
            {
                cells.Add(atMs.ToString(WHOLE_FORMAT, CultureInfo.InvariantCulture) + FRAME_PART_SEPARATOR +
                          ms.ToString(WHOLE_FORMAT, CultureInfo.InvariantCulture));
            }

            return string.Join(FRAME_SEPARATOR, cells);
        }

        private static string Time(double? milliseconds) => milliseconds.HasValue
            ? milliseconds.Value.ToString(TIME_FORMAT, CultureInfo.InvariantCulture)
            : string.Empty;

        private static string Cost(string column, long? value)
        {
            if (!value.HasValue)
            {
                return UNAVAILABLE;
            }

            return column.EndsWith(TIME_COLUMN_SUFFIX, System.StringComparison.Ordinal)
                ? Time(value.Value / NANOSECONDS_PER_MS)
                : Integer(value.Value);
        }

        private static string Megabytes(long? bytes) => bytes.HasValue ? Time(bytes.Value / BYTES_PER_MB) : UNAVAILABLE;
    }
}
#endif
