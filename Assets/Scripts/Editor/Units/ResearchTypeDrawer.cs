using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Economy;
using UnityEditor;

namespace EmpireAtWar.Editor
{
    [CustomPropertyDrawer(typeof(ResearchType))]
    public sealed class ResearchTypeDrawer : CatalogIdDrawer
    {
        protected override bool DeclaresId(SerializedProperty property) =>
            property.serializedObject.targetObject is ResearchDefinition;

        protected override IEnumerable<(int Id, string Key)> ReadCatalog() => EditorResearchCatalog.LoadAll()
            .Select(research => ((int)research.ResearchType, research.Key));
    }
}
