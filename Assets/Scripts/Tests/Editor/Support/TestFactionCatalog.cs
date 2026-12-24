using EmpireAtWar.Battle.Economy;
using UnityEditor;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>The shipped faction catalog, for screens that list factions.</summary>
    public static class TestFactionCatalog
    {
        private const string CATALOG_PATH = "Assets/Settings/Data/Factions/Shared/FactionCatalog.asset";

        public static FactionCatalog Load() => AssetDatabase.LoadAssetAtPath<FactionCatalog>(CATALOG_PATH);
    }
}
