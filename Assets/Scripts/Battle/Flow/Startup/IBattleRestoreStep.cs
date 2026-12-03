namespace EmpireAtWar.Battle.Flow
{
    /// <summary>Restores the pending save during startup, after the map loads.</summary>
    public interface IBattleRestoreStep
    {
        /// <returns>False when there was no save or restoring it failed.</returns>
        bool TryRestore();
    }
}
