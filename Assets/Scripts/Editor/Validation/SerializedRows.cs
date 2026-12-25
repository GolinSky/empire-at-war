using System.Collections.Generic;
using UnityEditor;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Editor.Validation
{
    /// <summary>
    /// Reads rows that the data asset keeps private. Its own lookups throw on the first broken row and keep a cache, so
    /// they cannot list what is wrong.
    /// </summary>
    internal static class SerializedRows
    {
        private const string DICTIONARY_ROWS = ".keyValue";
        private const string DICTIONARY_KEY = "key";

        public static int Count(Object asset, string arrayField)
        {
            using SerializedObject serialized = new SerializedObject(asset);
            return serialized.FindProperty(arrayField).arraySize;
        }

        public static int CountDictionary(Object asset, string dictionaryField) =>
            Count(asset, dictionaryField + DICTIONARY_ROWS);

        /// <summary>Enum keys of a serialized dictionary as numbers.</summary>
        public static HashSet<int> DictionaryKeys(Object asset, string dictionaryField)
        {
            using SerializedObject serialized = new SerializedObject(asset);
            SerializedProperty rows = serialized.FindProperty(dictionaryField + DICTIONARY_ROWS);
            HashSet<int> keys = new HashSet<int>();
            for (int index = 0; index < rows.arraySize; index++)
            {
                keys.Add(rows.GetArrayElementAtIndex(index).FindPropertyRelative(DICTIONARY_KEY).intValue);
            }

            return keys;
        }

        /// <summary>One entry per array element, null for an empty reference.</summary>
        /// <param name="childField">Reference inside the element; empty when the element is the reference.</param>
        public static List<T> References<T>(Object asset, string arrayField, string childField = "") where T : Object
        {
            using SerializedObject serialized = new SerializedObject(asset);
            SerializedProperty rows = serialized.FindProperty(arrayField);
            List<T> references = new List<T>();
            for (int index = 0; index < rows.arraySize; index++)
            {
                SerializedProperty row = rows.GetArrayElementAtIndex(index);
                SerializedProperty reference = childField.Length == 0 ? row : row.FindPropertyRelative(childField);
                references.Add((T)reference.objectReferenceValue);
            }

            return references;
        }

        public static T Reference<T>(Object asset, string field) where T : Object
        {
            using SerializedObject serialized = new SerializedObject(asset);
            return (T)serialized.FindProperty(field).objectReferenceValue;
        }
    }
}
