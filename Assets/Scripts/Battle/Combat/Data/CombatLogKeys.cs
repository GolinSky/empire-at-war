using System.Collections.Generic;
using System.Globalization;

namespace EmpireAtWar.Battle.Combat
{
    /// <summary>
    /// Text ids of weapons, weapon families and damage types for telemetry and error messages, which have no weapon
    /// data. Filled when a battle registers its data; code that holds the row reads its key instead. An id without a
    /// row reads as its plain number, because a log row must never stop a battle.
    /// </summary>
    public static class CombatLogKeys
    {
        private static readonly Dictionary<WeaponType, string> _weapons = new Dictionary<WeaponType, string>();
        private static readonly Dictionary<WeaponFamily, string> _families = new Dictionary<WeaponFamily, string>();
        private static readonly Dictionary<DamageType, string> _damageTypes = new Dictionary<DamageType, string>();

        public static void Register(WeaponsData weapons, DamageMatrixData matrix)
        {
            foreach (WeaponDefinition weapon in weapons.Weapons)
            {
                _weapons[weapon.WeaponType] = weapon.Key;
            }

            foreach (WeaponFamilyRule family in weapons.Families)
            {
                _families[family.Family] = family.Key;
            }

            foreach (DamageTypeProfile damageType in matrix.DamageTypes)
            {
                _damageTypes[damageType.DamageType] = damageType.Key;
            }
        }

        public static string Get(WeaponType weapon) =>
            _weapons.TryGetValue(weapon, out string key) ? key : ((int)weapon).ToString(CultureInfo.InvariantCulture);

        public static string Get(WeaponFamily family) =>
            _families.TryGetValue(family, out string key) ? key : ((int)family).ToString(CultureInfo.InvariantCulture);

        public static string Get(DamageType damageType) =>
            _damageTypes.TryGetValue(damageType, out string key)
                ? key
                : ((int)damageType).ToString(CultureInfo.InvariantCulture);
    }
}
