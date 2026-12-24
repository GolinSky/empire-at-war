#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace EmpireAtWar.Platform.Diagnostics
{
    /// <summary>
    /// Measures the transitions of a loading tour and writes one CSV row each. The tour begins and ends them, game
    /// code reports the steps through <see cref="LoadingCheckpoints"/>, and <see cref="Sample"/> runs once per frame.
    /// A row is written one frame after its end, when the engine has published the costs of the last frame.
    /// </summary>
    internal sealed class LoadingTransitionCapture : IDisposable
    {
        internal const double REVEAL_WINDOW_MS = 5000d;
        private const double MS_PER_SECOND = 1000d;

        private readonly LoadingBuiltinRecorders _recorders = new LoadingBuiltinRecorders();
        // A transition may start in the frame the previous one ended in; that frame counts for both.
        private readonly List<LoadingTransitionRow> _rows = new List<LoadingTransitionRow>();
        private readonly LoadingTransitionCsv _csv;
        private readonly long?[] _lastMemory = new long?[LoadingBuiltinRecorders.MEMORY.Length];
        private double _blockingWaitStart;
        private int _logMessages;
        private bool _hasRetriedRecorders;

        internal LoadingTransitionCapture(string outFolder, string runId)
        {
            _csv = new LoadingTransitionCsv(outFolder, runId);
            Application.logMessageReceivedThreaded += CountLogMessage;
        }

        /// <summary>No transition runs and every row is written.</summary>
        internal bool IsIdle => _rows.Count == 0;

        private static double Now => Time.realtimeSinceStartupAsDouble;

        public void Dispose()
        {
            Application.logMessageReceivedThreaded -= CountLogMessage;
            _recorders.Dispose();
        }

        /// <summary>Starts <see cref="LoadingTransition.LaunchToMenu"/> at the process start the run script measured.</summary>
        internal void BeginLaunch(DateTimeOffset processStart) =>
            Begin(LoadingTransition.LaunchToMenu, 0, Now - (DateTimeOffset.UtcNow - processStart).TotalSeconds);

        internal void Begin(LoadingTransition transition, int cycle) => Begin(transition, cycle, Now);

        internal void End(LoadingTransition transition) => Running(transition).End(Now, Time.frameCount);

        internal bool IsRunning(LoadingTransition transition) =>
            _rows.Exists(row => row.Transition == transition && !row.IsCompleted);

        internal void Mark(LoadingCheckpoint checkpoint)
        {
            double now = Now;
            foreach (LoadingTransitionRow row in _rows)
            {
                if (!row.IsCompleted)
                {
                    row.Mark(checkpoint, now);
                }
            }
        }

        internal void StartReveal()
        {
            Mark(LoadingCheckpoint.FadeOutStarted);
            // The battle was started from the menu or by a restart; either row ends here.
            LoadingTransition load = IsRunning(LoadingTransition.BattleRestart)
                ? LoadingTransition.BattleRestart
                : LoadingTransition.MenuToBattle;
            int cycle = Running(load).Cycle;
            End(load);
            Begin(LoadingTransition.BattleReveal, cycle);
        }

        internal void BeginBlockingWait() => _blockingWaitStart = Now;

        internal void EndBlockingWait()
        {
            double milliseconds = (Now - _blockingWaitStart) * MS_PER_SECOND;
            foreach (LoadingTransitionRow row in _rows)
            {
                if (!row.IsCompleted)
                {
                    row.AddBlockingWait(milliseconds);
                }
            }
        }

        /// <summary>Reads the frame that just completed.</summary>
        internal void Sample()
        {
            int completedFrame = Time.frameCount - 1;
            double now = Now;
            foreach (LoadingTransitionRow row in _rows)
            {
                if (completedFrame < row.StartFrame)
                {
                    continue;
                }

                AddFrame(row, now);
                if (row.Transition == LoadingTransition.BattleReveal && !row.IsCompleted &&
                    row.ElapsedMs(now) >= REVEAL_WINDOW_MS)
                {
                    row.End(now, completedFrame);
                }
            }

            for (int i = 0; i < _lastMemory.Length; i++)
            {
                _lastMemory[i] = _recorders.ReadMemory(i);
            }

            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].IsCompleted && completedFrame >= _rows[i].EndFrame)
                {
                    Write(_rows[i]);
                    _rows.RemoveAt(i--);
                }
            }

            // Listing the markers allocates: only between transitions.
            if (IsIdle && !_hasRetriedRecorders)
            {
                _hasRetriedRecorders = true;
                if (_recorders.HasMissing)
                {
                    _recorders.StartMissing();
                }
            }
        }

        /// <summary>The tour failed: writes what is still open; a transition without an end is not completed.</summary>
        internal void Abort()
        {
            foreach (LoadingTransitionRow row in _rows)
            {
                Write(row);
            }

            _rows.Clear();
        }

        private void Begin(LoadingTransition transition, int cycle, double startSeconds)
        {
            var row = new LoadingTransitionRow(transition, cycle, startSeconds, Time.frameCount)
            {
                LogMessages = Volatile.Read(ref _logMessages)
            };
            // "Before" is the last frame without the transition's own work.
            for (int i = 0; i < _lastMemory.Length; i++)
            {
                row.AddMemory(i, _lastMemory[i]);
            }

            _rows.Add(row);
        }

        private LoadingTransitionRow Running(LoadingTransition transition) =>
            _rows.Find(row => row.Transition == transition && !row.IsCompleted) ??
            throw new InvalidOperationException($"No {transition} transition is running.");

        private void AddFrame(LoadingTransitionRow row, double now)
        {
            row.AddFrame(Time.unscaledDeltaTime * MS_PER_SECOND, now);
            for (int i = 0; i < LoadingBuiltinRecorders.COSTS.Length; i++)
            {
                row.AddCost(i, _recorders.ReadCost(i));
            }

            for (int i = 0; i < LoadingBuiltinRecorders.MEMORY.Length; i++)
            {
                row.AddMemory(i, _recorders.ReadMemory(i));
            }
        }

        private void Write(LoadingTransitionRow row)
        {
            row.CloseLog(Volatile.Read(ref _logMessages));
            _csv.Append(row);
        }

        private void CountLogMessage(string message, string stackTrace, LogType type) =>
            Interlocked.Increment(ref _logMessages);
    }
}
#endif
