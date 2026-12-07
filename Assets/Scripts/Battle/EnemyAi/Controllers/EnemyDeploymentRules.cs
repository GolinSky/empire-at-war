namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>Hold, retry and wave-size rules for the AI's finished builds.</summary>
    internal static class EnemyDeploymentRules
    {
        internal const float DEPLOYMENT_RETRY_INTERVAL = 1f;
        internal const float DEPLOYMENT_TIER_B_SECONDS = 4f;
        internal const float MAX_DEPLOYMENT_HOLD_SECONDS = 8f;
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

        /// <summary>A defense wave lands when it is big enough, or when a ship has waited past the hold limit.</summary>
        internal static bool CanDeployDefenseWave(int landings, int squadronCount, bool anyPastHoldLimit) =>
            landings + squadronCount >= MINIMUM_DEFENSE_WAVE ||
            anyPastHoldLimit && (landings > 0 || squadronCount > 0);
    }
}
