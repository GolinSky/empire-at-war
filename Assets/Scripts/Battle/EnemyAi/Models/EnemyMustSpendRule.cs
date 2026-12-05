namespace EmpireAtWar.Battle.EnemyAi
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

        /// <summary>
        /// Seconds the reserve still counts as full after the cap was last reached. A ship death drops the field below the
        /// cap until the replacement is bought; without the hold must-spend flipped every second and switched the
        /// losing-fight retreat on and off (spectator battle 2026-12-05 21:38: assault ↔ retreat every 1–10 s).
        /// </summary>
        public const float RESERVE_FULL_HOLD_SECONDS = 20f;

        public static bool MustSpend(bool reserveFull, float money, float fleetReplacementCost) =>
            reserveFull && money >= fleetReplacementCost;

        /// <summary>
        /// The reserve counts as full at the cap and for <see cref="RESERVE_FULL_HOLD_SECONDS"/> after it. A time from
        /// before a clock reset (later than <paramref name="now"/>) does not count.
        /// </summary>
        public static bool IsReserveFull(bool atCap, float now, float lastFullAt) =>
            atCap || now >= lastFullAt && now - lastFullAt <= RESERVE_FULL_HOLD_SECONDS;
    }
}
