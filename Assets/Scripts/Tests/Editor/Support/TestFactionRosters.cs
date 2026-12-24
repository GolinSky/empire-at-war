using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using UnityEditor;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>Writes a test's own units into a faction definition it created or copied, never into a shipped asset.</summary>
    public static class TestFactionRosters
    {
        private const string UNIT_CATALOG_PATH = "Assets/Settings/Data/Units/UnitCatalog.asset";

        /// <summary>Roster rows with empty purchase data. Call it before anything reads <see cref="FactionDefinition.Ships"/>.</summary>
        public static void SetShips(FactionDefinition definition, params ShipType[] ships)
        {
            UnitCatalog units = LoadUnits();
            var serialized = new SerializedObject(definition);
            SerializedProperty rows = serialized.FindProperty("shipRoster");
            rows.arraySize = ships.Length;
            for (int i = 0; i < ships.Length; i++)
            {
                rows.GetArrayElementAtIndex(i).FindPropertyRelative("unit").objectReferenceValue = units.GetShip(ships[i]);
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void SetDockShips(FactionDefinition definition, params ShipType[] ships)
        {
            UnitCatalog units = LoadUnits();
            var serialized = new SerializedObject(definition);
            SerializedProperty dockShips = serialized.FindProperty("merchantShips");
            dockShips.arraySize = ships.Length;
            for (int i = 0; i < ships.Length; i++)
            {
                dockShips.GetArrayElementAtIndex(i).objectReferenceValue = units.GetShip(ships[i]);
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static UnitCatalog LoadUnits() => AssetDatabase.LoadAssetAtPath<UnitCatalog>(UNIT_CATALOG_PATH);
    }
}
