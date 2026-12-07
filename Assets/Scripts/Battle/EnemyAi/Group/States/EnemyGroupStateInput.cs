namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>What a group state reads to gate, score and size one decision of its group.</summary>
    internal readonly struct EnemyGroupStateInput
    {
        public EnemyStrategicSnapshot Snapshot { get; }
        public EnemyAiDifficultyProfile Profile { get; }
        public bool CaptureDetachment { get; }
        /// <summary>The group can assemble a force for an offense this cycle.</summary>
        public bool AllowOffense { get; }
        /// <summary>A failed assault still waits for its retry time (never under must-spend).</summary>
        public bool AssaultRetryWait { get; }
        /// <summary>The group's last state was <see cref="EnemyStrategicState.CaptureZone"/>.</summary>
        public bool WasCapturing { get; }

        public EnemyGroupStateInput(EnemyStrategicSnapshot snapshot, EnemyAiDifficultyProfile profile,
            bool captureDetachment, bool allowOffense, bool assaultRetryWait, bool wasCapturing)
        {
            Snapshot = snapshot;
            Profile = profile;
            CaptureDetachment = captureDetachment;
            AllowOffense = allowOffense;
            AssaultRetryWait = assaultRetryWait;
            WasCapturing = wasCapturing;
        }
    }
}
