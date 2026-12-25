using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Economy;
using UnityEditor;

namespace EmpireAtWar.Editor
{
    /// <summary>Every research definition asset, for editor code and tests.</summary>
    public static class EditorResearchCatalog
    {
        public static IEnumerable<ResearchDefinition> LoadAll() => AssetDatabase.FindAssets("t:" + nameof(ResearchDefinition))
            .Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<ResearchDefinition>)
            .OrderBy(research => research.ResearchType);
    }
}
