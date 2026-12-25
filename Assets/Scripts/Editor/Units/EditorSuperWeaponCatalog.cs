using EmpireAtWar.Battle.Abilities;
using UnityEditor;

namespace EmpireAtWar.Editor
{
    /// <summary>The super weapon table, for editor code and tests.</summary>
    public static class EditorSuperWeaponCatalog
    {
        private const string CATALOG_PATH = "Assets/Settings/Data/Factions/Shared/SuperWeaponCatalog.asset";

        public static SuperWeaponCatalog Load() => AssetDatabase.LoadAssetAtPath<SuperWeaponCatalog>(CATALOG_PATH);
    }
}
