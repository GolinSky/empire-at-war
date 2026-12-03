using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Structures;

namespace EmpireAtWar.Battle.Combat
{
    public static class SiegeDamage
    {
        private const float DREADNOUGHT_MULTIPLIER = 5f;
        private const float BATTLE_CRUISER_MULTIPLIER = 4f;
        private const float CAPITAL_MULTIPLIER = 3f;
        // Torpedo runs on a station's huge hull; platforms and other structures take normal damage.
        private const float BOMBER_STATION_MULTIPLIER = 10f;

        public static float GetMultiplier(ShipClass attackerClass, StructureKind? targetKind)
        {
            if (!IsEligibleTarget(targetKind)) return 1f;
            return attackerClass switch
            {
                ShipClass.Dreadnought => DREADNOUGHT_MULTIPLIER,
                ShipClass.BattleCruiser => BATTLE_CRUISER_MULTIPLIER,
                ShipClass.Capital => CAPITAL_MULTIPLIER,
                ShipClass.Bomber when targetKind != StructureKind.DefendPlatform => BOMBER_STATION_MULTIPLIER,
                _ => 1f
            };
        }

        /// <summary>True for attacker classes that get any siege bonus, so callers can skip the structure lookup.</summary>
        public static bool HasSiegeBonus(ShipClass attackerClass) =>
            attackerClass is ShipClass.Capital or ShipClass.BattleCruiser or ShipClass.Dreadnought or ShipClass.Bomber;

        public static bool IsEligibleTarget(StructureKind? kind) =>
            kind is StructureKind.SpaceStation or StructureKind.SecondStation or StructureKind.DefendPlatform;
    }
}
