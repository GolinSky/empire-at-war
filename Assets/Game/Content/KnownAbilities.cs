using EmpireAtWar.Battle.Abilities;

namespace EmpireAtWar.Game.Content
{
    /// <summary>
    /// The ability ids that old-save rules name in code.
    /// Belongs to this game only: other code reads the catalog, and a new ability needs no entry here.
    /// </summary>
    public static class KnownAbilities
    {
        public const ShipAbilityId BOOST_SHIELD_POWER = (ShipAbilityId)3;
        public const ShipAbilityId BOOST_ENGINE_POWER = (ShipAbilityId)4;
        public const ShipAbilityId BOOST_WEAPON_POWER = (ShipAbilityId)5;
        public const ShipAbilityId ASSAULT = (ShipAbilityId)6;
        public const ShipAbilityId CONCENTRATE_FIRE = (ShipAbilityId)7;
        public const ShipAbilityId FULL_SALVO = (ShipAbilityId)19;
        public const ShipAbilityId TRACTOR_BEAM = (ShipAbilityId)22;
        public const ShipAbilityId POWER_TO_MAIN_BATTERIES = (ShipAbilityId)24;
        public const ShipAbilityId EXECUTOR_LASER_BEAM = (ShipAbilityId)33;
        public const ShipAbilityId IMPERIAL_VENATOR_INTENSIFY_FIREPOWER = (ShipAbilityId)35;
        public const ShipAbilityId DAUNTLESS_SENSOR_JAMMING = (ShipAbilityId)39;
        public const ShipAbilityId INTERDICT = (ShipAbilityId)57;
        public const ShipAbilityId XYSTON_SUPERLASER = (ShipAbilityId)58;
    }
}
