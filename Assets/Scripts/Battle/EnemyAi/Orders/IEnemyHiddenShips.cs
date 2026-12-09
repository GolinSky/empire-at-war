namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// P6: AI ships that should stay cloaked while hostiles are near (the stealth scout on duty).
    /// <see cref="EnemyShipAbilityController"/> reads it; <see cref="EnemyStealthScout"/> answers it.
    /// </summary>
    public interface IEnemyHiddenShips
    {
        bool StaysHidden(long entityId);
    }
}
