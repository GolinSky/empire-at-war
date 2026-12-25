using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using UnityEditor;

namespace EmpireAtWar.Editor
{
    [CustomPropertyDrawer(typeof(WeaponType))]
    public sealed class WeaponTypeDrawer : CatalogIdDrawer
    {
        private const string SUPER_WEAPONS_PATH = "Assets/Settings/Data/Models/SuperWeapons/SuperWeaponData.asset";

        protected override bool DeclaresId(SerializedProperty property) =>
            property.serializedObject.targetObject is WeaponsData or SuperWeaponData;

        // Super weapons keep their profiles in their own asset and have no weapon row.
        protected override IEnumerable<(int Id, string Key)> ReadCatalog()
        {
            SuperWeaponData superWeapons = AssetDatabase.LoadAssetAtPath<SuperWeaponData>(SUPER_WEAPONS_PATH);
            return EditorWeaponCatalog.LoadWeapons().Weapons
                .Select(weapon => ((int)weapon.WeaponType, weapon.Key))
                .Concat(EditorSuperWeaponCatalog.Load().SuperWeapons.Select(superWeapon =>
                    ((int)superWeapons.GetProfile(superWeapon.SuperWeaponType).Weapon.WeaponType, $"Super weapon {superWeapon.Key}")));
        }
    }
}
