using System;
using System.Linq;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Ui.Hud.Map;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Builds the Merchant Space Dock capture site from the Construction Pod and wires it: site data, map distances,
/// minimap icon and the map builder. Every value is absolute, so the script can run again.
/// </summary>
public static class BuildDockSite
{
    private const string SITES = "Assets/Prefabs/View/CaptureSites/";
    private const string DOCK = SITES + "MerchantDockCaptureSite.prefab";
    private const string POD = "Assets/Prefabs/Models/SpaceStations/ConstructionPod.prefab";
    private const string SCENE = "Assets/Prefabs/View/LifetimeScopes/SceneContext.prefab";
    private const string DATA = "Assets/Settings/Data/Models/CaptureSites/CaptureSiteData.asset";
    private const string MAP = "Assets/Settings/Data/Models/Map/MapGenerationSettings.asset";
    private const string MINI_MAP = "Assets/Settings/Data/Models/MiniMap/MiniMapData.asset";
    private const string ICONS = "Assets/Art/Textures/Ui/Icons/MiniMap/";
    private const string RING_MATERIAL = "Assets/Art/Materials/ReinforcementZones/RelayZoneGrid.mat";
    private const string RELAY = "Assets/Prefabs/View/ReinforcementZones/ReinforcementZone.prefab";
    private const int IGNORE_RAYCAST_LAYER = 2;
    private const int OBSTACLE_LAYER = 9;

    // The pod's widest half (native 236) becomes the hull radius of 150.
    private const float MODEL_SCALE = 0.635f;
    private const float HULL_RADIUS = 150f;
    private const float CAPTURE_RADIUS = 600f;
    private const float CAPTURE_SECONDS = 10f;

    public static string Main()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Dock site integration requires Edit Mode.");
        ConfigureSiteData();
        ConfigureDistances();
        ConfigureMiniMap();
        string bounds = BuildPrefab();
        EditPrefab(SCENE, root =>
        {
            SerializedObject map = new SerializedObject(root.GetComponentsInChildren<BattleMapBuilder>(true).Single());
            map.FindProperty("dockSitePrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<CaptureSiteComponent>(DOCK);
            map.ApplyModifiedPropertiesWithoutUndo();
        });
        return bounds;
    }

    private static void ConfigureSiteData()
    {
        CaptureSiteData data = AssetDatabase.LoadAssetAtPath<CaptureSiteData>(DATA);
        SerializedObject serialized = new SerializedObject(data);
        Entry(serialized.FindProperty("allowedFacilities.keyValue"), (int)CaptureSiteKind.Dock)
            .FindPropertyRelative("value").arraySize = 0;
        SerializedProperty settings = Entry(serialized.FindProperty("siteSettings.keyValue"), (int)CaptureSiteKind.Dock)
            .FindPropertyRelative("value");
        settings.FindPropertyRelative("<Radius>k__BackingField").floatValue = CAPTURE_RADIUS;
        settings.FindPropertyRelative("<CaptureDuration>k__BackingField").floatValue = CAPTURE_SECONDS;
        settings.FindPropertyRelative("<FacilityHeightOffset>k__BackingField").floatValue = 0f;
        Save(serialized, data);
    }

    private static void ConfigureDistances()
    {
        MapGenerationSettings settings = AssetDatabase.LoadAssetAtPath<MapGenerationSettings>(MAP);
        SerializedObject serialized = new SerializedObject(settings);
        SerializedProperty sizes = serialized.FindProperty("sizes.keyValue");
        foreach ((MapSize size, float distance) in new[]
                     { (MapSize.Small, 1100f), (MapSize.Medium, 1400f), (MapSize.Large, 1800f) })
            Entry(sizes, (int)size).FindPropertyRelative("value.<DockStationDistance>k__BackingField").floatValue = distance;
        Save(serialized, settings);
    }

    private static void ConfigureMiniMap()
    {
        string path = ICONS + "RadarMerchantDock.png";
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        TextureImporter source = (TextureImporter)AssetImporter.GetAtPath(ICONS + "RadarGasStation.png");
        TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(path);
        TextureImporterSettings textureSettings = new TextureImporterSettings();
        source.ReadTextureSettings(textureSettings);
        importer.SetTextureSettings(textureSettings);
        importer.SetPlatformTextureSettings(source.GetDefaultPlatformTextureSettings());
        importer.SaveAndReimport();
        MiniMapData data = AssetDatabase.LoadAssetAtPath<MiniMapData>(MINI_MAP);
        SerializedObject serialized = new SerializedObject(data);
        Entry(serialized.FindProperty("<MarkWrapper>k__BackingField.keyValue"), (int)MarkType.MerchantDock)
            .FindPropertyRelative("value").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        Save(serialized, data);
    }

