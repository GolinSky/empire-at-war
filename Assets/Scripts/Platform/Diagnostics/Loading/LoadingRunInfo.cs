#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using UnityEngine;

namespace EmpireAtWar.Platform.Diagnostics
{
    /// <summary>What one loading tour ran on (<c>run.json</c>); field names are the JSON keys.</summary>
    [Serializable]
    public sealed class LoadingRunInfo
    {
        private const string FILE_NAME = "run.json";

        public string runId;
        public string dateUtc;
        public string buildGuid;
        public string commit;
        public string unityVersion;
        public string qualityLevel;
        public int vSyncCount;
        public int targetFrameRate;
        public string resolution;
        public string graphicsDevice;
        public string scenario;
        public int cycles;
        public string[] switches;

        /// <summary>The settings in effect now; the caller has applied the ones of the run.</summary>
        public LoadingRunInfo(string runId, string scenario, int cycles, string[] switches)
        {
            this.runId = runId;
            this.scenario = scenario;
            this.cycles = cycles;
            this.switches = switches;
            dateUtc = DateTime.UtcNow.ToString("O");
            buildGuid = Application.buildGUID;
            commit = BuildInfo.LoadCurrent().Commit;
            unityVersion = Application.unityVersion;
            qualityLevel = QualitySettings.names[QualitySettings.GetQualityLevel()];
            vSyncCount = QualitySettings.vSyncCount;
            targetFrameRate = Application.targetFrameRate;
            resolution = $"{Screen.width}x{Screen.height}";
            graphicsDevice = SystemInfo.graphicsDeviceName;
        }

        public void Save(string folder) => File.WriteAllText(Path.Combine(folder, FILE_NAME), JsonUtility.ToJson(this, true));
    }
}
#endif
