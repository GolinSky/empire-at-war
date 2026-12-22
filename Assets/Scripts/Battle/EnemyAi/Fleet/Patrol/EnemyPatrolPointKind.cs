namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>What a patrol point marks. Telemetry text: <see cref="EnemyPatrolPointKindLabels"/>.</summary>
    public enum EnemyPatrolPointKind
    {
        Sector,
        Relay,
        AlliedMine,
        Mine,
        Satellite,
        HostileStructure,
        Intel,
        Dock
    }
}
