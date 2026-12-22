namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>Hold, retry and wave-size rules for the AI's finished builds.</summary>
    internal static class EnemyDeploymentRules
    {
        internal const float DEPLOYMENT_RETRY_INTERVAL = 1f;
        internal const float DEPLOYMENT_TIER_B_SECONDS = 4f;
        internal const float MAX_DEPLOYMENT_HOLD_SECONDS = 8f;
        /// <summary>
        /// After the opening, freed live capacity is kept this long for the strongest held ship that does not fit; then
        /// the next fitting ship lands and the hold starts again. Battle 20261208_103424: ~4 landings a minute per AI
        /// after minute 20 free a capital's room in 2–3 minutes, while held ships waited a median 5–10 minutes.
        /// </summary>
        internal const float STRONGEST_SHIP_HOLD_SECONDS = 180f;

        /// <summary>
        /// Run G (user 2026-12-09): the strongest held ship is a flagship (<see cref="EnemyFieldCapacityRule.FLAGSHIP_CAPACITY"/>
        /// or more) that the whole field cap can take: its hold is not skipped by a fleet emergency and does not expire,
        /// so the field shrinks until it fits. Battle 20261209_223547: an Executor (50) bought at minute 16.1 never landed
        /// in 21 minutes; the emergency skip (on ~77 % of the time) and the 180 s expiry landed the next fitting ship each
        /// time. A ship larger than the whole cap can never fit and keeps the bounded hold (no landing deadlock).
        /// </summary>
        internal static bool IsFlagshipHold(int waiterCapacity, int maxUnitCapacity) =>
            waiterCapacity >= EnemyFieldCapacityRule.FLAGSHIP_CAPACITY && waiterCapacity <= maxUnitCapacity;
        internal const float DEPLOYMENT_TIER_D_SECONDS = 12f;
        internal const float DEPLOYMENT_EMERGENCY_SECONDS = 15f;
        internal const float LONE_REINFORCEMENT_WAIT_SECONDS = 12f;
        internal const int MINIMUM_DEFENSE_WAVE = 2;
        internal const int MINIMUM_REINFORCEMENT_WAVE = 3;
        /// <summary>Fewest ships landing in one tick that may flank (user 2026-12-07: a small armada, not one ship).</summary>
        internal const int FLANK_MIN_WAVE = 2;
        /// <summary>
        /// A flank wave lands only when the known hostiles near the fight need at least this long to destroy it: its
        /// size and quality follow the fleet it flanks.
        /// </summary>
        internal const float FLANK_HOLD_SECONDS = 20f;
        internal const float ASSAULT_WAVE_INTERVAL = 30f;
        /// <summary>
        /// Ships and squadrons spawned per production tick. A released wave over this lands over the next ticks under
        /// the same landing plan: one ship spawn costs 10–20 ms, a whole wave in one frame 80–190 ms.
        /// </summary>
        internal const int MAX_COMBAT_SPAWNS_PER_TICK = 2;
        internal const float STATION_PLACEMENT_RETRY_SECONDS = 10f;
        internal const float STRUCTURE_PLACEMENT_RETRY_SECONDS = 5f;
        /// <summary>A refunded stationless capital is reported at most once per this many seconds (aggregated).</summary>
        internal const float CAPITAL_REFUND_REPORT_SECONDS = 60f;

        /// <summary>Ready combat units a held reserve waits for; zero releases each unit as it is built.</summary>
        internal static int GetMinimumGroup(bool holdReserve, bool landingOpeningFleet, bool defendHome) =>
            !holdReserve || landingOpeningFleet ? 0 :
            defendHome ? MINIMUM_DEFENSE_WAVE : MINIMUM_REINFORCEMENT_WAVE;

        /// <summary>Seconds a ready unit waits for its group before it lands alone.</summary>
        internal static float GetGroupWaitSeconds(bool allowLoneUnit) =>
            allowLoneUnit ? LONE_REINFORCEMENT_WAIT_SECONDS : DEPLOYMENT_EMERGENCY_SECONDS;

        /// <summary>
        /// A defense wave lands when it is big enough, or when a ship has waited past the hold limit. Against a known
        /// siege (<paramref name="defenseRating"/> finite) the size follows the siege instead (battle 20261207_125225:
        /// pairs landed into a 36–43 ship siege, ~55 ships lost): ships land once the defenders with them rate
        /// <see cref="DEFENSE_WAVE_MIN_ADVANTAGE"/>, a critical station takes them from
        /// <see cref="DEFENSE_WAVE_CRITICAL_ADVANTAGE"/>, below that they wait for a massed wave.
        /// </summary>
        internal static bool CanDeployDefenseWave(int landings, int squadronCount, bool anyPastHoldLimit,
            float defenseRating = float.PositiveInfinity, bool stationCritical = false)
        {
            if (landings > 0 && !float.IsPositiveInfinity(defenseRating))
            {
                return defenseRating >= (stationCritical ? DEFENSE_WAVE_CRITICAL_ADVANTAGE : DEFENSE_WAVE_MIN_ADVANTAGE);
            }

            return landings + squadronCount >= MINIMUM_DEFENSE_WAVE ||
                   anyPastHoldLimit && (landings > 0 || squadronCount > 0);
        }

        /// <summary>A defense wave against a known siege lands once the defenders with it rate at least this.</summary>
        internal const float DEFENSE_WAVE_MIN_ADVANTAGE = 0.5f;
        /// <summary>The same for a critical station: one third, the late-defender line.</summary>
        internal const float DEFENSE_WAVE_CRITICAL_ADVANTAGE = 1f / 3f;
    }
}
