using EmpireAtWar.Battle.Combat;

namespace EmpireAtWar.Game.Content
{
    /// <summary>
    /// Damage types that tests name in code; the game reads them from data. How a damage type behaves is never decided here: its damage matrix row holds
    /// the multipliers and flags.
    /// </summary>
    public static class KnownDamageTypes
    {
        public const DamageType COMPOSITE_BEAM = (DamageType)12;
        /// <summary>Precision ability damage: strikes the hull directly.</summary>
        public const DamageType PRECISION_STRIKE = (DamageType)16;
    }
}
