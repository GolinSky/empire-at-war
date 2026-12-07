using System;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>Telemetry text of <see cref="EnemyStateBypass"/> (<c>stateSwitch</c> rows; Tools/BattleAudit parses it).</summary>
    internal static class EnemyStateBypassLabels
    {
        public static string ToLabel(EnemyStateBypass bypass) => bypass switch
        {
            EnemyStateBypass.None => "none",
            EnemyStateBypass.NoShips => "noShips",
            EnemyStateBypass.StationLost => "stationLost",
            EnemyStateBypass.Disengage => "disengage",
            EnemyStateBypass.LosingFight => "losingFight",
            EnemyStateBypass.StandAndFight => "standAndFight",
            EnemyStateBypass.Defend => "defend",
            _ => throw new ArgumentOutOfRangeException(nameof(bypass), bypass, null)
        };
    }
}
