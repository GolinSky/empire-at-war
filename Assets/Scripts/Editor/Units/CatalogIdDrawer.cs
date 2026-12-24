using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Editor
{
    /// <summary>
    /// Shows a stored id number (unit, faction, planet, weapon) as a list of catalog keys. The number changes only when the user picks a
    /// row: drawing never writes, and a number the catalog does not know stays visible.
    /// </summary>
    public abstract class CatalogIdDrawer : PropertyDrawer
    {
        private const string MIXED_VALUES = "—";

        protected abstract IEnumerable<(int Id, string Key)> ReadCatalog();

        /// <summary>
        /// The field where a definition declares its own id: a plain number, because a new row needs one that no
        /// catalog row has yet.
        /// </summary>
        protected virtual bool DeclaresId(SerializedProperty property) => false;

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            if (DeclaresId(property))
            {
                DrawNumber(position, property, label);
                return;
            }

            using (EditorGUI.PropertyScope scope = new EditorGUI.PropertyScope(position, label, property))
            {
                Rect button = EditorGUI.PrefixLabel(position, scope.content);
                string current = property.hasMultipleDifferentValues ? MIXED_VALUES : GetText(property.intValue);
                if (EditorGUI.DropdownButton(button, new GUIContent(current), FocusType.Keyboard))
                {
                    ShowRows(button, property);
                }
            }
        }

        private static void DrawNumber(Rect position, SerializedProperty property, GUIContent label)
        {
            EditorGUI.BeginChangeCheck();
            using EditorGUI.PropertyScope scope = new EditorGUI.PropertyScope(position, label, property);
            int id = EditorGUI.DelayedIntField(position, scope.content, property.intValue);
            if (EditorGUI.EndChangeCheck())
            {
                property.intValue = id;
            }
        }

        private string GetText(int id)
        {
            foreach ((int Id, string Key) row in ReadCatalog())
            {
                if (row.Id == id)
                {
                    return row.Key;
                }
            }

            return $"Unknown id {id}";
        }

        private void ShowRows(Rect button, SerializedProperty property)
        {
            // The menu answers after this draw, when the caller may have moved its property to another field.
            SerializedProperty target = property.Copy();
            GenericMenu menu = new GenericMenu();
            foreach ((int Id, string Key) row in ReadCatalog())
            {
                bool isCurrent = !property.hasMultipleDifferentValues && property.intValue == row.Id;
                menu.AddItem(new GUIContent(row.Key), isCurrent, () => Pick(target, row.Id));
            }

            menu.DropDown(button);
        }

        private static void Pick(SerializedProperty property, int id)
        {
            property.serializedObject.Update();
            property.intValue = id;
            property.serializedObject.ApplyModifiedProperties();
        }
    }
}
