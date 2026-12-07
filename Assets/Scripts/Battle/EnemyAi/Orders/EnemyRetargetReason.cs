namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Why a strike ship gets a new attack order: no target before, same target in a new formation slot, or the kept
    /// target died, cloaked or fell out of reach. Telemetry text: <see cref="EnemyRetargetReasonLabels"/>.
    /// </summary>
    internal enum EnemyRetargetReason
    {
        New,
        Slot,
        Dead,
        Cloaked,
        OutOfReach
    }
}
