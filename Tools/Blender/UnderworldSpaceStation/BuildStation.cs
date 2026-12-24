using System;
using System.IO;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Editor.Rendering;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>
/// Underworld station levels 1-5 from the staged FBXs. Order (README.md): .Build, SpaceStations/BuildStationLevels,
/// SpaceStations/Update-StationArmament.ps1, .Finish, Verify.cs. Safe to rerun; asset GUIDs stay.
/// </summary>
public static class UnderworldStationBuilder
{
    private const string NAME = "UnderworldSpaceStation";
    private const string MODELS = "Assets/Art/Models/SpaceStations/" + NAME + "/";
    private const string TEXTURES = "Assets/Art/Textures/Models/SpaceStations/" + NAME + "/" + NAME + "_";
    private const string MATERIALS = "Assets/Art/Materials/Models/SpaceStations/" + NAME;
    private const string PREFABS = "Assets/Prefabs/Models/Stations/Underworld/";
    private const string VIEW = PREFABS + NAME + "View.prefab";
    private const string DONOR = "Assets/Prefabs/Models/Stations/Republic/RepublicSpaceStationView.prefab";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/UnderworldSecondStationReinforcementView.prefab";
    private const string DONOR_PREVIEW = "Assets/Prefabs/Ui/Reinforcement/RepublicSecondStationReinforcementView.prefab";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/ShipIcon/Underworld/" + NAME + "Icon.png";
    private const string WRECK_DATA = "Assets/Settings/Data/Models/Wrecks/Shared/";
    private const string DONOR_WRECK = "RepublicSpaceStation";
    private const string UNIT_GROUP = "UnderworldUnitViews";
    private const string MARK_REFERENCE_VIEW = "Assets/Prefabs/Models/Ships/Empire/View/VictoryShipView.prefab";
    private const float MARK_REFERENCE_SCALE = 1.3f; // HullDamageMarkScaleTool
    private const float LIGHT_OFFSET_SHARE = 0.0015f; // UNIT_LIGHT_BRIGHTNESS
    // Tools/ShipLights/FarNear.cs: average 0.0082 light per hull pixel at 1, target 0.010.
    private const float LIGHT_COLOR = 1.1f;
    private const int LEVELS = 5;
    private const int FACTION = (int)KnownFactions.UNDERWORLD;

