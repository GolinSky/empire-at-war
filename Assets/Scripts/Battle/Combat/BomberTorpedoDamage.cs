using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Combat
{
    /// <summary>
    /// Bomber squadron torpedoes (<see cref="WeaponTraits.BomberTorpedo"/>) hit capital-sized ships harder. Ship
    /// torpedoes and torpedoes of fighters or heroes keep their normal damage.
    /// </summary>
    public static class BomberTorpedoDamage
    {
        private const float CAPITAL_MULTIPLIER = 2f;
        private const float BATTLE_CRUISER_MULTIPLIER = 3f;
        private const float DREADNOUGHT_MULTIPLIER = 4f;

        public static float GetMultiplier(ShipClass attackerClass, WeaponTraits traits, ShipClass targetClass)
        {
            if (attackerClass != ShipClass.Bomber || (traits & WeaponTraits.BomberTorpedo) == 0) return 1f;
            return targetClass switch
            {
                ShipClass.Capital => CAPITAL_MULTIPLIER,
                ShipClass.BattleCruiser => BATTLE_CRUISER_MULTIPLIER,
                ShipClass.Dreadnought => DREADNOUGHT_MULTIPLIER,
                _ => 1f
            };
        }
    }
}
