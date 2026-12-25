using System;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Editor.ContentCreation
{
    /// <summary>
    /// Writes new assets and table rows. Tables are only marked dirty: the command that owns the whole operation saves.
    /// </summary>
    internal static class ContentAssetWriter
    {
        public static T Create<T>(string path, Action<SerializedObject> fill) where T : ScriptableObject
        {
            T asset = ScriptableObject.CreateInstance<T>();
            using (SerializedObject serialized = new SerializedObject(asset))
            {
                fill(serialized);
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }

            CreateFolder(path.Substring(0, path.LastIndexOf('/')));
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        /// <summary>Adds one row. Unity fills it with a copy of the last row, so <paramref name="fill"/> sets every field.</summary>
        public static void AppendRow(Object table, string arrayField, Action<SerializedProperty> fill)
        {
            using SerializedObject serialized = new SerializedObject(table);
            SerializedProperty rows = serialized.FindProperty(arrayField);
            rows.arraySize++;
            fill(rows.GetArrayElementAtIndex(rows.arraySize - 1));
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(table);
        }

        /// <summary>Creating an asset replaces a file at its path, so every path is checked before the first write.</summary>
        public static string GetFreePath(string folder, string assetName)
        {
            string path = $"{folder}/{assetName}.asset";
            if (AssetDatabase.AssetPathExists(path))
            {
                throw new ContentCreationException($"{path} already exists. Choose another name.");
            }

            return path;
        }

        private static void CreateFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder))
            {
                return;
            }

            int separator = folder.LastIndexOf('/');
            string parent = folder.Substring(0, separator);
            CreateFolder(parent);
            AssetDatabase.CreateFolder(parent, folder.Substring(separator + 1));
        }
    }
}
