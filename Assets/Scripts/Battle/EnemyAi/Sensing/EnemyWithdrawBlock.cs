namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Why <see cref="EnemyWithdrawRoute.FindWithdrawPoint"/> found no withdraw point; <see cref="None"/> when it found one.
    /// Telemetry text: <see cref="EnemyWithdrawBlockLabels"/>.
    /// </summary>
    public enum EnemyWithdrawBlock
    {
        None,
        NoOwnShips,
        NoLocalThreat,
        StationPressure,
        UnderFire,
        AlliedStation,
        InAlliedZone,
        NoCandidate,
        AtPoint,
        CutOff
    }
}
