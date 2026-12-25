using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Abilities;
using UnityEditor;

namespace EmpireAtWar.Editor
{
    [CustomPropertyDrawer(typeof(ShipAbilityId))]
    public sealed class ShipAbilityIdDrawer : CatalogIdDrawer
    {
        private const string NO_ABILITY = "None";

        // A row of the catalog declares its number; every other field picks one.
        protected override bool DeclaresId(SerializedProperty property) =>
            property.serializedObject.targetObject is ShipAbilityCatalog;

        protected override IEnumerable<(int Id, string Key)> ReadCatalog() => EditorAbilityCatalog.Load().Abilities
            .Select(row => ((int)row.Id, row.Definition.Key)).Prepend((0, NO_ABILITY));
    }
}
