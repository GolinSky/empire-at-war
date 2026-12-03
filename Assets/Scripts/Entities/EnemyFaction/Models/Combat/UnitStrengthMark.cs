using System;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Entities.EnemyFaction.Models.Combat
{
    /// <summary>
    /// G9 (D1, 2026-11-30): one cheap number per unit type for fleet-against-fleet weighing; cached per type. It
    /// advises (low weight) and never vetoes. Offense adds a speed factor, defense does not.
    /// <c>defense = sqrt((hull + shields + regen × FIGHT_SECONDS) × (dps + frontDps) / 2)</c>; front-arc damage is not in
    /// the profile, so <c>frontDps = dps</c>. Live strength scales by <c>sqrt(durability share × hardpoint share)</c>:
    /// a plain product with the shield share rated a ship with stripped shields at zero.
    /// </summary>
    public readonly struct UnitStrengthMark
    {
        public const float FIGHT_SECONDS = 60f;
        /// <summary>Speed rated 1 by the offense speed factor (a mid-fleet cruise speed).</summary>
        public const float REFERENCE_SPEED = 35f;
        public const float SPEED_EXPONENT = 0.25f;
        public const float MIN_SPEED_FACTOR = 0.8f;
        public const float MAX_SPEED_FACTOR = 1.25f;

        private static readonly ShipClass[] _warshipClasses =
            { ShipClass.Corvette, ShipClass.Frigate, ShipClass.Cruiser, ShipClass.HeavyCruiser, ShipClass.Capital,
              ShipClass.BattleCruiser, ShipClass.Dreadnought };

        public float Offense { get; }
        public float Defense { get; }
        /// <summary>Full hull plus full shields.</summary>
        public float MaxDurability { get; }

        public UnitStrengthMark(float offense, float defense, float maxDurability)
        {
            Offense = offense;
            Defense = defense;
            MaxDurability = maxDurability;
        }

        public static UnitStrengthMark From(UnitCombatProfile profile)
        {
            float durability = profile.Hull + profile.Shields;
            float dps = 0f;
            foreach (ShipClass target in _warshipClasses) dps += profile.HullDps(target) + profile.PiercingDps(target);
            dps /= _warshipClasses.Length;
            float frontDps = dps;
            float defense = (float)Math.Sqrt((durability + profile.ShieldRegen * FIGHT_SECONDS) * (dps + frontDps) * 0.5f);
            return new UnitStrengthMark(defense * SpeedFactor(profile.Speed), defense, durability);
        }

        public static float SpeedFactor(float speed) => speed <= 0f ? 1f :
            Math.Min(MAX_SPEED_FACTOR, Math.Max(MIN_SPEED_FACTOR,
                (float)Math.Pow(speed / REFERENCE_SPEED, SPEED_EXPONENT)));

        /// <summary>Live share of the mark: <c>sqrt(durability share × hardpoint share)</c>, both clamped to [0, 1].</summary>
        public float LiveShare(float hull, float shields, float hardpointShare)
        {
            float durability = MaxDurability <= 0f ? 0f : Clamp01((hull + shields) / MaxDurability);
            return (float)Math.Sqrt(durability * Clamp01(hardpointShare));
        }

        private static float Clamp01(float value) => Math.Min(1f, Math.Max(0f, value));
    }
}
