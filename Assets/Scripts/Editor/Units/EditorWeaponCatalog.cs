using System;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using UnityEditor;

namespace EmpireAtWar.Editor
{
    /// <summary>
    /// The weapon and damage tables, for editor code and tool scripts that name a weapon, family or damage type by key.
    /// </summary>
    public static class EditorWeaponCatalog
    {
        private const string WEAPONS_PATH = "Assets/Settings/Data/Models/Weapon/WeaponsData.asset";
        private const string DAMAGE_MATRIX_PATH = "Assets/Settings/Data/Models/Weapon/DamageMatrixData.asset";

        public static WeaponsData LoadWeapons() => AssetDatabase.LoadAssetAtPath<WeaponsData>(WEAPONS_PATH);

        public static DamageMatrixData LoadDamageMatrix() =>
            AssetDatabase.LoadAssetAtPath<DamageMatrixData>(DAMAGE_MATRIX_PATH);

        public static string GetKey(WeaponType weapon) => LoadWeapons().GetDefinition(weapon).Key;

        public static WeaponType Weapon(string key) =>
            LoadWeapons().Weapons.FirstOrDefault(weapon => weapon.Key == key)?.WeaponType
            ?? throw new ArgumentException($"No weapon has the key '{key}'.", nameof(key));

        public static WeaponFamily Family(string key) =>
            LoadWeapons().Families.FirstOrDefault(family => family.Key == key)?.Family
            ?? throw new ArgumentException($"No weapon family has the key '{key}'.", nameof(key));

        public static DamageType Damage(string key) =>
            LoadDamageMatrix().DamageTypes.FirstOrDefault(damageType => damageType.Key == key)?.DamageType
            ?? throw new ArgumentException($"No damage type has the key '{key}'.", nameof(key));
    }
}
