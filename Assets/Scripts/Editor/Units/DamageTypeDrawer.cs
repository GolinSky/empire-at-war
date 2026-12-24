using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using UnityEditor;

namespace EmpireAtWar.Editor
{
    [CustomPropertyDrawer(typeof(DamageType))]
    public sealed class DamageTypeDrawer : CatalogIdDrawer
    {
        private const string DAMAGE_TYPE_ROWS = "damageTypes.";

        // A faction scale row picks a damage type; only a damage type row declares one.
        protected override bool DeclaresId(SerializedProperty property) =>
            property.serializedObject.targetObject is DamageMatrixData &&
            property.propertyPath.StartsWith(DAMAGE_TYPE_ROWS);

        protected override IEnumerable<(int Id, string Key)> ReadCatalog() =>
            EditorWeaponCatalog.LoadDamageMatrix().DamageTypes
                .Select(damageType => ((int)damageType.DamageType, damageType.Key));
    }
}
