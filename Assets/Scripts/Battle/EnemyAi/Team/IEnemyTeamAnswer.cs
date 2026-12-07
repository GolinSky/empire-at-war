namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// One answer of the main force to its team (ally defense, armada, allied zone strike, human push).
    /// <see cref="EnemyShipTaskGroup"/> asks them in a fixed order; the first request wins.
    /// </summary>
    internal interface IEnemyTeamAnswer
    {
        /// <summary>The request this answer takes up this cycle; null when it has none.</summary>
        EnemyTeamRequest Select(EnemyStrategicState planned, float now);
    }
}
