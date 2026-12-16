using System;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EmpireAtWar.Platform.Diagnostics
{
    /// <summary>
    /// One streaming telemetry CSV: rows are buffered and appended every <see cref="FLUSH_INTERVAL"/> unscaled
    /// seconds, on quit and on leaving Play Mode. Each single scene load flushes and starts a new file
    /// (<see cref="TelemetryFiles.PathFor"/>); the header is written when the file is created.
    /// The owner calls <see cref="Install"/> from its own <c>RuntimeInitializeOnLoadMethod</c>.
    /// </summary>
    public sealed class TelemetryLog
    {
        private const float FLUSH_INTERVAL = 10f;

        private readonly string _suffix;
        private readonly string _header;
        private readonly Action _onReset;
        private readonly string _failureMessage;
        private readonly int _keepNewest;
        private readonly StringBuilder _lines = new StringBuilder();
        private string _path;
        private float _nextFlush;
        private bool _writeFailed;

        /// <param name="suffix">File name ending, e.g. <c>_ai.csv</c>.</param>
        /// <param name="onReset">Clears the owner's per-file state when a new file starts.</param>
        /// <param name="failureMessage">Null: a file error is thrown to the caller. Otherwise it is logged once with
        /// this text and the log stops for the rest of the run.</param>
        /// <param name="keepNewest">Above 0: on creating a file, keep only the newest files with this suffix.</param>
        public TelemetryLog(string suffix, string header, Action onReset = null, string failureMessage = null,
            int keepNewest = 0)
        {
            _suffix = suffix;
            _header = header;
            _onReset = onReset;
            _failureMessage = failureMessage;
            _keepNewest = keepNewest;
        }

        public void Install()
        {
            Reset(SceneManager.GetActiveScene().name);
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Application.quitting -= Flush;
            Application.quitting += Flush;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            UnityEditor.EditorApplication.playModeStateChanged += OnPlayModeChanged;
#endif
        }

        public void AppendLine(string line)
        {
            // Never installed (EditMode tests run battle code without Play Mode): there is no file to write to.
            if (!DiagnosticsSwitches.WriteBattleLogFiles || _path == null) return;
            _lines.AppendLine(line);
            if (Time.unscaledTime >= _nextFlush) Flush();
        }

        public void Flush()
        {
            _nextFlush = Time.unscaledTime + FLUSH_INTERVAL;
            if (_lines.Length == 0) return;
            // Turned off mid-battle: rows buffered before the change are dropped, not written.
            if (!DiagnosticsSwitches.WriteBattleLogFiles)
            {
                _lines.Clear();
                return;
            }
            if (_failureMessage == null)
            {
                Write();
                _lines.Clear();
                return;
            }

            if (!_writeFailed)
            {
                try
                {
                    Write();
                }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
                {
                    // A full or locked disk must not break the tick that reports here: the log stops for this run.
                    _writeFailed = true;
                    Debug.LogWarning($"{_failureMessage}: {exception.Message}");
                }
            }
            _lines.Clear();
        }

#if UNITY_EDITOR
        private void OnPlayModeChanged(UnityEditor.PlayModeStateChange state)
        {
            if (state == UnityEditor.PlayModeStateChange.ExitingPlayMode) Flush();
        }
#endif

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            Flush();
            Reset(scene.name);
        }

        /// <summary>Starts a new file for <paramref name="sceneName"/>. Internal for tests.</summary>
        internal void Reset(string sceneName)
        {
            _lines.Clear();
            _onReset?.Invoke();
            _nextFlush = Time.unscaledTime + FLUSH_INTERVAL;
            _path = TelemetryFiles.PathFor(sceneName, _suffix);
        }

        private void Write()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path));
            if (!File.Exists(_path))
            {
                File.WriteAllText(_path, _header + Environment.NewLine);
                if (_keepNewest > 0) PruneOldFiles();
            }
            File.AppendAllText(_path, _lines.ToString());
        }

        // Keeps the newest files so the folder cannot grow without end.
        private void PruneOldFiles()
        {
            string[] files = Directory.GetFiles(Path.GetDirectoryName(_path), "*" + _suffix);
            if (files.Length <= _keepNewest) return;
            Array.Sort(files, (left, right) => File.GetLastWriteTimeUtc(left).CompareTo(File.GetLastWriteTimeUtc(right)));
            for (int i = 0; i < files.Length - _keepNewest; i++) File.Delete(files[i]);
        }
    }
}
