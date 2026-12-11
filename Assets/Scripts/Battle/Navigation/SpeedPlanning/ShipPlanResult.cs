namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// One Burst plan (O4). Found: the profile starts at <see cref="StartSpeed"/> and is <see cref="PieceCount"/>
    /// (duration, acceleration) pairs, then <see cref="BlockerCount"/> (owner, kind) pairs, in the job's stream.
    /// </summary>
    internal readonly struct ShipPlanResult
    {
        public const int FAILURE_NONE = 0;
        public const int FAILURE_BUDGET = 1;
        public const int FAILURE_EXHAUSTED = 2;

        public readonly bool Found;
        public readonly int Failure;
        public readonly bool SawTraffic;
        public readonly int Expansions;
        public readonly float StartSpeed;
        public readonly int PieceCount;
        public readonly int BlockerCount;

        public ShipPlanResult(bool found, int failure, bool sawTraffic, int expansions, float startSpeed, int pieceCount,
            int blockerCount)
        {
            Found = found;
            Failure = failure;
            SawTraffic = sawTraffic;
            Expansions = expansions;
            StartSpeed = startSpeed;
            PieceCount = pieceCount;
            BlockerCount = blockerCount;
        }
    }
}
