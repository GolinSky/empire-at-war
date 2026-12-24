using System.Collections.Generic;
using System.IO;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Health;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;
using UnityEngine.Rendering;

namespace EmpireAtWar.Editor.Rendering
{
    /// <summary>
    /// Builds the wreck prefab of a unit view prefab (ship, station, platform, facility) for the EmpireAtWar/Ship Wreck shader.
    /// Every Ship Lit renderer is copied with its original mesh; only the materials are Ship Wreck
    /// copies (same textures and colors). The shader cuts the mesh into parts at runtime. Safe to re-run.
    /// </summary>
    [EditorToolInfo("Build a wreck from a selected supported view prefab, or synchronize existing wreck materials.")]
    public static class ShipWreckBuilder
    {
        private const string BUILD_MENU_PATH = "Tools/Empire At War/Rendering/Materials/Build Wreck From Selected View";
        private const string SYNC_MENU_PATH = "Tools/Empire At War/Rendering/Materials/Sync Wreck Materials";
        private const string SHIP_LIT_SHADER_NAME = "EmpireAtWar/Ship Lit";
        private const string SHIP_WRECK_SHADER_PATH = "Assets/Art/Shaders/Units/ShipWreck.shader";
        // Ship views drop "ShipView" (VenatorShipView -> Venator); other unit views drop "View".
        private const string VIEW_SUFFIX = "View";
        private const string VIEW_FOLDER = "Assets/Prefabs/Models";
        private const string MATERIAL_FOLDER = "Assets/Art/Materials/Wrecks";
        public const string PREFAB_FOLDER = "Assets/Prefabs/Models/Wrecks";
        private const string COMMON_VIEW_GROUP = "View";

        [MenuItem(BUILD_MENU_PATH)]
        private static void BuildSelected()
        {
            string path = AssetDatabase.GetAssetPath(Selection.activeObject);
            GameObject view = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            // A station gets one wreck per level.
            for (int level = 1; level <= GetStationLevelCount(view); level++)
                Debug.Log($"[ShipWreck] Built {AssetDatabase.GetAssetPath(Build(path, level))}");
            Debug.Log($"[ShipWreck] Built {AssetDatabase.GetAssetPath(Build(path))}");
        }

        [MenuItem(BUILD_MENU_PATH, true)]
        private static bool CanBuildSelected()
        {
            return Selection.activeObject is GameObject &&
                   AssetDatabase.GetAssetPath(Selection.activeObject).EndsWith(VIEW_SUFFIX + ".prefab");
        }

        /// <summary>
        /// Copies every source Ship Lit material onto its wreck material again (textures, colors, metallic,
        /// smoothness, ...). Run after editing a unit's materials; prefabs keep their material references.
        /// </summary>
        [MenuItem(SYNC_MENU_PATH)]
        public static void SyncAllMaterials()
        {
            Shader wreckShader = AssetDatabase.LoadAssetAtPath<Shader>(SHIP_WRECK_SHADER_PATH);
            List<string> viewPaths = FindWreckedViewPaths();
            foreach (string viewPath in viewPaths)
            {
                GameObject view = AssetDatabase.LoadAssetAtPath<GameObject>(viewPath);
                string materialFolder = GetMaterialFolder(view);
                var sources = new List<MeshRenderer>(GetSourceRenderers(view));
                for (int level = 1; level < GetStationLevelCount(view); level++)
                    sources.AddRange(GetSourceRenderers(view, level));
                foreach (MeshRenderer source in sources)
                {
                    CreateWreckMaterials(source.sharedMaterials, wreckShader, materialFolder);
                }
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[ShipWreck] Synced wreck materials of {viewPaths.Count} units.");
        }

        /// <summary>Unit view prefabs that have a wreck prefab.</summary>
        public static List<string> FindWreckedViewPaths()
        {
            List<string> paths = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { VIEW_FOLDER }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.StartsWith(PREFAB_FOLDER) || !path.EndsWith(VIEW_SUFFIX + ".prefab")) continue;

                GameObject view = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (AssetDatabase.LoadAssetAtPath<UnitWreckVfx>(GetWreckPrefabPath(view)) != null)
                {
                    paths.Add(path);
                }
            }

