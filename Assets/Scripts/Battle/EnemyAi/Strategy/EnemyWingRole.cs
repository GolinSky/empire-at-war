namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>What a wing group of the AI is for.</summary>
    public enum EnemyWingRole
    {
        /// <summary>Group A: holds the center; lands on its mining spots (base-side first); retakes and stays.</summary>
        Center,
        /// <summary>
        /// Group B: one per outer zone, landing on the zone's mining spot; once its zone is taken, the next outer
        /// zone; with none left it raids mines.
        /// </summary>
        Outer
    }
}
