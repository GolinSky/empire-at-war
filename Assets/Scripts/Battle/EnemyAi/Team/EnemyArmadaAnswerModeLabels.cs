using System;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Telemetry text of <see cref="EnemyArmadaAnswerMode"/> (<c>armadaPick</c>, <c>armadaResponse</c> rows;
    /// Tools/BattleAudit parses it).
    /// </summary>
    internal static class EnemyArmadaAnswerModeLabels
    {
        public static string ToLabel(EnemyArmadaAnswerMode mode) => mode switch
        {
            EnemyArmadaAnswerMode.None => "none",
            EnemyArmadaAnswerMode.Intercept => "intercept",
            EnemyArmadaAnswerMode.Hold => "hold",
            EnemyArmadaAnswerMode.Gather => "gather",
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null)
        };
    }
}
