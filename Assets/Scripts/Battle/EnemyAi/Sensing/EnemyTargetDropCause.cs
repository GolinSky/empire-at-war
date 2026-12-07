namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Why the current target (or answered armada) may not be kept; <see cref="Kept"/> while it may. <see cref="None"/>:
    /// there was no current target. Telemetry text: <see cref="EnemyTargetDropCauseLabels"/>.
    /// </summary>
    internal enum EnemyTargetDropCause
    {
        Kept,
        None,
        Removed,
        Destroyed,
        Cloaked,
        NotVisible,
        NotHostile,
        NearBase,
        OutOfFight,
        NoIntel,
        IonStorm,
        Defended,
        MineAvailable,
        ShipOverSquadron,
        Gone,
        NoThreat,
        Blocked
    }
}
