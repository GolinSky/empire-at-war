using EmpireAtWar.Components.AttackComponent;
using EmpireAtWar.Entities.Units;

namespace EmpireAtWar.Components.Weapon
{
    /// <summary>
    /// Bomber squadron torpedoes hit capital-sized ships harder. Ship torpedoes (<see cref="WeaponFamily.Torpedo"/>) and
    /// torpedoes of fighters or heroes keep their normal damage.
    /// </summary>
    public static class BomberTorpedoDamage
    {
        private const float CAPITAL_MULTIPLIER = 2f;
        private const float BATTLE_CRUISER_MULTIPLIER = 3f;
        private const float DREADNOUGHT_MULTIPLIER = 4f;

        public static float GetMultiplier(ShipClass attackerClass, WeaponFamily family, ShipClass targetClass)
        {
            if (attackerClass != ShipClass.Bomber || family != WeaponFamily.FighterTorpedo) return 1f;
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
