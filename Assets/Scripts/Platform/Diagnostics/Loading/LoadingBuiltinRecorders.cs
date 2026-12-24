#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;

namespace EmpireAtWar.Platform.Diagnostics
{
    /// <summary>
    /// Engine markers and counters of the loading capture, one value per completed frame (summed over all threads).
    /// A name this player does not expose reads as null, never as 0.
    /// </summary>
    internal sealed class LoadingBuiltinRecorders : IDisposable
    {
        /// <summary>Column and profiler name of each cost, summed over a transition. <c>_ms</c> columns are time markers.</summary>
        internal static readonly (string Column, string Name)[] COSTS =
        {
            ("gc_collect_ms", "GC.Collect"),
            ("read_object_ms", "Loading.ReadObject"),
            ("read_object_threaded_ms", "Loading.ReadObjectThreaded"),
            ("awake_from_load_ms", "Loading.AwakeFromLoad"),
            ("archive_mount_ms", "Loading.ArchiveFileSystemMount"),
            ("archive_open_ms", "Loading.ArchiveFileSystemOpen"),
            ("archive_read_ms", "Loading.ArchiveFileSystemRead"),
            ("shader_parse_ms", "Shader.Parse"),
            ("shader_create_gpu_ms", "Shader.CreateGPUProgram"),
            ("gc_allocated_bytes", "GC Allocated In Frame")
        };

        /// <summary>Column prefix and profiler name of each memory counter, in bytes.</summary>
        internal static readonly (string Column, string Name)[] MEMORY =
        {
            ("system_used", "System Used Memory"),
            ("gfx_used", "Gfx Used Memory")
        };

        private readonly ProfilerRecorder[] _costs = new ProfilerRecorder[COSTS.Length];
        private readonly ProfilerRecorder[] _memory = new ProfilerRecorder[MEMORY.Length];

        internal LoadingBuiltinRecorders()
        {
            StartMissing();
        }

        internal bool HasMissing => Array.Exists(_costs, IsMissing) || Array.Exists(_memory, IsMissing);

        /// <summary>The engine registers some markers late: starts the ones the last call did not find.</summary>
        internal void StartMissing()
        {
            var handles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            var categories = new Dictionary<string, ProfilerCategory>();
            foreach (ProfilerRecorderHandle handle in handles)
            {
                ProfilerRecorderDescription description = ProfilerRecorderHandle.GetDescription(handle);
                categories[description.Name] = description.Category;
            }

            Start(_costs, COSTS, categories);
            Start(_memory, MEMORY, categories);
        }

        internal long? ReadCost(int index) => Read(_costs[index]);

        internal long? ReadMemory(int index) => Read(_memory[index]);

        public void Dispose()
        {
            Dispose(_costs);
            Dispose(_memory);
        }

        private static void Start(ProfilerRecorder[] recorders, (string Column, string Name)[] sources,
            Dictionary<string, ProfilerCategory> categories)
        {
            for (int i = 0; i < sources.Length; i++)
            {
                if (IsMissing(recorders[i]) && categories.TryGetValue(sources[i].Name, out ProfilerCategory category))
                {
                    recorders[i] = ProfilerRecorder.StartNew(category, sources[i].Name, 1, ProfilerRecorderOptions.Default);
                }
            }
        }

        private static bool IsMissing(ProfilerRecorder recorder) => !recorder.Valid;

        // With one slot the recorder holds the last completed frame; it writes a sample every frame, 0 included.
        private static long? Read(ProfilerRecorder recorder) =>
            recorder.Valid && (recorder.Count > 0 || recorder.WrappedAround) ? recorder.GetSample(0).Value : (long?)null;

        private static void Dispose(ProfilerRecorder[] recorders)
        {
            foreach (ProfilerRecorder recorder in recorders)
            {
                if (recorder.Valid)
                {
                    recorder.Dispose();
                }
            }
        }
    }
}
#endif
