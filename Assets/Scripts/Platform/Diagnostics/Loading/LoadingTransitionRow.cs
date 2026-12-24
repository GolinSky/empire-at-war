#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;

namespace EmpireAtWar.Platform.Diagnostics
{
    /// <summary>
    /// One transition while it runs, then one CSV row. Times are seconds of the caller's clock; null = not reached
    /// (checkpoints, end) or not sampled (costs, memory).
    /// </summary>
    internal sealed class LoadingTransitionRow
    {
        internal const double SLOW_FRAME_MS = 33d;
        private const double MS_PER_SECOND = 1000d;

        internal const int LONGEST_FRAMES = 5;

        private readonly double _startSeconds;
        private readonly List<(double Ms, double AtMs)> _longestFrames =
            new List<(double Ms, double AtMs)>(LONGEST_FRAMES + 1);

        internal LoadingTransitionRow(LoadingTransition transition, int cycle, double startSeconds, int startFrame)
        {
            Transition = transition;
            Cycle = cycle;
            _startSeconds = startSeconds;
            StartFrame = startFrame;
        }

        internal LoadingTransition Transition { get; }
        internal int Cycle { get; }
        internal int StartFrame { get; }
        /// <summary>The frame the transition ended in; its costs still belong to the row.</summary>
        internal int EndFrame { get; private set; }
        internal bool IsCompleted => EndMs.HasValue;
        internal double? EndMs { get; private set; }
        internal double?[] CheckpointMs { get; } = new double?[LoadingTransitionCsv.CHECKPOINT_COLUMNS.Length];
        internal double? LongestFrameMs { get; private set; }
        /// <summary>When the longest frame ended, in ms after the request.</summary>
        internal double? LongestFrameAtMs { get; private set; }
        /// <summary>The <see cref="LONGEST_FRAMES"/> longest frames, longest first: length and end time in ms.</summary>
        internal IReadOnlyList<(double Ms, double AtMs)> LongestFrames => _longestFrames;
        internal int SlowFrames { get; private set; }
        internal long?[] Costs { get; } = new long?[LoadingBuiltinRecorders.COSTS.Length];
        internal long?[] MemoryBefore { get; } = new long?[LoadingBuiltinRecorders.MEMORY.Length];
        internal long?[] MemoryAfter { get; } = new long?[LoadingBuiltinRecorders.MEMORY.Length];
        internal long?[] MemoryPeak { get; } = new long?[LoadingBuiltinRecorders.MEMORY.Length];
        internal int BlockingWaits { get; private set; }
        internal double BlockingWaitMs { get; private set; }
        /// <summary>Messages logged before the row started; becomes the row's own count in <see cref="CloseLog"/>.</summary>
        internal int LogMessages { get; set; }

        internal double ElapsedMs(double nowSeconds) => (nowSeconds - _startSeconds) * MS_PER_SECOND;

        internal void Mark(LoadingCheckpoint checkpoint, double nowSeconds) =>
            CheckpointMs[(int)checkpoint] = ElapsedMs(nowSeconds);

        internal void End(double nowSeconds, int frame)
        {
            EndMs = ElapsedMs(nowSeconds);
            EndFrame = frame;
        }

        /// <param name="frameMs">Length of the completed frame.</param>
        /// <param name="nowSeconds">The time that frame ended.</param>
        /// <param name="frameMs">Length of the completed frame.</param>
        /// <param name="nowSeconds">The time that frame ended.</param>
        internal void AddFrame(double frameMs, double nowSeconds)
        {
            double atMs = ElapsedMs(nowSeconds);
            if (!LongestFrameMs.HasValue || frameMs > LongestFrameMs.Value)
            {
                LongestFrameMs = frameMs;
                LongestFrameAtMs = atMs;
            }

            int index = _longestFrames.FindIndex(frame => frameMs > frame.Ms);
            _longestFrames.Insert(index < 0 ? _longestFrames.Count : index, (frameMs, atMs));
            if (_longestFrames.Count > LONGEST_FRAMES)
            {
                _longestFrames.RemoveAt(LONGEST_FRAMES);
            }

            if (frameMs > SLOW_FRAME_MS)
            {
                SlowFrames++;
            }
        }

        internal void AddCost(int index, long? value)
        {
            // A recorder can return a negative sample for a marker that was open across the frame boundary.
            if (value.HasValue && value.Value >= 0L)
            {
                Costs[index] = (Costs[index] ?? 0L) + value.Value;
            }
        }

        internal void AddMemory(int index, long? value)
        {
            if (!value.HasValue)
            {
                return;
            }

            if (!MemoryBefore[index].HasValue)
            {
                MemoryBefore[index] = value;
            }

            MemoryAfter[index] = value;
            MemoryPeak[index] = Math.Max(MemoryPeak[index] ?? 0L, value.Value);
        }

        internal void AddBlockingWait(double milliseconds)
        {
            BlockingWaits++;
            BlockingWaitMs += milliseconds;
        }

        internal void CloseLog(int totalMessages) => LogMessages = totalMessages - LogMessages;
    }
}
#endif
