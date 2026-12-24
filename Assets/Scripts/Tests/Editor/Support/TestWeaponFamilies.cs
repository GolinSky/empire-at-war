using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Editor;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>
    /// Weapon family ids that tests name. Constants, so that test case attributes can use them.
    /// </summary>
    public static class TestWeaponFamilies
    {
        public const WeaponFamily LASER = (WeaponFamily)0;
        public const WeaponFamily TURBOLASER = (WeaponFamily)1;
        public const WeaponFamily ION = (WeaponFamily)2;
        public const WeaponFamily MASS_DRIVER = (WeaponFamily)3;
        public const WeaponFamily MISSILE = (WeaponFamily)4;
        public const WeaponFamily TORPEDO = (WeaponFamily)5;
        public const WeaponFamily ION_TORPEDO = (WeaponFamily)6;
        public const WeaponFamily POINT_DEFENSE = (WeaponFamily)7;
        public const WeaponFamily BEAM = (WeaponFamily)8;
        public const WeaponFamily FIGHTER_LASER = (WeaponFamily)20;
        public const WeaponFamily FIGHTER_ION = (WeaponFamily)21;
        public const WeaponFamily FIGHTER_MISSILE = (WeaponFamily)22;
        public const WeaponFamily FIGHTER_TORPEDO = (WeaponFamily)23;
        public const WeaponFamily INTERCEPTOR_LASER = (WeaponFamily)24;
        public const WeaponFamily HERO_LASER = (WeaponFamily)25;

        /// <summary>The rules the shipped data gives the family.</summary>
        public static WeaponTraits GetTraits(WeaponFamily family) =>
            EditorWeaponCatalog.LoadWeapons().GetFamily(family).Traits;
    }
}
