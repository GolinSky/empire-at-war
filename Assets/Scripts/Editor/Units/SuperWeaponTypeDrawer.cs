using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Abilities;
using UnityEditor;

namespace EmpireAtWar.Editor
{
    [CustomPropertyDrawer(typeof(SuperWeaponType))]
    public sealed class SuperWeaponTypeDrawer : CatalogIdDrawer
    {
        private const string DECLARING_FIELD = "superWeaponType";

        // A purchase row picks a super weapon; only a super weapon row declares one.
        protected override bool DeclaresId(SerializedProperty property) =>
            property.serializedObject.targetObject is SuperWeaponCatalog && property.name == DECLARING_FIELD;

        protected override IEnumerable<(int Id, string Key)> ReadCatalog() => EditorSuperWeaponCatalog.Load().SuperWeapons
            .Select(superWeapon => ((int)superWeapon.SuperWeaponType, superWeapon.Key));
    }
}