            return paths;
        }

        /// <param name="stationLevel">A station level below the top one; 0 or the top level is the default wreck.</param>
        public static string GetWreckPrefabPath(GameObject view, int stationLevel = 0)
        {
            return IsLowerStationLevel(view, stationLevel)
                ? $"{PREFAB_FOLDER}/{GetUnitName(view)}Level{stationLevel}WreckView.prefab"
                : $"{PREFAB_FOLDER}/{GetUnitName(view)}WreckView.prefab";
        }

        /// <summary>Levels of a station view; 0 for other units.</summary>
        public static int GetStationLevelCount(GameObject view)
        {
            var levelView = view.GetComponent<StationLevelComponent>();
            return levelView == null ? 0 : new SerializedObject(levelView).FindProperty("levelModels").arraySize;
        }

        private static bool IsLowerStationLevel(GameObject view, int stationLevel) =>
            stationLevel > 0 && stationLevel < GetStationLevelCount(view);

        /// <summary>The renderers a wreck copies, in the order its prefab lists them.</summary>
        /// <param name="stationLevel">For a station, the level whose model is copied; 0 is the top level.</param>
        public static List<MeshRenderer> GetSourceRenderers(GameObject view, int stationLevel = 0)
        {
            var levelView = view.GetComponent<StationLevelComponent>();
            Renderer[] sources;
            if (levelView != null)
            {
                var levels = new SerializedObject(levelView).FindProperty("levelModels");
                int index = stationLevel > 0 ? stationLevel - 1 : levels.arraySize - 1;
                var model = (StationLevelArt)levels.GetArrayElementAtIndex(index).objectReferenceValue;
                sources = model.HullRenderers;
            }
            else
            {
                sources = view.GetComponentsInChildren<MeshRenderer>(true);
            }

            List<MeshRenderer> renderers = new List<MeshRenderer>();
            foreach (Renderer source in sources)
            {
                if (source is MeshRenderer meshRenderer && meshRenderer.enabled && UsesOnlyShipLit(meshRenderer)) renderers.Add(meshRenderer);
            }

            return renderers;
        }

        private static string GetUnitName(GameObject view)
        {
            string suffix = view.name.EndsWith(EditorUnitCatalog.SHIP_VIEW_SUFFIX) ? EditorUnitCatalog.SHIP_VIEW_SUFFIX : VIEW_SUFFIX;
            return view.name.Substring(0, view.name.Length - suffix.Length);
        }

        private static string GetMaterialFolder(GameObject view)
        {
            string unitName = GetUnitName(view);
            string shipFolder = VIEW_FOLDER + "/Ships/";
            foreach (string guid in AssetDatabase.FindAssets(unitName + EditorUnitCatalog.SHIP_VIEW_SUFFIX + " t:Prefab",
                         new[] { shipFolder.TrimEnd('/') }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) != unitName + EditorUnitCatalog.SHIP_VIEW_SUFFIX) continue;
                string faction = path.Substring(shipFolder.Length).Split('/')[0];
                return $"{MATERIAL_FOLDER}/{faction}/{unitName}";
            }

