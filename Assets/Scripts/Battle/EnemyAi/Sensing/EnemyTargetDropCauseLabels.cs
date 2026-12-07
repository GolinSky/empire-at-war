using System;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Telemetry text of <see cref="EnemyTargetDropCause"/> (<c>objectiveSwitch</c>, <c>armadaPick</c> causes;
    /// Tools/BattleAudit parses it). <see cref="EnemyTargetDropCause.Kept"/> is never written as a cause.
    /// </summary>
    internal static class EnemyTargetDropCauseLabels
    {
        public static string ToLabel(EnemyTargetDropCause cause) => cause switch
        {
            EnemyTargetDropCause.Kept => "kept",
            EnemyTargetDropCause.None => "none",
            EnemyTargetDropCause.Removed => "removed",
            EnemyTargetDropCause.Destroyed => "destroyed",
            EnemyTargetDropCause.Cloaked => "cloaked",
            EnemyTargetDropCause.NotVisible => "notVisible",
            EnemyTargetDropCause.NotHostile => "notHostile",
            EnemyTargetDropCause.NearBase => "nearBase",
            EnemyTargetDropCause.OutOfFight => "outOfFight",
            EnemyTargetDropCause.NoIntel => "noIntel",
            EnemyTargetDropCause.IonStorm => "ionStorm",
            EnemyTargetDropCause.Defended => "defended",
            EnemyTargetDropCause.MineAvailable => "mineAvailable",
            EnemyTargetDropCause.ShipOverSquadron => "shipOverSquadron",
            EnemyTargetDropCause.Gone => "gone",
            EnemyTargetDropCause.NoThreat => "noThreat",
            EnemyTargetDropCause.Blocked => "blocked",
            _ => throw new ArgumentOutOfRangeException(nameof(cause), cause, null)
        };
    }
}
