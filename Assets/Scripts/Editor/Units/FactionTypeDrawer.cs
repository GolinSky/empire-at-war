using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Players;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Editor
{
    [CustomPropertyDrawer(typeof(FactionType))]
    public sealed class FactionTypeDrawer : CatalogIdDrawer
    {
        private const string CATALOG_PATH = "Assets/Settings/Data/Factions/Shared/FactionCatalog.asset";

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            // A faction definition declares its own id, so a new one needs a number that no catalog row has yet.
            if (property.serializedObject.targetObject is FactionDefinition)
            {
                EditorGUI.BeginChangeCheck();
                using EditorGUI.PropertyScope scope = new EditorGUI.PropertyScope(position, label, property);
                int id = EditorGUI.DelayedIntField(position, scope.content, property.intValue);
                if (EditorGUI.EndChangeCheck())
                {
                    property.intValue = id;
                }

                return;
            }

            base.OnGUI(position, property, label);
        }

        protected override IEnumerable<(int Id, string Key)> ReadCatalog() =>
            AssetDatabase.LoadAssetAtPath<FactionCatalog>(CATALOG_PATH).Factions
                .Select(faction => ((int)faction.FactionType, faction.Key));
    }
}
