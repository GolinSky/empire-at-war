namespace EmpireAtWar.Entities.EnemyFaction.Models
{
    /// <summary>
    /// G3 (D2, 2026-11-30): a rich AI at the cap must act. When the paid reserve is full and the money pays one fleet
    /// replacement, the fleet always holds an offensive task and accepts losses, so money converts into ships.
    /// </summary>
    public static class EnemyMustSpendRule
    {
        /// <summary>Credits to rebuild a whole field fleet at the average price per population slot.</summary>
        public static float FleetReplacementCost(float priceSum, float slotSum, int maxUnitCapacity) =>
            slotSum > 0f ? maxUnitCapacity * priceSum / slotSum : float.PositiveInfinity;

        public static bool MustSpend(bool reserveFull, float money, float fleetReplacementCost) =>
            reserveFull && money >= fleetReplacementCost;
    }
}
