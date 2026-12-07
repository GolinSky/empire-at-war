namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Why a decision skips the retreat latch and the minimum state hold this cycle; <see cref="None"/> keeps both.
    /// Telemetry text: <see cref="EnemyStateBypassLabels"/>.
    /// </summary>
    public enum EnemyStateBypass
    {
        None,
        NoShips,
        StationLost,
        Disengage,
        LosingFight,
        StandAndFight,
        Defend
    }
}
