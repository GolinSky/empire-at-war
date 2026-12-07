namespace EmpireAtWar.Battle.EnemyAi
{
    public interface IEnemyAiDebugInfo
    {
        EnemyStrategicDecision LastDecision { get; }
        EnemyStrategicSnapshot LastSnapshot { get; }
        /// <summary>False until the first strategic decision fills <see cref="LastSnapshot"/>.</summary>
        bool HasDecision { get; }
    }
}
