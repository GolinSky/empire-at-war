using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Map;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Editor
{
    [CustomPropertyDrawer(typeof(PlanetType))]
    public sealed class PlanetTypeDrawer : CatalogIdDrawer
    {
        private const string CATALOG_PATH = "Assets/Settings/Data/Models/Map/PlanetCatalog.asset";

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            // A planet definition declares its own id, so a new one needs a number that no catalog row has yet.
            if (property.serializedObject.targetObject is PlanetDefinition)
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
            AssetDatabase.LoadAssetAtPath<PlanetCatalog>(CATALOG_PATH).Planets
                .Select(planet => ((int)planet.PlanetType, planet.Key));
    }
}
