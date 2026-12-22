using System;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Structures;

namespace EmpireAtWar.Battle.Combat
{
    /// <summary>
    /// Compares forces by how long each needs to destroy the other. Only ratios leave this class,
    /// so the absolute scale of hull, shields and damage does not matter.
    /// </summary>
    public static class CombatMatchup
    {
        /// <summary>Kill time used when a force cannot hurt a class at all.</summary>
        public const float MAX_TIME = 1e6f;

        /// <summary>A unit inside the area always counts; one outside needs a speed that covers the gap in time.</summary>
        public static bool CanReach(float distance, float areaRadius, float speed, float seconds) =>
            distance <= areaRadius || speed > 0f && distance - areaRadius <= speed * seconds;
        public const float MIN_ADVANTAGE = 0.01f;
        public const float MAX_ADVANTAGE = 100f;

        public static float TimeToDestroyTarget(ForceComposition attacker, ShipClass target, float hull,
            float shields, StructureKind? kind, float shieldRegen = 0f)
        {
            (float hullDps, float shieldDps, float piercingDps) = attacker.DamageRates(target, kind);
            return TimeToDestroyClass(hull, shields, hullDps, shieldDps, piercingDps, shieldRegen);
        }

        /// <summary>
        /// Seconds <paramref name="attacker"/> needs to destroy <paramref name="defender"/> when it focuses one class
        /// at a time with all weapons that can hurt it. Classes it cannot hurt stretch the time by their share of the
        /// defender's hull and shields instead of making the defender unbeatable.
        /// </summary>
        public static float TimeToDestroy(ForceComposition attacker, ForceComposition defender)
        {
            float killableTime = 0f;
            float killableDurability = 0f;
            float totalDurability = 0f;
            foreach (ShipClass target in ForceComposition.Classes)
            {
                // Stations take full hull damage, the other structures of their class the building scale: two targets.
                bool isStructure = target == ShipClass.Structure;
                float stationHull = isStructure ? defender.StationHull : 0f;
                float stationShields = isStructure ? defender.StationShields : 0f;
                AddKillTime(target, defender.Hull(target) - stationHull, defender.Shields(target) - stationShields,
                    attacker.HullDps(target), attacker.PiercingDps(target));
                AddKillTime(target, stationHull, stationShields, attacker.StationHullDps, attacker.StationPiercingDps);
            }

            if (killableDurability <= 0f)
            {
                return totalDurability > 0f ? MAX_TIME : 0f;
            }

            return Math.Min(MAX_TIME, killableTime * totalDurability / killableDurability);

            void AddKillTime(ShipClass target, float hull, float shields, float hullDps, float piercingDps)
            {
                if (hull <= 0f)
                {
                    return;
                }

                totalDurability += hull + shields;
                float time = TimeToDestroyClass(
                    hull,
                    shields,
                    hullDps,
                    attacker.ShieldDps(target),
                    piercingDps,
                    defender.ShieldRegenPerUnit(target),
                    defender.HullRepairPerUnit(target));
                if (time >= MAX_TIME)
                {
                    return;
                }

                killableTime += time;
                killableDurability += hull + shields;
            }
        }

        /// <summary>
        /// How much stronger <paramref name="own"/> is than <paramref name="hostile"/>: 1 is an even fight,
        /// 2 is roughly twice the equivalent force. Clamped to [<see cref="MIN_ADVANTAGE"/>, <see cref="MAX_ADVANTAGE"/>].
        /// </summary>
        public static float Advantage(ForceComposition own, ForceComposition hostile)
        {
            if (hostile.IsEmpty)
            {
                return MAX_ADVANTAGE;
            }

            if (own.IsEmpty)
            {
                return MIN_ADVANTAGE;
            }

            float ownSurvival = TimeToDestroy(hostile, own);
            float hostileSurvival = TimeToDestroy(own, hostile);
            // Kill times scale with the square of force size (Lanchester), so the root reads as a force ratio.
            float advantage = (float)Math.Sqrt(ownSurvival / Math.Max(hostileSurvival, float.Epsilon));
            return Math.Min(MAX_ADVANTAGE, Math.Max(MIN_ADVANTAGE, advantage));
        }

        /// <summary>
        /// Shares of each side lost when a fight at <paramref name="advantage"/> is fought to the end (Lanchester square
        /// law): the stronger side keeps √(1 − 1/advantage²) of its force and the weaker side is destroyed.
        /// </summary>
        public static (float Own, float Hostile) PredictLossShares(float advantage)
        {
            if (advantage >= 1f)
                return (1f - (float)Math.Sqrt(1f - 1f / (advantage * advantage)), 1f);
            return (1f, 1f - (float)Math.Sqrt(1f - advantage * advantage));
        }

        /// <summary>
        /// Value an attack is expected to gain (W67): the hostile value it destroys plus the objective it takes, minus
        /// the own value it loses, from <see cref="PredictLossShares"/>. The objective counts only when the attack wins
        /// (advantage ≥ 1); a lost attack takes nothing. Positive = worth attacking.
        /// </summary>
        /// <param name="advantage">Own over hostile strength at the target (<see cref="Advantage"/>, times a trade correction).</param>
        /// <param name="ownValue">Price of the own units that fight there.</param>
        /// <param name="hostileValue">Price of the hostile units (and structures) that defend there.</param>
        /// <param name="objectiveValue">What taking the target is worth, in credits.</param>
        public static float ExpectedGain(float advantage, float ownValue, float hostileValue, float objectiveValue)
        {
            (float ownLoss, float hostileLoss) = PredictLossShares(advantage);
            return hostileLoss * hostileValue + (advantage >= 1f ? objectiveValue : 0f) - ownLoss * ownValue;
        }

        /// <summary>
        /// Shields absorb shield-blocked weapons while piercing weapons already strip the hull;
        /// once shields fall, every weapon hits the hull. Focus fire meets one unit's shield regeneration and hull
        /// repair at a time: <paramref name="shieldRegen"/> and <paramref name="hullRepair"/> are per unit and second.
        /// Shield damage at or below the regeneration never breaks the shields, so only piercing damage counts.
        /// </summary>
        public static float TimeToDestroyClass(
            float hull,
            float shields,
            float hullDps,
            float shieldDps,
            float piercingDps,
            float shieldRegen = 0f,
            float hullRepair = 0f)
        {
            float netPiercing = piercingDps - hullRepair;
            float netShieldDps = shieldDps - shieldRegen;
            float fullHullDps = hullDps + piercingDps - hullRepair;
            if (shields <= 0f || netShieldDps <= 0f)
            {
                float dps = shields > 0f ? netPiercing : fullHullDps;
                return dps > 0f ? Math.Min(MAX_TIME, hull / dps) : MAX_TIME;
            }

            float shieldTime = shields / netShieldDps;
            if (netPiercing * shieldTime >= hull)
            {
                return hull / netPiercing;
            }

            if (fullHullDps <= 0f)
            {
                return MAX_TIME;
            }

            float remainingHull = hull - Math.Max(0f, netPiercing) * shieldTime;
            return Math.Min(MAX_TIME, shieldTime + remainingHull / fullHullDps);
        }
    }
}
