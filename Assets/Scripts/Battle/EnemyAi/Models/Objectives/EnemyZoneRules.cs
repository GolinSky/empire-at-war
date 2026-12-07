using System;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>Zone rules the AI allocator, evaluator and caution memory share: cleared, selection tier, caution level, plan.</summary>
    public static class EnemyZoneRules
    {
        /// <summary>An important zone failed this often goes together with an ally.</summary>
        public const int COMBINED_FAILURES = 2;
        /// <summary>Any zone failed this often is skipped.</summary>
        public const int SKIP_FAILURES = 3;
        /// <summary>Caution added per failed capture or retake.</summary>
        public const float FAILURE_WEIGHT = 1f;
        /// <summary>Caution added per own fleet value lost at the zone (loss share 1 = the whole fleet).</summary>
        public const float LOSS_WEIGHT = 2f;
        /// <summary>Caution added when hostiles can drop reinforcements near the zone.</summary>
        public const float SPAWN_ACCESS_WEIGHT = 0.5f;
        /// <summary>Caution added by a hostile armada at the zone, fading to 0 at <see cref="ARMADA_NEAR_DISTANCE"/>.</summary>
        public const float ARMADA_WEIGHT = 1f;
        public const float ARMADA_NEAR_DISTANCE = 3000f;
        /// <summary>Caution added per missing share of an even reach rating at the zone (rating 0.5 → 0.5 × weight).</summary>
        public const float FLEET_DEFICIT_WEIGHT = 1f;
        /// <summary>A retaken zone with hostile spawn access at this level is held from outside.</summary>
        public const float HOLD_BACK_LEVEL = 1.5f;
        /// <summary>At this level a zone is skipped whatever its failures.</summary>
        public const float SKIP_LEVEL = 4f;

        /// <summary>
        /// The capture is finished and no armed hostile is left (no unit, no platform): from now on the garrison rule
        /// decides who stays (W65).
        /// </summary>
        public static bool IsCleared(EnemyZoneObjective zone) => zone.IsOwned && HasNoArmedHostile(zone);

        internal static bool HasNoArmedHostile(EnemyZoneObjective zone) =>
            !zone.IsThreatened && zone.Defenders.IsEmpty && zone.StaticDefenders == 0;

        /// <summary>
        /// A mine site on the own side, outside the center, with no armed hostile: one ship takes it, and it is the
        /// opening income. The allocator sends ships there before any other zone (user, 2026-12-05: the home mine is
        /// captured and built first; battle 13:24 sent the first ship to defend center satellites instead).
        /// </summary>
        public static bool IsFreeOwnSideMine(EnemyZoneObjective zone) =>
            zone.OpenMines > 0 && zone.IsOwnSide && !zone.IsCenter && HasNoArmedHostile(zone);

        /// <summary>
        /// Selection order before score: lower tiers win. Go zones of the chosen tier are interchangeable. The center
        /// is never excluded. Behind on zones it is the last target while it needs assembly, unless the economy
        /// already stands (an outer zone and the home mine held); a center the force beats is taken like any other
        /// enemy-side zone. A held zone under attack is the top tier whatever the verdict: its satellites fight beside
        /// the force sent.
        /// </summary>
        public static int GetTier(EnemyZoneObjective zone, EnemyZoneVerdict verdict, bool behindOnZones,
            bool strongEconomy = false)
        {
            bool go = verdict == EnemyZoneVerdict.Go;
            if (zone.IsHeldUnderAttack || zone.IsThreatened && go)
            {
                return -1;
            }

            if (!behindOnZones)
            {
                return go ? 0 : 1;
            }

            if (zone.IsOwnSide && !zone.IsCenter)
            {
                return go ? 0 : 1;
            }

            if (zone.IsCenter && !go && !strongEconomy)
            {
                return 4;
            }

            return go ? 2 : 3;
        }

        /// <summary>Caution level of a zone; 0 is a zone with no history in a fair fight.</summary>
        /// <param name="lossShare">Own value lost there over the own fleet value.</param>
        /// <param name="armadaDistance">Distance from the zone to the nearest hostile armada; infinity when none.</param>
        /// <param name="fleetRating">Reach rating of the own fleet at the zone (1 = even).</param>
        public static float GetLevel(int failures, float lossShare, bool hostileSpawnNear, float armadaDistance,
            float fleetRating)
        {
            float armada = armadaDistance >= ARMADA_NEAR_DISTANCE ? 0f : 1f - armadaDistance / ARMADA_NEAR_DISTANCE;
            return FAILURE_WEIGHT * failures + LOSS_WEIGHT * lossShare + (hostileSpawnNear ? SPAWN_ACCESS_WEIGHT : 0f) +
                ARMADA_WEIGHT * armada + FLEET_DEFICIT_WEIGHT * Math.Max(0f, 1f - fleetRating);
        }

        /// <summary>
        /// Plan for a zone. A zone the team holds is never skipped. Skip: <see cref="SKIP_FAILURES"/> failures, the
        /// <see cref="SKIP_LEVEL"/>, or a failed zone the fleet cannot take with gain even with the ally's help. An
        /// important zone failed <see cref="COMBINED_FAILURES"/> times goes with the ally; a retaken zone where hostiles
        /// drop is held from outside. Otherwise take and hold (the allocator turns it into raid-and-leave when the
        /// garrison costs more than the zone is worth).
        /// </summary>
        /// <param name="gainsWithAlly">The own fleet with the available allied main forces takes the zone with gain.</param>
        public static EnemyZonePlan SelectPlan(float level, int failures, int retakes, bool held, bool important,
            bool gainsWithAlly, bool hostileSpawnNear, bool isCenter = false, bool soloAssembles = false)
        {
            // P2b (battles 132426, 145834: the allied AIs attacked the center one after the other, never together): a
            // center the fleet alone cannot take but takes with an ally that can arrive goes with the ally at once,
            // without waiting for failures (each AI counted its own, so the joint plan never came in the same window).
            if (!held && isCenter && soloAssembles && gainsWithAlly)
            {
                return EnemyZonePlan.AllyCombined;
            }

            if (!held && (failures >= SKIP_FAILURES || level >= SKIP_LEVEL || failures > 0 && !gainsWithAlly))
            {
                return EnemyZonePlan.Skip;
            }

            if (failures >= COMBINED_FAILURES && important)
            {
                return EnemyZonePlan.AllyCombined;
            }

            if (retakes > 0 && hostileSpawnNear && level >= HOLD_BACK_LEVEL)
            {
                return EnemyZonePlan.HoldBackAndCounter;
            }

            return EnemyZonePlan.TakeAndHold;
        }
    }
}
