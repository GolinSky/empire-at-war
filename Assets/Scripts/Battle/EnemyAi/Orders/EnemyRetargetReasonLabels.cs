using System;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>Telemetry text of <see cref="EnemyRetargetReason"/> (<c>retarget=</c> in ai_orders rows).</summary>
    internal static class EnemyRetargetReasonLabels
    {
        public static string ToLabel(EnemyRetargetReason reason) => reason switch
        {
            EnemyRetargetReason.New => "new",
            EnemyRetargetReason.Slot => "slot",
            EnemyRetargetReason.Dead => "dead",
            EnemyRetargetReason.Cloaked => "cloaked",
            EnemyRetargetReason.OutOfReach => "outOfReach",
            _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, null)
        };
    }
}
