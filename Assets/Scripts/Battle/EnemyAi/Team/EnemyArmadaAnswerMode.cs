namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// The main force's answer to an armada: none, intercept it, hold at the asset (the team wins there) or gather
    /// under the asset's platforms. Telemetry text: <see cref="EnemyArmadaAnswerModeLabels"/>.
    /// </summary>
    internal enum EnemyArmadaAnswerMode
    {
        None,
        Intercept,
        Hold,
        Gather
    }
}
