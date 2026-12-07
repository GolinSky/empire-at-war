namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Outcome of the out-of-vision hunt of the remembered fleet: go, or why not. Telemetry text:
    /// <see cref="EnemyHuntMemoryOutcomeLabels"/>.
    /// </summary>
    internal enum EnemyHuntMemoryOutcome
    {
        Go,
        HoldsCenter,
        NearHostileBase,
        Outmatched,
        TargetLeftVision
    }
}
