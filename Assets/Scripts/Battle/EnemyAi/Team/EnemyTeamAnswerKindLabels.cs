using System;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>Telemetry text of <see cref="EnemyTeamAnswerKind"/> (<c>shipLost</c> rows; Tools/BattleAudit parses it).</summary>
    internal static class EnemyTeamAnswerKindLabels
    {
        public static string ToLabel(EnemyTeamAnswerKind kind) => kind switch
        {
            EnemyTeamAnswerKind.None => "none",
            EnemyTeamAnswerKind.AllyDefense => "allyDefense",
            EnemyTeamAnswerKind.Intercept => "intercept",
            EnemyTeamAnswerKind.Hold => "hold",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
        };
    }
}
