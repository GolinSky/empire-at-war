namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>The kind of team request a group answers. Telemetry text: <see cref="EnemyTeamAnswerKindLabels"/>.</summary>
    internal enum EnemyTeamAnswerKind
    {
        None,
        AllyDefense,
        Intercept,
        Hold
    }
}
