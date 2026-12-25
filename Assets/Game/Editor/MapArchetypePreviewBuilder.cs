using System.IO;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Editor;
using EmpireAtWar.Game.Content;
using EmpireAtWar.Ui.Menu.Skirmish;
using UnityEditor;
using UnityEngine;
using Random = System.Random;

namespace EmpireAtWar.Game.Editor
{
    /// <summary>Captures the real generated layout without entering Play Mode or changing open scenes.</summary>
    public static class MapArchetypePreviewBuilder
    {
        private const string SETTINGS_PATH = "Assets/Settings/Data/Models/Map/MapGenerationSettings.asset";
        private const string GALLERY_PATH = "Assets/Settings/Data/Models/Map/PlanetGallery.asset";
        private const string OUTPUT_PATH = "Assets/Art/Textures/Ui/MapPreviews";
        private const int PREVIEW_SEED = 137;

        [MenuItem("Tools/Map/Generate Next Missing Preview")]
        public static void GenerateNext()
        {
            foreach (PlanetGalleryEntry entry in AssetDatabase.LoadAssetAtPath<PlanetGallery>(GALLERY_PATH).Entries)
            {
                if (entry.MapPattern != null) continue;
                Generate(entry.Planet);
                return;
            }
            Debug.Log("All planet map previews are assigned.");
        }

        public static void Generate(PlanetDefinition planet)
        {
            MapGenerationSettings settings = AssetDatabase.LoadAssetAtPath<MapGenerationSettings>(SETTINGS_PATH);
            CaptureSiteData siteData = AssetDatabase.LoadAssetAtPath<CaptureSiteData>(
                "Assets/Settings/Data/Models/CaptureSites/CaptureSiteData.asset");
            CaptureSiteComponent site = AssetDatabase.LoadAssetAtPath<CaptureSiteComponent>(
                "Assets/Prefabs/View/CaptureSites/CaptureSite.prefab");
            MapFeatureRadii radii = new MapFeatureRadii(
                AssetDatabase.LoadAssetAtPath<ReinforcementZoneComponent>(
                    "Assets/Prefabs/View/ReinforcementZones/ReinforcementZone.prefab").Radius,
                siteData.GetSettings(CaptureSiteKind.Mining).Radius *
                    Mathf.Max(Mathf.Abs(site.transform.lossyScale.x), Mathf.Abs(site.transform.lossyScale.z)),
                AssetDatabase.LoadAssetAtPath<ReinforcementZoneComponent>(
                    "Assets/Prefabs/View/ReinforcementZones/MainReinforcementZone.prefab").Radius,
                AssetDatabase.LoadAssetAtPath<CaptureSiteComponent>(
                    "Assets/Prefabs/View/CaptureSites/MerchantDockCaptureSite.prefab").HullRadius);
            PlayerSlot[] players =
            {
                new PlayerSlot(new PlayerId(0), new TeamId(0), KnownFactions.REPUBLIC,
                    PlayerController.Human, EnemyAiDifficulty.Medium, 0),
                new PlayerSlot(new PlayerId(1), new TeamId(1), KnownFactions.SEPARATIST,
                    PlayerController.Ai, EnemyAiDifficulty.Medium, 1)
            };
            MapLayout layout = new MapLayoutGenerator(settings, radii).Generate(
                MapSize.Medium, players, new Random(PREVIEW_SEED), PREVIEW_SEED, planet.PlanetType, MapSpec.NO_DOCK_LIMIT);
            Texture2D texture = new MapPreviewRaster(layout).Render(players, settings, radii);
            string path = OUTPUT_PATH + "/" + planet.Key + ".png";
            try
            {
                if (!AssetDatabase.IsValidFolder(OUTPUT_PATH))
                    AssetDatabase.CreateFolder("Assets/Art/Textures/Ui", "MapPreviews");
                File.WriteAllBytes(path, texture.EncodeToPNG());
            }
            finally { Object.DestroyImmediate(texture); }
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Default;
            importer.mipmapEnabled = false;
            importer.isReadable = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.maxTextureSize = MapPreviewRaster.RESOLUTION;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();

            PlanetGallery gallery = AssetDatabase.LoadAssetAtPath<PlanetGallery>(GALLERY_PATH);
            SerializedObject serialized = new SerializedObject(gallery);
            SerializedProperty entries = serialized.FindProperty("entries");
            for (int i = 0; i < entries.arraySize; i++)
            {
                SerializedProperty entry = entries.GetArrayElementAtIndex(i);
                if (entry.FindPropertyRelative("planet").objectReferenceValue != planet) continue;
                entry.FindPropertyRelative("mapPattern").objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(gallery);
            AssetDatabase.SaveAssets();
            Debug.Log($"Map preview saved: {planet.Key}, Medium, duel, seed {PREVIEW_SEED}: {path}");
        }
    }
}