            return $"{MATERIAL_FOLDER}/Shared/{unitName}";
        }

        /// <param name="stationLevel">For a station, the level to wreck; 0 is the top level.</param>
        public static UnitWreckVfx Build(string viewPrefabPath, int stationLevel = 0)
        {
            // In Play Mode AddComponent runs UnitWreckVfx.Awake before its renderers are assigned.
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new System.InvalidOperationException("Exit Play Mode (including test runs) before building wrecks.");

            GameObject view = AssetDatabase.LoadAssetAtPath<GameObject>(viewPrefabPath);
            Shader wreckShader = AssetDatabase.LoadAssetAtPath<Shader>(SHIP_WRECK_SHADER_PATH);
            string materialFolder = EnsureFolder(GetMaterialFolder(view));
            EnsureFolder(PREFAB_FOLDER);

            GameObject root = new GameObject(
                Path.GetFileNameWithoutExtension(GetWreckPrefabPath(view, stationLevel)));
            // The spawn sets position and rotation only, so the view's own root scale must be kept here.
            root.transform.localScale = view.transform.localScale;
            try
            {
                List<MeshRenderer> renderers = new List<MeshRenderer>();
                List<MeshFilter> filters = new List<MeshFilter>();
                Matrix4x4 viewToLocal = view.transform.worldToLocalMatrix;
                foreach (MeshRenderer source in GetSourceRenderers(view, stationLevel))
                {
                    GameObject part = new GameObject(source.name);
                    part.transform.SetParent(root.transform, false);
                    Matrix4x4 local = viewToLocal * source.transform.localToWorldMatrix;
                    part.transform.localPosition = local.GetColumn(3);
                    part.transform.localRotation = local.rotation;
                    part.transform.localScale = local.lossyScale;

                    MeshFilter filter = part.AddComponent<MeshFilter>();
                    filter.sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
                    MeshRenderer meshRenderer = part.AddComponent<MeshRenderer>();
                    meshRenderer.shadowCastingMode = ShadowCastingMode.On;
                    meshRenderer.sharedMaterials = CreateWreckMaterials(source.sharedMaterials, wreckShader, materialFolder);
                    renderers.Add(meshRenderer);
                    filters.Add(filter);
                }

                UnitWreckVfx wreckView = root.AddComponent<UnitWreckVfx>();
                SerializedObject serializedView = new SerializedObject(wreckView);
                SetArray(serializedView.FindProperty("meshRenderers"), renderers);
                SetArray(serializedView.FindProperty("meshFilters"), filters);
                serializedView.ApplyModifiedPropertiesWithoutUndo();

                string prefabPath = $"{PREFAB_FOLDER}/{root.name}.prefab";
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
                // The wreck shares its unit's bundle. An import builds the wreck before it registers the view: the
                // wreck then starts in the common group and the import's registration moves it with the view.
                AddressableAssetEntry viewEntry = settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(viewPrefabPath));
                AddressableAssetGroup group = viewEntry != null ? viewEntry.parentGroup : settings.FindGroup(COMMON_VIEW_GROUP);
                AddressableAssetEntry entry = settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(prefabPath), group);
                entry.SetAddress(prefab.name);
                AssetDatabase.SaveAssets();
                return prefab.GetComponent<UnitWreckVfx>();
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static bool UsesOnlyShipLit(MeshRenderer meshRenderer)
        {
            foreach (Material material in meshRenderer.sharedMaterials)
            {
                if (material == null || material.shader.name != SHIP_LIT_SHADER_NAME) return false;
            }

            return meshRenderer.sharedMaterials.Length > 0;
        }

        private static Material[] CreateWreckMaterials(Material[] sources, Shader wreckShader, string folder)
        {
            Material[] materials = new Material[sources.Length];
            for (int i = 0; i < sources.Length; i++)
            {
                // Same property names as Ship Lit, so textures, colors and livery settings carry over.
                Material material = new Material(sources[i]) { shader = wreckShader, name = sources[i].name + "_Wreck" };
                materials[i] = SaveAsset(material, $"{folder}/{material.name}.mat");
            }

            return materials;
        }

        private static T SaveAsset<T>(T asset, string path) where T : Object
        {
            T existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(asset, path);
                return asset;
            }

            // Overwrite in place so prefabs keep their references (and GUIDs stay stable).
            EditorUtility.CopySerialized(asset, existing);
            Object.DestroyImmediate(asset);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        private static void SetArray<T>(SerializedProperty property, List<T> values) where T : Object
        {
            property.arraySize = values.Count;
            for (int i = 0; i < values.Count; i++)
            {
                property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            }
        }

        private static string EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return path;

            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
            return path;
        }
    }
}
