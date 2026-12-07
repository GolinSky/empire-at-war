using System;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>Telemetry text of <see cref="EnemyHuntMemoryOutcome"/> (<c>huntMemory</c> rows; Tools/BattleAudit parses it).</summary>
    internal static class EnemyHuntMemoryOutcomeLabels
    {
        public static string ToLabel(EnemyHuntMemoryOutcome outcome) => outcome switch
        {
            EnemyHuntMemoryOutcome.Go => "go",
            EnemyHuntMemoryOutcome.HoldsCenter => "rejected:holdsCenter",
            EnemyHuntMemoryOutcome.NearHostileBase => "rejected:nearHostileBase",
            EnemyHuntMemoryOutcome.Outmatched => "rejected:outmatched",
            EnemyHuntMemoryOutcome.TargetLeftVision => "targetLeftVision",
            _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, null)
        };
    }
}
