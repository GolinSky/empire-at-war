using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using UnityEditor;

namespace EmpireAtWar.Editor
{
    [CustomPropertyDrawer(typeof(WeaponFamily))]
    public sealed class WeaponFamilyDrawer : CatalogIdDrawer
    {
        private const string FAMILY_ROWS = "families.";

        // A weapon row picks a family; only a family row declares one.
        protected override bool DeclaresId(SerializedProperty property) =>
            property.serializedObject.targetObject is WeaponsData && property.propertyPath.StartsWith(FAMILY_ROWS);

        protected override IEnumerable<(int Id, string Key)> ReadCatalog() =>
            EditorWeaponCatalog.LoadWeapons().Families.Select(family => ((int)family.Family, family.Key));
    }
}
