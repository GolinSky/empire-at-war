namespace EmpireAtWar.Platform.Diagnostics
{
    internal sealed class BattlePerformanceCaptureMetadata
    {
        public string UnityVersion { get; }
        public string Runtime { get; }
        public string Quality { get; }
        public string Resolution { get; }
        public float RenderScale { get; }
        public float TimeScale { get; }
        public int VSyncCount { get; }
        public int TargetFrameRate { get; }
        public string GraphicsDevice { get; }
        public string Processor { get; }
        public string SourceRevision { get; }
        public string SourceState { get; }
        public string BuildGuid { get; }
        public string Scenario { get; }
        public int TargetThreshold { get; }
        public int TargetBatchSize { get; }
        public int DueThreshold { get; }

        public BattlePerformanceCaptureMetadata(
            string unityVersion,
            string runtime,
            string quality,
            string resolution,
            string graphicsDevice,
            string processor,
            string sourceRevision,
            string sourceState,
            string buildGuid,
            string scenario,
            float timeScale,
            int vSyncCount,
            int targetFrameRate,
            int targetThreshold,
            int targetBatchSize,
            int dueThreshold,
            float renderScale)
        {
            UnityVersion = unityVersion;
            Runtime = runtime;
            Quality = quality;
            Resolution = resolution;
            RenderScale = renderScale;
            TimeScale = timeScale;
            VSyncCount = vSyncCount;
            TargetFrameRate = targetFrameRate;
            GraphicsDevice = graphicsDevice;
            Processor = processor;
            SourceRevision = sourceRevision;
            SourceState = sourceState;
            BuildGuid = buildGuid;
            Scenario = scenario;
            TargetThreshold = targetThreshold;
            TargetBatchSize = targetBatchSize;
            DueThreshold = dueThreshold;
        }

        public BattlePerformanceCaptureMetadata WithCombatThresholds(int targetThreshold, int targetBatchSize, int dueThreshold)
        {
            return new BattlePerformanceCaptureMetadata(UnityVersion, Runtime, Quality, Resolution, GraphicsDevice,
                Processor, SourceRevision, SourceState, BuildGuid, Scenario, TimeScale, VSyncCount, TargetFrameRate,
                targetThreshold, targetBatchSize, dueThreshold, RenderScale);
        }
    }
}
