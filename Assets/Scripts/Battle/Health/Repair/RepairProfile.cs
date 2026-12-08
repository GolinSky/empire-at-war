using UnityEngine;

namespace EmpireAtWar.Battle.Health
{
    /// <summary>Repair capability of one carrier type; a unit data asset references it to enable repairing.</summary>
    [CreateAssetMenu(fileName = nameof(RepairProfile), menuName = "Data/Repair Profile")]
    public sealed class RepairProfile : ScriptableObject
    {
        [field: SerializeField, Min(1f), Tooltip("Flat (top-down) world units from the repairer to the target center; height is ignored.")]
        public float Radius { get; private set; } = 400f;

        [field: SerializeField, Min(0.1f), Tooltip("Seconds between repair ticks.")]
        public float Interval { get; private set; } = 1f;

        [field: SerializeField, Range(0.01f, 100f), Tooltip("Percent of maximum hull and of each live hardpoint restored per tick.")]
        public float PercentPerTick { get; private set; } = 0.5f;

        [field: SerializeField, Min(1)]
        public int MaxTargets { get; private set; } = 10;

        [field: SerializeField, Min(1), Tooltip("Repairers that may work on one target at the same time.")]
        public int MaxHealersPerTarget { get; private set; } = 2;

        [field: SerializeField, Min(0f), Tooltip("Seconds a target must go without losing hull or shields before this repairer works on it.")]
        public float PauseAfterHit { get; private set; } = 5f;

        [field: SerializeField, Min(1f), Tooltip("Max hull past which repair slows, so percent repair does not scale with station-sized hulls.")]
        public float HullSoftCap { get; private set; } = 500000f;

        [field: SerializeField, Range(0f, 1f), Tooltip("Share of the max hull above the soft cap that counts toward each repair tick.")]
        public float AboveSoftCapShare { get; private set; } = 0.25f;

        public float FractionPerTick => PercentPerTick / 100f;

        /// <summary>
        /// Fraction of a target's max hull restored per tick: full <see cref="FractionPerTick"/> up to the soft cap,
        /// and only <see cref="AboveSoftCapShare"/> of the hull past it counts.
        /// </summary>
        public float GetFractionPerTick(float maxHull)
        {
            if (maxHull <= HullSoftCap)
            {
                return FractionPerTick;
            }

            float countedHull = HullSoftCap + (maxHull - HullSoftCap) * AboveSoftCapShare;
            return FractionPerTick * countedHull / maxHull;
        }
    }
}