    private static string BuildPrefab()
    {
        MapGenerationSettings map = AssetDatabase.LoadAssetAtPath<MapGenerationSettings>(MAP);
        SerializedObject builder = new SerializedObject(AssetDatabase.LoadAssetAtPath<GameObject>(SCENE)
            .GetComponentsInChildren<BattleMapBuilder>(true).Single());
        MapObstacle fieldVolume = (MapObstacle)builder.FindProperty("fieldVolumePrefab").objectReferenceValue;
        Mesh cylinder = fieldVolume.GetComponent<MeshCollider>().sharedMesh;
        GameObject root = PrefabUtility.LoadPrefabContents(SITES + "CaptureSite.prefab");
        try
        {
            root.name = "MerchantDockCaptureSite";
            root.transform.localScale = Vector3.one;
            CaptureSiteComponent view = root.GetComponent<CaptureSiteComponent>();
            SerializedObject site = new SerializedObject(view);
            Object.DestroyImmediate(((Transform)site.FindProperty("asteroidRocks").objectReferenceValue).gameObject);

            GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(
                AssetDatabase.LoadAssetAtPath<GameObject>(POD), root.transform);
            model.transform.localScale *= MODEL_SCALE;
            model.transform.localPosition = Vector3.zero;
            MeshRenderer[] hull = model.GetComponentsInChildren<MeshRenderer>(true).Where(part => part.enabled).ToArray();
            Bounds bounds = hull[0].bounds;
            foreach (MeshRenderer part in hull) bounds.Encapsulate(part.bounds);
            // The hull stands on the floor of the asteroid fields: ships that dive below fields pass below the dock too.
            model.transform.localPosition = Vector3.up * (map.FieldFloor - bounds.min.y);
            bounds.center += model.transform.localPosition;

            SerializedProperty pointers = site.FindProperty("pointerColliders");
            pointers.arraySize = hull.Length;
            for (int i = 0; i < hull.Length; i++)
            {
                GameObject pointer = new GameObject("PointerCollider") { layer = IGNORE_RAYCAST_LAYER };
                pointer.transform.SetParent(hull[i].transform, false);
                MeshCollider collider = pointer.AddComponent<MeshCollider>();
                collider.sharedMesh = hull[i].GetComponent<MeshFilter>().sharedMesh;
                pointers.GetArrayElementAtIndex(i).objectReferenceValue = collider;
            }

            // Outside the model: the model hides until the site is scouted, but the hull always blocks ships.
            GameObject obstacle = new GameObject("HullObstacle") { layer = OBSTACLE_LAYER };
            obstacle.transform.SetParent(root.transform, false);
            obstacle.transform.localPosition = Vector3.up * bounds.center.y;
            obstacle.transform.localScale = new Vector3(HULL_RADIUS * 2f, bounds.size.y / cylinder.bounds.size.y, HULL_RADIUS * 2f);
            MeshCollider block = obstacle.AddComponent<MeshCollider>();
            block.sharedMesh = cylinder;
            block.convex = true;
            SerializedObject blocker = new SerializedObject(obstacle.AddComponent<MapObstacle>());
            blocker.FindProperty("obstacleCollider").objectReferenceValue = block;
            blocker.ApplyModifiedPropertiesWithoutUndo();
            SerializedProperty obstacles = site.FindProperty("rockObstacles");
            obstacles.arraySize = 1;
            obstacles.GetArrayElementAtIndex(0).objectReferenceValue = blocker.targetObject;

            // A 600-unit circle reads like a relay zone, so it takes the relay's grid and palette.
            CaptureRing ring = root.GetComponent<CaptureRing>();
            SerializedObject palette = new SerializedObject(ring);
            SerializedObject relay = new SerializedObject(AssetDatabase.LoadAssetAtPath<GameObject>(RELAY)
                .GetComponentsInChildren<CaptureRing>(true).Single());
            foreach (string color in new[] { "neutralColor", "playerColor", "allyColor", "opponentColor", "contestedColor" })
                palette.FindProperty(color).colorValue = relay.FindProperty(color).colorValue;
            palette.FindProperty("siteBorder").boolValue = false;
            palette.ApplyModifiedPropertiesWithoutUndo();
            MeshRenderer renderer = (MeshRenderer)palette.FindProperty("ringRenderer").objectReferenceValue;
            renderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(RING_MATERIAL);
            MeshRenderer relayRenderer = (MeshRenderer)relay.FindProperty("ringRenderer").objectReferenceValue;
            renderer.transform.localPosition = Vector3.up * relayRenderer.transform.position.y;
            renderer.transform.localScale = new Vector3(CAPTURE_RADIUS * 2f, CAPTURE_RADIUS * 2f, 1f);

            site.FindProperty("asteroidRocks").objectReferenceValue = model.transform;
            site.FindProperty("hullRadius").floatValue = HULL_RADIUS;
            site.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, DOCK);
            return $"hull min={bounds.min} max={bounds.max}; ring y={renderer.transform.localPosition.y}; parts={hull.Length}";
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static SerializedProperty Entry(SerializedProperty entries, int key)
    {
        for (int i = 0; i < entries.arraySize; i++)
            if (entries.GetArrayElementAtIndex(i).FindPropertyRelative("key").intValue == key)
                return entries.GetArrayElementAtIndex(i);
        SerializedProperty entry = entries.GetArrayElementAtIndex(entries.arraySize++);
        entry.FindPropertyRelative("key").intValue = key;
        return entry;
    }

    // Only this asset is written; other sessions may hold unsaved assets in the same Editor.
    private static void Save(SerializedObject serialized, Object asset)
    {
        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(asset);
        AssetDatabase.SaveAssetIfDirty(asset);
    }

    private static void EditPrefab(string path, Action<GameObject> edit)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        try { edit(root); PrefabUtility.SaveAsPrefabAsset(root, path); }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }
}
