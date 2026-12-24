using System;
using UnityEditor;
using UnityEngine;
using EmpireAtWar.Battle.Map;

namespace EmpireAtWar.Editor
{
    public static class MapArchetypeAssetBuilder
    {
        private const string MAP_PATH = "Assets/Settings/Data/Models/Map";
        private const string ARCHETYPE_PATH = MAP_PATH + "/Archetypes";

        [MenuItem("Tools/Map/Build Archetype Assets")]
        public static void Build()
        {
            if (!AssetDatabase.IsValidFolder(ARCHETYPE_PATH))
                AssetDatabase.CreateFolder(MAP_PATH, "Archetypes");
            foreach (MapArchetypeKind kind in Enum.GetValues(typeof(MapArchetypeKind)))
            {
                string path = ARCHETYPE_PATH + "/" + kind + ".asset";
                if (AssetDatabase.LoadAssetAtPath<MapArchetype>(path) != null) continue;
                MapArchetype asset = ScriptableObject.CreateInstance<MapArchetype>();
                AssetDatabase.CreateAsset(asset, path);
                SerializedObject serialized = new SerializedObject(asset);
                serialized.FindProperty("<Kind>k__BackingField").intValue = (int)kind;
                serialized.FindProperty("<DisplayName>k__BackingField").stringValue = GetName(kind);
                serialized.FindProperty("<MaximumPlayers>k__BackingField").intValue = 8;
                serialized.FindProperty("<BoundsMultiplier>k__BackingField").floatValue = 1.15f;
                serialized.FindProperty("<FieldThreshold>k__BackingField").floatValue =
                    kind == MapArchetypeKind.DenseField ? 0.48f : 0.68f;
                serialized.FindProperty("<RidgeThreshold>k__BackingField").floatValue =
                    kind == MapArchetypeKind.DenseField ? 0.86f : 0.98f;
                serialized.FindProperty("<FeatureSizeMultiplier>k__BackingField").floatValue =
                    kind == MapArchetypeKind.DenseField ? 0.7f : 1f;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(asset);
            }
            AssetDatabase.SaveAssets();
        }

        private static string GetName(MapArchetypeKind kind)
        {
            switch (kind)
            {
                case MapArchetypeKind.OpenField: return "Open Field";
                case MapArchetypeKind.AsteroidBelt: return "Asteroid Belt";
                case MapArchetypeKind.TwinPass: return "Twin Pass";
                case MapArchetypeKind.OrbitalRing: return "Orbital Ring";
                case MapArchetypeKind.DenseField: return "Dense Field";
                case MapArchetypeKind.NebulaCorridors: return "Nebula Corridors";
                case MapArchetypeKind.Islands: return "Islands";
                default: throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
            }
        }

    }
}
