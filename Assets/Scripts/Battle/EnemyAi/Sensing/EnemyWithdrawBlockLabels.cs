using System;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>Telemetry text of <see cref="EnemyWithdrawBlock"/> (<c>withdraw=</c> in decision and sample rows).</summary>
    internal static class EnemyWithdrawBlockLabels
    {
        public static string ToLabel(EnemyWithdrawBlock block) => block switch
        {
            EnemyWithdrawBlock.None => "none",
            EnemyWithdrawBlock.NoOwnShips => "noOwnShips",
            EnemyWithdrawBlock.NoLocalThreat => "noLocalThreat",
            EnemyWithdrawBlock.StationPressure => "stationPressure",
            EnemyWithdrawBlock.UnderFire => "underFire",
            EnemyWithdrawBlock.AlliedStation => "alliedStation",
            EnemyWithdrawBlock.InAlliedZone => "inAlliedZone",
            EnemyWithdrawBlock.NoCandidate => "noCandidate",
            EnemyWithdrawBlock.AtPoint => "atPoint",
            EnemyWithdrawBlock.CutOff => "cutOff",
            _ => throw new ArgumentOutOfRangeException(nameof(block), block, null)
        };
    }
}
