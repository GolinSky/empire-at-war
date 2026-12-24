using EmpireAtWar.Battle.Entities;
using UnityEditor;

namespace EmpireAtWar.Editor
{
    /// <summary>The unit catalog asset, for editor code that needs a unit's key or walks every unit.</summary>
    public static class EditorUnitCatalog
    {
        private const string PATH = "Assets/Settings/Data/Units/UnitCatalog.asset";

        public static UnitCatalog Load() => AssetDatabase.LoadAssetAtPath<UnitCatalog>(PATH);
    }
}
