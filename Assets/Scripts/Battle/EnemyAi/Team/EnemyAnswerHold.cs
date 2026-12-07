namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Hold and grace timer of one team answer: when the current answer started (it stands at least a hold time) and
    /// when its cause was last seen (it outlives a short lull by a grace time).
    /// </summary>
    internal sealed class EnemyAnswerHold
    {
        public float Started { get; private set; } = float.NegativeInfinity;
        public float LastSeen { get; private set; } = float.NegativeInfinity;

        public void Start(float now) => Started = now;

        public void See(float now) => LastSeen = now;

        /// <summary>The answer has not stood <paramref name="seconds"/> yet.</summary>
        public bool IsHeld(float now, float seconds) => now - Started < seconds;

        /// <summary>The cause was seen less than <paramref name="seconds"/> ago.</summary>
        public bool InGrace(float now, float seconds) => now - LastSeen < seconds;

        /// <summary>No answer stands: the next one starts a new hold.</summary>
        public void Stop() => Started = float.NegativeInfinity;
    }
}
