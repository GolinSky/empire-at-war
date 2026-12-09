namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// A buy that runs before <see cref="EnemyProductionStrategy"/>'s main choice, in a fixed order (outdated order swap,
    /// patrol wing, heroes, stealth scout, ally siege platform). True: it bought, and the tick ends.
    /// </summary>
    internal interface IEnemyPurchaseStep
    {
        /// <param name="shipCount">Own ships alive or bought.</param>
        /// <param name="capacityBlocked">The last tick's ship choice was affordable but blocked by the unit cap.</param>
        bool TryBuy(int shipCount, bool capacityBlocked);
    }
}
