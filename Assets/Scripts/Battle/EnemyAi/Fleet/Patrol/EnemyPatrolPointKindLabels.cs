using System;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>Telemetry text of <see cref="EnemyPatrolPointKind"/> (<c>poiKind=</c> in patrolTarget rows).</summary>
    internal static class EnemyPatrolPointKindLabels
    {
        public static string ToLabel(EnemyPatrolPointKind kind) => kind switch
        {
            EnemyPatrolPointKind.Sector => "sector",
            EnemyPatrolPointKind.Relay => "relay",
            EnemyPatrolPointKind.AlliedMine => "alliedMine",
            EnemyPatrolPointKind.Mine => "mine",
            EnemyPatrolPointKind.Satellite => "satellite",
            EnemyPatrolPointKind.HostileStructure => "hostileStructure",
            EnemyPatrolPointKind.Intel => "intel",
            EnemyPatrolPointKind.Dock => "dock",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
        };
    }
}