    // Source mount id → weapon and unlock level (anchors: Tools/Blender/SpaceStations/Underworld.json).
    private static readonly (WeaponType Type, int Level)[] SOURCE_WEAPONS =
    {
        (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationHeavyQuadTurboLaser"), 1), (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationHeavyQuadTurboLaser"), 2),
        (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationHeavyQuadTurboLaser"), 4), (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationHeavyQuadTurboLaser"), 5),
        (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationLaser"), 1), (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationLaser"), 2),
        (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationMediumProtonTorpedo"), 2), (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationMediumProtonTorpedo"), 3), (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationMediumProtonTorpedo"), 5),
        (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationQuadIonCannon"), 3), (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationQuadIonCannon"), 4), (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationQuadIonCannon"), 5),
        (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationMediumQuadTurboLaser"), 1), (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationMediumQuadTurboLaser"), 3), // vanilla mass drivers
        // Vanilla plasma turrets. The embedded one comes first: BuildStationArmament copies the first missile mount's art.
        (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationHeavyMissileLauncher"), 5), (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationHeavyMissileLauncher"), 4),
        (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationMediumQuadTurboLaser"), 5), // vanilla mass driver
    };

    public static string Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Station construction requires Edit Mode.");
        AssetDatabase.Refresh();
        EnsureFolder(MATERIALS);
        EnsureFolder(PREFABS.TrimEnd('/'));
        JObject source = JObject.Parse(File.ReadAllText("Tools/Blender/UnderworldSpaceStation/Anchors.json"));
        ConfigureArt();
        string report = "";
        for (int level = 1; level <= LEVELS; level++) report += BuildLevel(level, source) + "\n";
        SizeMaterials();
        BuildView();
        AssetDatabase.SaveAssets();
        return report;
    }

    // ---------- Art ----------

    public static string ConfigureArt()
    {
        foreach (string stem in new[] { "Albedo", "Normal", "TeamMask", "Girder", "Lights" })
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(TEXTURES + stem + ".png");
            bool normal = stem == "Normal";
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.flipGreenChannel = normal; // DirectX normals
            importer.sRGBTexture = !normal && stem != "TeamMask";
            importer.alphaIsTransparency = false;
            importer.mipmapEnabled = true;
            if (stem == "Girder")
            {
                importer.mipMapsPreserveCoverage = true;
                importer.alphaTestReferenceValue = .4f;
            }
            var desktop = importer.GetPlatformTextureSettings("Standalone");
            desktop.overridden = true;
            desktop.format = TextureImporterFormat.BC7;
            importer.SetPlatformTextureSettings(desktop);
            importer.SaveAndReimport();
        }

        Material hull = GetMaterial("Hull", "EmpireAtWar/Ship Lit");
        hull.SetTexture("_BaseMap", Texture("Albedo"));
        hull.SetTexture("_BumpMap", Texture("Normal"));
        hull.SetTexture("_TeamMaskMap", Texture("TeamMask")); // authored alpha of MeshBumpColorize
        hull.SetFloat("_TeamMaskStrength", 1f);
        hull.SetFloat("_TeamLiveryStrength", 0f);
        hull.SetFloat("_TeamRimStrength", 0f);
        hull.SetFloat("_Metallic", .15f);
        hull.SetFloat("_Smoothness", .25f);

        Material girders = GetMaterial("Girders", "Universal Render Pipeline/Lit");
        girders.SetTexture("_BaseMap", Texture("Girder"));
        girders.SetFloat("_AlphaClip", 1f);
        girders.SetFloat("_AlphaToMask", 1f);
        girders.SetFloat("_Cutoff", .4f);
        girders.SetFloat("_Cull", (float)CullMode.Off);
        girders.SetFloat("_Smoothness", .25f);
        girders.EnableKeyword("_ALPHATEST_ON");
        girders.SetOverrideTag("RenderType", "TransparentCutout");
        girders.renderQueue = (int)RenderQueue.AlphaTest;

        Material lights = GetMaterial("Lights", UnitLightsSetup.OVERLAY_SHADER_NAME);
        lights.SetTexture("_BaseMap", Texture("Lights"));
        lights.SetFloat("_UseTextureAlpha", 0f);
        lights.SetColor("_BaseColor", new Color(LIGHT_COLOR, LIGHT_COLOR, LIGHT_COLOR, 1f));

        foreach (Material material in new[] { hull, girders, lights }) EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssets();

        foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { MODELS.TrimEnd('/') }))
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid));
            importer.globalScale = 1f;
            importer.importAnimation = importer.importCameras = importer.importLights = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.isReadable = true;
            importer.weldVertices = false;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.importNormals = ModelImporterNormals.Import;
            importer.preserveHierarchy = true;
            foreach (Material material in new[] { hull, girders, lights })
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), material.name), material);
            importer.SaveAndReimport();
        }
        return "Underworld station art saved.";
    }

    private static string BuildLevel(int level, JObject source)
    {
        string name = NAME + "Level" + level;
        JToken record = source["levels"][level - 1];
        var root = new GameObject(name);
        try
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(MODELS + "Level" + level + "/" + name + ".fbx"), root.transform);
            RequireTriangles(model, (JObject)record["triangles"]);
            foreach (JProperty anchor in ((JObject)record["anchors"]).Properties())
            {
                var point = new GameObject(anchor.Name).transform;
                point.SetParent(model.transform, false);
                point.position = new Vector3((float)anchor.Value[0], (float)anchor.Value[1], (float)anchor.Value[2]);
            }
            foreach (JToken piece in record["attachments"])
            {
                string asset = (string)piece["model"];
                var art = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(MODELS + "Attachments/" + asset + ".fbx"),
                    model.transform.Find((string)piece["bone"]));
                RequireTriangles(art, (JObject)source["attachments"][asset]);
            }
            foreach (MeshRenderer renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (UnitLightsSetup.UsesLightOverlay(renderer))
                {
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                }
                // Pointer picks hit the hull meshes; the hull box encloses nearby platforms.
                else if (renderer.sharedMaterial.shader.name == "EmpireAtWar/Ship Lit")
                    renderer.gameObject.AddComponent<MeshCollider>().sharedMesh = renderer.GetComponent<MeshFilter>().sharedMesh;
            }
            root.AddComponent<StationLevelArt>(); // filled by BuildStationLevels
            PrefabUtility.SaveAsPrefabAsset(root, PREFABS + name + ".prefab");
            Bounds bounds = BoundsOf(root);
            return $"level {level}: center {bounds.center} size {bounds.size}";
        }
        finally { Object.DestroyImmediate(root); }
    }

    // Damage mark scale and light depth offset follow the hull size (HullDamageMarkScaleTool, UNIT_LIGHT_BRIGHTNESS).
    private static void SizeMaterials()
    {
        float radius = BoundsOf(Load<GameObject>(PREFABS + NAME + "Level5.prefab")).extents.magnitude;
        Material hull = Load<Material>(MATERIALS + "/" + NAME + "_Hull.mat"), lights = Load<Material>(MATERIALS + "/" + NAME + "_Lights.mat");
        hull.SetFloat(UnitLightsHullPairing.MARK_SCALE_PROPERTY, MarkScale(radius));
        lights.SetFloat(UnitLightsHullPairing.MARK_SCALE_PROPERTY, MarkScale(radius));
        lights.SetFloat("_SurfaceOffset", BoundsOf(Load<GameObject>(PREFABS + NAME + "Level1.prefab")).extents.magnitude * LIGHT_OFFSET_SHARE);
        EditorUtility.SetDirty(hull);
        EditorUtility.SetDirty(lights);
    }

    private static float MarkScale(float radius)
    {
        var listed = new SerializedObject(Component(Load<GameObject>(MARK_REFERENCE_VIEW), "UnitRenderStateComponent")).FindProperty("meshRenderers");
        Bounds reference = ((MeshRenderer)listed.GetArrayElementAtIndex(0).objectReferenceValue).bounds;
        for (int i = 1; i < listed.arraySize; i++) reference.Encapsulate(((MeshRenderer)listed.GetArrayElementAtIndex(i).objectReferenceValue).bounds);
        return MARK_REFERENCE_SCALE * radius / reference.extents.magnitude;
    }

    // ---------- Gameplay view ----------

    private static void BuildView()
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(VIEW) == null && !AssetDatabase.CopyAsset(DONOR, VIEW)) throw new IOException(VIEW);
        GameObject root = PrefabUtility.LoadPrefabContents(DONOR);
        try
        {
            root.name = NAME + "View";
            foreach (StationLevelArt old in root.GetComponentsInChildren<StationLevelArt>(true)) Object.DestroyImmediate(old.gameObject);
            for (int level = 1; level <= LEVELS; level++)
                PrefabUtility.InstantiatePrefab(Load<GameObject>(PREFABS + NAME + "Level" + level + ".prefab"), root.transform);

            float vfxScale = MarkScale(BoundsOf(Load<GameObject>(PREFABS + NAME + "Level5.prefab")).extents.magnitude);
            foreach (HardPoint point in root.GetComponentsInChildren<HardPoint>(true).OrderBy(h => h.Id).ToArray())
            {
                if (point.Id > SOURCE_WEAPONS.Length)
                {
                    Object.DestroyImmediate(point.gameObject);
                    continue;
                }
                var data = new SerializedObject(point);
                ((Transform)data.FindProperty("destroyedVfxAnchor").objectReferenceValue).localPosition = Vector3.zero;
                data.FindProperty("destroyedVfxScale").floatValue = vfxScale;
                if (point is WeaponHardPoint)
                {
                    var (type, level) = SOURCE_WEAPONS[point.Id - 1];
                    data.FindProperty("<WeaponType>k__BackingField").intValue = (int)type;
                    data.FindProperty("unlockLevel").intValue = level;
                    point.name = type + "_" + point.Id;
                }
                data.ApplyModifiedPropertiesWithoutUndo();
            }
            PrefabUtility.SaveAsPrefabAsset(root, VIEW);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    // ---------- Wrecks, preview, icon, registration ----------

    public static string Finish()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Station construction requires Edit Mode.");
        var wrecks = new UnitWreckData[LEVELS];
        for (int level = 1; level <= LEVELS; level++)
        {
            UnitWreckVfx wreck = ShipWreckBuilder.Build(VIEW, level);
            string suffix = (level < LEVELS ? "Level" + level : "") + "WreckData.asset";
            string path = WRECK_DATA + NAME + suffix;
            if (!File.Exists(path) && !AssetDatabase.CopyAsset(WRECK_DATA + DONOR_WRECK + suffix, path)) throw new IOException(path);
            var data = new SerializedObject(Load<ScriptableObject>(path));
            data.FindProperty("prefab.m_AssetGUID").stringValue = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(wreck));
            Save(data);
            wrecks[level - 1] = Load<UnitWreckData>(path);
        }
        BuildPreview();
        RenderIcon();
        return Register(wrecks);
    }

    private static void BuildPreview()
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(PREVIEW) == null && !AssetDatabase.CopyAsset(DONOR_PREVIEW, PREVIEW)) throw new IOException(PREVIEW);
        GameObject root = PrefabUtility.LoadPrefabContents(DONOR_PREVIEW);
        try
        {
            root.name = Path.GetFileNameWithoutExtension(PREVIEW);
            foreach (Transform child in root.transform.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
            var spawn = Component(root, "UnitSpawnView");
            var data = new SerializedObject(spawn);
            var hologram = (Material)data.FindProperty("hologramMaterial").objectReferenceValue;
            var level = Load<GameObject>(PREFABS + NAME + "Level1.prefab").GetComponent<StationLevelArt>();
            var copies = level.GetComponentsInChildren<MeshRenderer>(true)
                .Where(r => r.enabled && !IsGenerated(r.transform)).Select(source =>
            {
                var copy = new GameObject(source.name);
                copy.transform.SetParent(root.transform, false);
                copy.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
                copy.transform.localScale = source.transform.lossyScale;
                copy.AddComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
                var renderer = copy.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = hologram;
                return renderer;
            }).ToArray();
            Assign(data.FindProperty("meshRenderers"), copies);
            data.ApplyModifiedPropertiesWithoutUndo();
            var collider = root.GetComponent<BoxCollider>();
            collider.center = level.HullBounds.center;
            collider.size = level.HullBounds.size;
            PrefabUtility.SaveAsPrefabAsset(root, PREVIEW);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static bool IsGenerated(Transform transform) =>
        transform.parent != null && (transform.parent.name == "AdditionalWeaponMounts" || IsGenerated(transform.parent));

    // Camera angle of the other station icons, in a preview scene, level 1 model only.
    private static void RenderIcon()
    {
        const int SIZE = 512;
        EnsureFolder(Path.GetDirectoryName(ICON).Replace('\\', '/'));
        var scene = EditorSceneManager.NewPreviewScene();
        var target = new RenderTexture(SIZE, SIZE, 24, RenderTextureFormat.ARGB32);
        var texture = new Texture2D(SIZE, SIZE, TextureFormat.RGBA32, false);
        try
        {
            var station = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(PREFABS + NAME + "Level1.prefab"), scene);
            Bounds bounds = BoundsOf(station);
            Camera camera = AddToScene<Camera>("IconCamera", scene);
            camera.scene = scene;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.orthographic = true;
            camera.transform.rotation = Quaternion.Euler(40.76f, 125f, 0f);
            Vector3[] points = Points(station).Select(p => Quaternion.Inverse(camera.transform.rotation) * p).ToArray();
            var min = new Vector2(points.Min(p => p.x), points.Min(p => p.y));
            var max = new Vector2(points.Max(p => p.x), points.Max(p => p.y));
            camera.orthographicSize = Mathf.Max(max.x - min.x, max.y - min.y) * .5f * 1.06f;
            float distance = bounds.extents.magnitude * 3f;
            camera.nearClipPlane = 1f;
            camera.farClipPlane = distance * 2f;
            Vector3 middle = new Vector3((min.x + max.x) * .5f, (min.y + max.y) * .5f, (Quaternion.Inverse(camera.transform.rotation) * bounds.center).z - distance);
            camera.transform.position = camera.transform.rotation * middle;
            foreach (var (euler, intensity) in new[] { (new Vector3(45f, 140f, 0f), 1.3f), (new Vector3(20f, 60f, 0f), .5f) })
            {
                Light light = AddToScene<Light>("IconLight", scene);
                light.type = LightType.Directional;
                light.intensity = intensity;
                light.transform.rotation = Quaternion.Euler(euler);
            }
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            texture.ReadPixels(new Rect(0, 0, SIZE, SIZE), 0, 0);
            File.WriteAllBytes(ICON, texture.EncodeToPNG());
            camera.targetTexture = null;
        }
        finally
        {
            RenderTexture.active = null;
            EditorSceneManager.ClosePreviewScene(scene);
            Object.DestroyImmediate(target);
            Object.DestroyImmediate(texture);
        }
        AssetDatabase.ImportAsset(ICON, ImportAssetOptions.ForceUpdate);
        var importer = (TextureImporter)AssetImporter.GetAtPath(ICON);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.sRGBTexture = true;
        importer.SaveAndReimport();
    }

    private static string Register(UnitWreckData[] wrecks)
    {
        var icon = Load<Sprite>(ICON);
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(icon, out string iconGuid, out long localId);
        string iconKey = iconGuid + ":" + localId;

        var settings = AddressableAssetSettingsDefaultObject.Settings;
        void Address(string path, string group, string address)
        {
            var owner = settings.FindGroup(group);
            settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(path), owner).address = address;
            EditorUtility.SetDirty(owner);
        }
        foreach (string path in wrecks.Select(w => AssetDatabase.GUIDToAssetPath(w.PrefabKey)).Append(VIEW).Append(PREVIEW))
            Address(path, UNIT_GROUP, Path.GetFileNameWithoutExtension(path));
        Address(ICON, "SharedIcons", ICON);
        EditorUtility.SetDirty(settings.FindGroup("View")); // ShipWreckBuilder put the wrecks there first
        EditorUtility.SetDirty(settings);

        var mapping = LoadSerialized("Assets/Settings/AssetMappingData.asset");
        Row(mapping.FindProperty("assetMappings.keyValue"), NAME + "View").FindPropertyRelative("m_AssetGUID").stringValue = AssetDatabase.AssetPathToGUID(VIEW);
        Save(mapping);

        var station = LoadSerialized("Assets/Settings/Data/Models/SpaceStation/SpaceStationData.asset");
        Assign(Row(station.FindProperty("levelWrecks.keyValue"), FACTION).FindPropertyRelative("levels"), wrecks);
        // Cheap layer at the TIE Fighter's price, so it keeps the TIE Fighter's reserve and active count.
        Row(station.FindProperty("hangarBays.keyValue"), FACTION).FindPropertyRelative("squadronType").intValue = (int)KnownSquadrons.ASSAULT_FIGHTER;
        Save(station);

        var levels = LoadSerialized("Assets/Settings/Data/Factions/Shared/StationLevelData.asset");
        SerializedProperty stationIcon = Row(levels.FindProperty("stationIcons.keyValue"), FACTION);
        stationIcon.FindPropertyRelative("sprite").objectReferenceValue = icon;
        stationIcon.FindPropertyRelative("key").stringValue = iconKey;
        Save(levels);

        var tooltip = LoadSerialized("Assets/Settings/Data/Tooltip/TooltipIconData.asset");
        SerializedProperty icons = tooltip.FindProperty("icons");
        int index = Enumerable.Range(0, icons.arraySize)
            .Where(i => icons.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue == iconKey).DefaultIfEmpty(-1).First();
        if (index < 0) index = icons.arraySize++;
        icons.GetArrayElementAtIndex(index).FindPropertyRelative("key").stringValue = iconKey;
        icons.GetArrayElementAtIndex(index).FindPropertyRelative("sprite").objectReferenceValue = icon;
        Save(tooltip);

        var reinforcement = LoadSerialized("Assets/Settings/Data/Reinforcement/ReinforcementData.asset");
        Row(reinforcement.FindProperty("secondStationWrapper.keyValue"), FACTION).FindPropertyRelative("m_AssetGUID").stringValue = AssetDatabase.AssetPathToGUID(PREVIEW);
        Save(reinforcement);
        AssetDatabase.SaveAssets();
        return "Registered " + VIEW + ", 5 wrecks, preview, icon " + iconKey;
    }

    /// <summary>Navigation radius of the station on the map.</summary>
    public static string SetRadius(float radius)
    {
        var map = LoadSerialized("Assets/Settings/Data/Models/Map/MapGenerationSettings.asset");
        Row(map.FindProperty("stationRadii.keyValue"), FACTION).floatValue = radius;
        Save(map);
        AssetDatabase.SaveAssets();
        return "Station radius " + radius;
    }

    // ---------- Helpers ----------

    private static SerializedProperty Row(SerializedProperty rows, object key)
    {
        for (int i = 0; i < rows.arraySize; i++)
        {
            SerializedProperty row = rows.GetArrayElementAtIndex(i), field = row.FindPropertyRelative("key");
            if (key is string text ? field.stringValue == text : field.intValue == (int)key) return row.FindPropertyRelative("value");
        }
        throw new InvalidOperationException("The faction setup has no row " + key + " in " + rows.serializedObject.targetObject.name);
    }

    private static void RequireTriangles(GameObject model, JObject expected)
    {
        var filters = model.GetComponentsInChildren<MeshFilter>(true);
        // A single-mesh FBX imports as one object that carries the file name.
        if (filters.Length != expected.Count) throw new InvalidOperationException(model.name + " mesh count " + filters.Length);
        int[] actual = filters.Select(f => f.sharedMesh.triangles.Length / 3).OrderBy(i => i).ToArray();
        if (!actual.SequenceEqual(expected.Properties().Select(p => (int)p.Value).OrderBy(i => i)))
            throw new InvalidOperationException(model.name + " triangles " + string.Join(",", actual));
    }

    private static Material GetMaterial(string kind, string shader)
    {
        string path = MATERIALS + "/" + NAME + "_" + kind + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material;
        material = new Material(Shader.Find(shader));
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    private static Texture2D Texture(string stem) => Load<Texture2D>(TEXTURES + stem + ".png");

    private static T Load<T>(string path) where T : Object
    {
        var asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset == null) throw new FileNotFoundException(path);
        return asset;
    }

    private static SerializedObject LoadSerialized(string path) => new SerializedObject(Load<ScriptableObject>(path));

    private static MonoBehaviour Component(GameObject root, string type) =>
        root.GetComponentsInChildren<MonoBehaviour>(true).Single(c => c.GetType().Name == type);

    private static Vector3[] Points(GameObject root) => root.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled)
        .SelectMany(r => r.GetComponent<MeshFilter>().sharedMesh.vertices.Select(r.transform.TransformPoint)).ToArray();

    private static Bounds BoundsOf(GameObject root)
    {
        Vector3[] points = Points(root);
        var bounds = new Bounds(points[0], Vector3.zero);
        foreach (Vector3 point in points) bounds.Encapsulate(point);
        return bounds;
    }

    private static T AddToScene<T>(string name, UnityEngine.SceneManagement.Scene scene) where T : Component
    {
        var gameObject = new GameObject(name);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(gameObject, scene);
        return gameObject.AddComponent<T>();
    }

    private static void Assign(SerializedProperty property, Object[] objects)
    {
        property.arraySize = objects.Length;
        for (int i = 0; i < objects.Length; i++) property.GetArrayElementAtIndex(i).objectReferenceValue = objects[i];
    }

    private static void Save(SerializedObject data)
    {
        data.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(data.targetObject);
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
