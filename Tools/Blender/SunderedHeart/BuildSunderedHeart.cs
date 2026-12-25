using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Editor;
using EmpireAtWar.Editor.Rendering;
using EmpireAtWar.Editor.Ship;
using EmpireAtWar.Game.Content;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>
/// Builds and registers the Rebel hero corvette Sundered Heart (ShipType 333) from the FBX of Convert.py.
/// Run in order: --entry SunderedHeartBuilder.Art, .Build, .Register, .Voices, then .Roles (see README.md). All are safe to rerun.
/// The Corellian Corvette is the component, material and data donor: both ships share hull center, guns and textures.
/// </summary>
public static class SunderedHeartBuilder
{
    private const string NAME = "SunderedHeart";
    private const string MOUNTS = "Tools/Blender/SunderedHeart/Mounts.json";
    private const string MODEL = "Assets/Art/Models/RebellionShips/SunderedHeart/SunderedHeart.fbx";
    private const string MATERIAL = "Assets/Art/Materials/Models/RebellionShips/SunderedHeart/SunderedHeart_Hull.mat";
    private const string TEXTURES = "Assets/Art/Textures/Models/RebellionShips/SunderedHeart";
    private const string VISUAL = "Assets/Prefabs/Models/Ships/Rebellion/Models/SunderedHeart.prefab";
    private const string VIEW = "Assets/Prefabs/Models/Ships/Rebellion/View/SunderedHeartShipView.prefab";
    private const string DATA = "Assets/Settings/Data/Ship/Rebellion/SunderedHeartShipData.asset";
    private const string WRECK = "Assets/Prefabs/Models/Wrecks/SunderedHeartWreckView.prefab";
    private const string WRECK_DATA = "Assets/Settings/Data/Models/Wrecks/Rebellion/SunderedHeartWreckData.asset";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/SunderedHeartReinforcementView.prefab";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/ShipIcon/Rebellion/SunderedHeartIcon.png";
    private const string FACTION = "Assets/Settings/Data/Factions/Rebellion/RebellionFaction.asset";
    private const string UNIT_GROUP = "RebellionUnitViews";

    private const string DONOR_MATERIAL = "Assets/Art/Materials/Models/RebellionShips/CorellianCorvette/CorellianCorvette_Hull.mat";
    private const string DONOR_VIEW = "Assets/Prefabs/Models/Ships/Rebellion/View/CorellianCorvetteShipView.prefab";
    private const string DONOR_VISUAL_CHILD = "CorellianCorvette";
    private const string DONOR_DATA = "Assets/Settings/Data/Ship/Rebellion/CorellianCorvetteShipData.asset";
    private const string DONOR_WRECK_DATA = "Assets/Settings/Data/Models/Wrecks/Rebellion/CorellianCorvetteWreckData.asset";
    private const string DONOR_PREVIEW = "Assets/Prefabs/Ui/Reinforcement/CorellianCorvetteReinforcementView.prefab";

    private const float RING_VISIBLE_FRACTION = 1038f / 1254f;
    private const float RING_MARGIN = 1.15f;
    // Guns with their own place on this hull; the others keep the donor's place, moved with the hull center.
    private static readonly int[] SIDE_LASERS = { 2, 5, 6, 7 };
    // The donor lifts its point defense this far above the side laser it shares a mount with.
    private const float POINT_DEFENSE_LIFT = 0.1f;

    // Four large outrigger nozzles, mirrored: center and diameter of their rim, measured on the converted mesh. The source's
    // engine markers sit beside them. The twelve small nozzles (0.5 wide) get no glow of their own.
    private static readonly Vector3 POD_NOZZLE = new Vector3(4.231f, 0.886f, -8.578f);
    private const float POD_NOZZLE_WIDTH = 1.28f;
    // The donor's discs against their 1.11 rims; trail width by the engine trail guide.
    private const float DISC_PER_NOZZLE = 1.17f, PLUME_PER_NOZZLE = 0.9f;

    // Source: Sundered_Heart 1,800 hull, 1,000 shields, 30 regeneration (the corvette has 15).
    private const float HULL = 1800f, SHIELDS = 1000f, SHIELD_REGEN_MULTIPLIER = 2f;
    // The source hero flies and turns at twice the corvette's rate. Project corvettes keep to 50-55, so he leads them by
    // less; the engine boost ability is still to come and adds to this.
    private const float SPEED = 65f, ROTATION_SPEED = 75f;
    // Price and build time of the source skirmish unit; population of the corvette, as in the source.
    private const int PRICE = 3000, BUILD_TIME = 30, CAPACITY = 3, LEVEL = 2;
    private const string DISPLAY_NAME = "Sundered Heart";
    private const string FULL_NAME = "Sundered Heart / Captain Antilles";
    private const string ROLE = "Hero corvette / Anti-fighter";
    private const string VOICE_SET = "Antilles";
    private const string VOICE_PEER = "Assets/Audio/Voices/UnitDialogue/Rebellion/Corvette/U000_COR0101_ENG.wav";
    private static readonly string[] VOICE_ACTIONS = { "selection", "move", "attack", "alarm" };
    // Share of the icon left free on each side.
    private const float ICON_MARGIN = 0.075f;

    // ---------- Art ----------

    /// <summary>Material, model import and the geometry-only prefab.</summary>
    public static string Art()
    {
        RequireEditMode();
        AssetDatabase.Refresh();
        EnsureFolder(Folder(MATERIAL));
        EnsureFolder(TEXTURES); // only the AO map: Tools/ShipAo expects the folder
        var material = AssetDatabase.LoadAssetAtPath<Material>(MATERIAL);
        if (material == null)
        {
            // Same textures as the corvette. The AO map belongs to the corvette's mesh; Tools/ShipAo bakes this hull's own.
            material = new Material(AssetDatabase.LoadAssetAtPath<Material>(DONOR_MATERIAL));
            material.SetTexture("_OcclusionMap", null);
            AssetDatabase.CreateAsset(material, MATERIAL);
        }

        var model = (ModelImporter)AssetImporter.GetAtPath(MODEL);
        model.globalScale = 1f;
        model.importAnimation = model.importCameras = model.importLights = false;
        model.isReadable = true;
        model.weldVertices = false;
        model.meshCompression = ModelImporterMeshCompression.Off;
        model.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        model.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), material.name), material);
        model.SaveAndReimport();

        JObject mounts = Mounts();
        var root = new GameObject(NAME);
        try
        {
            PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(MODEL), root.transform);
            MeshRenderer hull = root.GetComponentsInChildren<MeshRenderer>(true).Single();
            int triangles = hull.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3;
            Bounds bounds = BoundsOf(Points(root.transform, hull));
            if (triangles != (int)mounts["triangles"]) throw new InvalidOperationException($"{triangles} triangles");
            if ((bounds.size - Vector(mounts["size"])).magnitude > 0.01f || bounds.center.magnitude > 0.01f)
                throw new InvalidOperationException($"Hull bounds {bounds.center:F3} {bounds.size:F3}, expected {mounts["size"]}");
            if (hull.sharedMaterials.Single() != material) throw new InvalidOperationException("Material was not remapped.");
            // Damage marks keep the donor's world size (HullDamageMarkScaleTool: proportional to the hull radius).
            var donor = AssetDatabase.LoadAssetAtPath<Material>(DONOR_MATERIAL);
            GameObject donorView = AssetDatabase.LoadAssetAtPath<GameObject>(DONOR_VIEW);
            float donorRadius = donorView.GetComponentsInChildren<MeshRenderer>(true).Single(r => r.enabled && r.sharedMaterial == donor).bounds.extents.magnitude;
            material.SetFloat(UnitLightsHullPairing.MARK_SCALE_PROPERTY,
                donor.GetFloat(UnitLightsHullPairing.MARK_SCALE_PROPERTY) * bounds.extents.magnitude / donorRadius);
            EditorUtility.SetDirty(material);
            PrefabUtility.SaveAsPrefabAsset(root, VISUAL);
            AssetDatabase.SaveAssetIfDirty(material);
            return $"{triangles} triangles, size {bounds.size:F3}";
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    // ---------- Gameplay view, data, wreck, preview, icon ----------

    public static string Build()
    {
        RequireEditMode();
        foreach (string path in new[] { DATA, WRECK_DATA, ICON }) EnsureFolder(Folder(path));
        string summary = BuildView(out Vector3[] nozzles, out float[] widths);
        ShipEnginePlumeSetup.Apply(VIEW, nozzles, widths);
        summary += "\n" + ShipEngineGlowSetup.Apply(VIEW);
        ShipWreckBuilder.Build(VIEW);
        summary += "\n" + BuildData();
        BuildPreview();
        RenderIcon();
        AssetDatabase.SaveAssets();
        return summary;
    }

    private static string BuildView(out Vector3[] nozzles, out float[] widths)
    {
        CopyPrefab(DONOR_VIEW, VIEW);
        JObject mounts = Mounts();
        Vector3 shift = Vector(mounts["corvetteCenter"]);
        JToken sockets = mounts["sockets"];
        GameObject root = PrefabUtility.LoadPrefabContents(VIEW);
        try
        {
            root.name = NAME + "ShipView";
            var body = (Transform)Config(root, "ShipMoveComponent").FindProperty("bodyTransform").objectReferenceValue;
            float donorScale = body.lossyScale.x;
            Object.DestroyImmediate(body.Find(DONOR_VISUAL_CHILD).gameObject);

            // The pivot goes to scale 1; its children keep their world size and move with the central hull.
            Transform[] children = body.Cast<Transform>().ToArray();
            Vector3[] places = children.Select(child => child.position).ToArray();
            body.localScale = Vector3.one;
            for (int i = 0; i < children.Length; i++)
            {
                children[i].localScale *= donorScale;
                children[i].position = places[i] + shift;
            }

            var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL), body);
            visual.transform.SetAsFirstSibling();
            MeshRenderer hull = visual.GetComponentsInChildren<MeshRenderer>(true).Single();
            Vector3[] points = Points(root.transform, hull);
            Bounds bounds = BoundsOf(points);

            var health = root.GetComponentsInChildren<HealthComponent>(true).Single();
            HardPoint[] units = health.ShipUnits.ToArray();
            WeaponHardPoint[] weapons = units.OfType<WeaponHardPoint>().ToArray();
            WeaponHardPoint[] defense = weapons.Where(w => w.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense")).ToArray();
            if (units.Length != 12 || weapons.Length != 10 || defense.Length != 2)
                throw new InvalidOperationException("The corvette donor changed: expected 8 lasers, 2 point defense, engine, generator.");
            foreach (int index in SIDE_LASERS)
                units[index].transform.position = Vector(sockets["MuzzleA_0" + index]);
            defense[0].transform.position = units[5].transform.position + Vector3.up * POINT_DEFENSE_LIFT;
            defense[1].transform.position = units[7].transform.position + Vector3.up * POINT_DEFENSE_LIFT;
            foreach (HardPoint unit in units)
            {
                var config = new SerializedObject(unit);
                var anchor = (Transform)config.FindProperty("destroyedVfxAnchor").objectReferenceValue;
                Vector3 position = unit.transform.position;
                anchor.position = points.OrderBy(point => (point - position).sqrMagnitude).First();
            }

            // Each outrigger engine gets the donor's pair of glow discs.
            Transform[] discs = body.Cast<Transform>().Where(t => t.name == "EngineGlowDisc_01" || t.name == "EngineGlowDisc_01b").ToArray();
            if (discs.Length != 2) throw new InvalidOperationException("Expected the donor's disc pair EngineGlowDisc_01 / 01b.");
            Vector3[] pods = Pods();
            for (int i = 0; i < pods.Length; i++)
                foreach (Transform disc in discs)
                {
                    Transform copy = Object.Instantiate(disc, body);
                    copy.name = disc.name.Replace("_01", "_Pod" + (i + 1));
                    copy.position = pods[i];
                    copy.localScale = disc.localScale * (POD_NOZZLE_WIDTH * DISC_PER_NOZZLE / disc.GetComponent<MeshRenderer>().bounds.size.x);
                }

            SetReferences(Component(root, "Ship"), "explosionHullRenderers", hull);
            var shield = root.GetComponentsInChildren<Shield>(true).Single();
            shield.transform.localPosition = Vector3.zero;
            ShieldHullBaker.Bake(root.transform, shield);
            SetReferences(Component(root, "UnitRenderStateComponent"), "meshRenderers", hull, shield.GetComponent<MeshRenderer>());
            SetReferences(Component(root, "FogVisibilityComponent"), "renderers", root.GetComponentsInChildren<Renderer>(true)
                .Where(r => !(r is SpriteRenderer) && !(r is TrailRenderer)).Cast<Object>().ToArray());

            var collider = root.GetComponent<BoxCollider>();
            collider.center = bounds.center;
            collider.size = bounds.size;
            var selection = Config(root, "SelectionComponent");
            var ringRoot = (Transform)selection.FindProperty("selectionRoot").objectReferenceValue;
            var image = (SpriteRenderer)selection.FindProperty("selectedRenderer").objectReferenceValue;
            float oldRing = selection.FindProperty("ringSize").vector2Value.x;
            float ring = Mathf.Max(bounds.size.x, bounds.size.z) * RING_MARGIN / RING_VISIBLE_FRACTION / ringRoot.lossyScale.x;
            selection.FindProperty("ringSize").vector2Value = Vector2.one * ring;
            image.transform.localScale = new Vector3(image.transform.localScale.x * ring / oldRing, image.transform.localScale.y * ring / oldRing, 1f);
            Save(selection);
            ringRoot.localPosition = new Vector3(0f, bounds.min.y - 0.5f, 0f); // the donor's ring lies half a unit under its keel

            // A ship of this size may have four trails: the outriggers, the aftmost and largest nozzles.
            nozzles = pods;
            widths = Enumerable.Repeat(POD_NOZZLE_WIDTH * PLUME_PER_NOZZLE, pods.Length).ToArray();
            PrefabUtility.SaveAsPrefabAsset(root, VIEW);
            return $"hull {bounds.size:F2}, ring {ring:F1}\n" +
                   string.Join("\n", units.Select(u => $"{u.Id} {u.name} {u.transform.position:F2}")) +
                   "\npods " + string.Join(" ", pods.Select(p => p.ToString("F2")));
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static Vector3[] Pods() => new[] { new Vector2(-1f, 1f), new Vector2(1f, 1f), new Vector2(-1f, -1f), new Vector2(1f, -1f) }
        .Select(side => new Vector3(side.x * POD_NOZZLE.x, side.y * POD_NOZZLE.y, POD_NOZZLE.z)).ToArray();

    private static string BuildData()
    {
        SerializedObject wreck = CopyData(DONOR_WRECK_DATA, WRECK_DATA);
        wreck.FindProperty("prefab.m_AssetGUID").stringValue = AssetDatabase.AssetPathToGUID(WRECK);
        Save(wreck);

        SerializedObject data = CopyData(DONOR_DATA, DATA);
        float donorVision = VisionRadius(data);
        Float(data, "Hull", HULL);
        Float(data, "Shields", SHIELDS);
        Float(data, "ShieldRegenMultiplier", SHIELD_REGEN_MULTIPLIER);
        Float(data, "Speed", SPEED);
        Float(data, "RotationSpeed", ROTATION_SPEED);
        Float(data, "TurnAcceleration", ROTATION_SPEED);
        // Weaken Enemy and the engine boost wait (user 2026-12-24).
        data.FindProperty("abilities").arraySize = 0;
        data.FindProperty("<Wreck>k__BackingField").objectReferenceValue = wreck.targetObject;

        // Same measurements as the Bake Hull Heights / Bake Vision Hulls tools, for this ship only.
        GameObject view = AssetDatabase.LoadAssetAtPath<GameObject>(VIEW);
        object[] arguments = { view, data.FindProperty("<BodyRotationMaxAngle>k__BackingField").floatValue, null };
        var banked = (Bounds)typeof(ShipHullHeightBaker).GetMethod("MeasureHull", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, arguments);
        var level = (Bounds)arguments[2];
        Float(data, "HullBottom", banked.min.y);
        Float(data, "HullTop", banked.max.y);
        Float(data, "HullHalfLength", Mathf.Max(-level.min.z, level.max.z));
        Float(data, "HullHalfWidth", Mathf.Max(-level.min.x, level.max.x));
        Vector2[] vision = ShipVisionHullBaker.MeasureHull(view);
        SerializedProperty outline = data.FindProperty("visionHull");
        outline.arraySize = vision.Length;
        for (int i = 0; i < vision.Length; i++) outline.GetArrayElementAtIndex(i).vector2Value = vision[i];
        SerializedProperty radius = data.FindProperty("<NavigationRadius>k__BackingField");
        radius.floatValue *= VisionRadius(data) / donorVision;
        Save(data);
        return $"height {banked.min.y:F2}..{banked.max.y:F2}, navigation radius {radius.floatValue:F2}, outline {vision.Length}";
    }

    private static float VisionRadius(SerializedObject data)
    {
        SerializedProperty outline = data.FindProperty("visionHull");
        return Enumerable.Range(0, outline.arraySize).Max(i => outline.GetArrayElementAtIndex(i).vector2Value.magnitude);
    }

    private static void BuildPreview()
    {
        CopyPrefab(DONOR_PREVIEW, PREVIEW);
        GameObject root = PrefabUtility.LoadPrefabContents(PREVIEW);
        try
        {
            root.name = NAME + "ReinforcementView";
            root.transform.localScale = Vector3.one;
            foreach (Transform child in root.transform.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL), root.transform);
            MeshRenderer hull = visual.GetComponentsInChildren<MeshRenderer>(true).Single();
            hull.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/Vfx/Hologram.mat");
            SetReferences(Component(root, "UnitSpawnView"), "meshRenderers", hull);
            Bounds bounds = BoundsOf(Points(root.transform, hull));
            var collider = root.GetComponent<BoxCollider>();
            collider.center = bounds.center;
            collider.size = bounds.size;
            PrefabUtility.SaveAsPrefabAsset(root, PREVIEW);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    /// <summary>Camera angle, field of view and lights of ShipIconGenerator, in a preview scene. Run again after the AO bake.</summary>
    public static void RenderIcon()
    {
        File.WriteAllBytes(ICON, Render(VISUAL, Quaternion.Euler(40.76f, 125f, 0f), 512, Color.clear));
        AssetDatabase.ImportAsset(ICON, ImportAssetOptions.ForceUpdate);
        var importer = (TextureImporter)AssetImporter.GetAtPath(ICON);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.sRGBTexture = true;
        importer.SaveAndReimport();
    }

    /// <summary>A PNG of a prefab for review: --args '["prefab", "pitch", "yaw", "output.png"]'.</summary>
    public static string Shot(string prefab, string pitch, string yaw, string output)
    {
        File.WriteAllBytes(output, Render(prefab, Quaternion.Euler(float.Parse(pitch), float.Parse(yaw), 0f), 900, new Color(0.08f, 0.09f, 0.12f, 1f)));
        return output;
    }

    private static byte[] Render(string prefab, Quaternion rotation, int size, Color background)
    {
        AmbientMode ambientMode = RenderSettings.ambientMode;
        Color ambientLight = RenderSettings.ambientLight;
        var scene = EditorSceneManager.NewPreviewScene();
        var target = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32);
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        try
        {
            var ship = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(prefab), scene);
            Vector3[] points = ship.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled).SelectMany(r => Points(ship.transform, r)).ToArray();
            Camera camera = AddToScene<Camera>("IconCamera", scene);
            camera.scene = scene;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = background;
            camera.fieldOfView = 60f;
            camera.aspect = 1f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 1000f;
            camera.transform.rotation = rotation;
            camera.targetTexture = target;
            Frame(camera, points);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.48f, 0.50f, 0.55f);
            AddLight(scene, 1.4f, new Color(1f, 0.98f, 0.94f), Quaternion.Euler(45f, 35f, 0f));
            AddLight(scene, 0.7f, new Color(0.75f, 0.85f, 1f), Quaternion.Euler(-15f, -135f, 0f));
            camera.Render();
            RenderTexture.active = target;
            texture.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            camera.targetTexture = null;
            return texture.EncodeToPNG();
        }
        finally
        {
            RenderSettings.ambientMode = ambientMode;
            RenderSettings.ambientLight = ambientLight;
            RenderTexture.active = null;
            EditorSceneManager.ClosePreviewScene(scene);
            Object.DestroyImmediate(target);
            Object.DestroyImmediate(texture);
        }
    }

    /// <summary>Centers the projected hull and fills the picture up to ICON_MARGIN.</summary>
    private static void Frame(Camera camera, Vector3[] points)
    {
        Bounds bounds = BoundsOf(points);
        Transform view = camera.transform;
        float distance = bounds.extents.magnitude * 3f;
        view.position = bounds.center - view.forward * distance;
        for (int i = 0; i < 12; i++)
        {
            Bounds seen = BoundsOf(points.Select(camera.WorldToViewportPoint).Select(p => new Vector3(p.x, p.y, 0f)).ToArray());
            float height = 2f * distance * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            view.position += (view.right * (seen.center.x - 0.5f) + view.up * (seen.center.y - 0.5f)) * height;
            float closer = distance * (1f - Mathf.Max(seen.size.x, seen.size.y) / (1f - 2f * ICON_MARGIN));
            view.position += view.forward * closer;
            distance -= closer;
        }
    }

    private static void AddLight(UnityEngine.SceneManagement.Scene scene, float intensity, Color color, Quaternion rotation)
    {
        Light light = AddToScene<Light>("IconLight", scene);
        light.type = LightType.Directional;
        light.intensity = intensity;
        light.color = color;
        light.transform.rotation = rotation;
    }

    private static T AddToScene<T>(string name, UnityEngine.SceneManagement.Scene scene) where T : Component
    {
        var gameObject = new GameObject(name);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(gameObject, scene);
        return gameObject.AddComponent<T>();
    }

    // ---------- Registration ----------

    public static string Register()
    {
        RequireEditMode();
        const int TYPE = (int)KnownShips.SUNDERED_HEART;
        var icon = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
        if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(icon, out string iconGuid, out long localId))
            throw new InvalidOperationException("Missing icon sprite " + ICON);
        string iconKey = iconGuid + ":" + localId;

        var settings = AddressableAssetSettingsDefaultObject.Settings;
        void Address(string path, string group, string address)
        {
            var owner = settings.FindGroup(group);
            settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(path), owner).address = address;
            EditorUtility.SetDirty(owner);
        }
        Address(VIEW, UNIT_GROUP, NAME + "ShipView");
        Address(PREVIEW, UNIT_GROUP, NAME + "ReinforcementView");
        Address(WRECK, UNIT_GROUP, NAME + "WreckView");
        Address(DATA, "Data", NAME + "ShipData");
        Address(ICON, "SharedIcons", ICON);
        EditorUtility.SetDirty(settings.FindGroup("View")); // ShipWreckBuilder put the wreck there first
        EditorUtility.SetDirty(settings);

        var mapping = Load("Assets/Settings/AssetMappingData.asset");
        foreach (string path in new[] { VIEW, DATA })
            Entry(mapping.FindProperty("assetMappings.keyValue"), Path.GetFileNameWithoutExtension(path))
                .FindPropertyRelative("m_AssetGUID").stringValue = AssetDatabase.AssetPathToGUID(path);
        Save(mapping);

        var ships = Load("Assets/Settings/Data/Ship/Shared/ShipsData.asset");
        Entry(ships.FindProperty("shipsData.keyValue"), TYPE).FindPropertyRelative("m_AssetGUID").stringValue = AssetDatabase.AssetPathToGUID(DATA);
        Save(ships);

        var ui = Load("Assets/Settings/Data/Models/ShipUi/ShipUiData.asset");
        Entry(ui.FindProperty("shipIconWrapper.keyValue"), TYPE).objectReferenceValue = icon;
        Save(ui);

        var tooltip = Load("Assets/Settings/Data/Tooltip/TooltipIconData.asset");
        SerializedProperty icons = tooltip.FindProperty("icons");
        int index = Enumerable.Range(0, icons.arraySize)
            .Where(i => icons.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue == iconKey).DefaultIfEmpty(-1).First();
        if (index < 0) index = icons.arraySize++;
        icons.GetArrayElementAtIndex(index).FindPropertyRelative("key").stringValue = iconKey;
        icons.GetArrayElementAtIndex(index).FindPropertyRelative("sprite").objectReferenceValue = icon;
        Save(tooltip);

        var reinforcement = Load("Assets/Settings/Data/Reinforcement/ReinforcementData.asset");
        Entry(reinforcement.FindProperty("spawnShipWrapper.keyValue"), TYPE).FindPropertyRelative("m_AssetGUID").stringValue =
            AssetDatabase.AssetPathToGUID(PREVIEW);
        Save(reinforcement);

        // Engine, alarm and explosion sounds of the corvette; Voices adds the captain's lines.
        var audio = Load("Assets/Settings/Data/Models/Audio/ShipSfxData.asset");
        CloneRow(audio.FindProperty("ships.keyValue"), (int)KnownShips.CORELLIAN_CORVETTE, TYPE);
        Save(audio);

        var faction = Load(FACTION);
        SerializedProperty unit = Entry(faction.FindProperty("ships.keyValue"), TYPE);
        unit.FindPropertyRelative("displayName").stringValue = DISPLAY_NAME;
        unit.FindPropertyRelative("<Name>k__BackingField").stringValue = FULL_NAME;
        unit.FindPropertyRelative("role").stringValue = ROLE;
        unit.FindPropertyRelative("description").stringValue = string.Empty; // as every current roster entry
        unit.FindPropertyRelative("iconKey").stringValue = iconKey;
        unit.FindPropertyRelative("<Icon>k__BackingField").objectReferenceValue = icon;
        unit.FindPropertyRelative("isHero").boolValue = true;
        unit.FindPropertyRelative("isUnique").boolValue = false;
        unit.FindPropertyRelative("<MaxCount>k__BackingField").intValue = 1;
        unit.FindPropertyRelative("<AvailableLevel>k__BackingField").intValue = LEVEL;
        unit.FindPropertyRelative("<Price>k__BackingField").intValue = PRICE;
        unit.FindPropertyRelative("<BuildTime>k__BackingField").intValue = BUILD_TIME;
        unit.FindPropertyRelative("<UnitCapacity>k__BackingField").intValue = CAPACITY;
        Save(faction);

        // Hero ships hold a job, so the AI's fleet plan buys them first. Same job as the corvette: screen.
        var jobs = Load("Assets/Settings/Data/AI/FleetJobs/RebellionFleetJobs.asset");
        SerializedProperty entries = jobs.FindProperty("entries");
        int job = Enumerable.Range(0, entries.arraySize)
            .Where(i => entries.GetArrayElementAtIndex(i).FindPropertyRelative("ship").intValue == TYPE).DefaultIfEmpty(-1).First();
        if (job < 0) job = entries.arraySize++;
        SerializedProperty fleetJob = entries.GetArrayElementAtIndex(job);
        fleetJob.FindPropertyRelative("job").intValue = (int)FleetJob.Screen;
        fleetJob.FindPropertyRelative("grade").intValue = (int)FleetJobGrade.Quality;
        fleetJob.FindPropertyRelative("ship").intValue = TYPE;
        fleetJob.FindPropertyRelative("squadron").intValue = 0;
        Save(jobs);
        AssetDatabase.SaveAssets();
        string sync = ShipReinforcementPreviewSync.Sync(KnownShips.SUNDERED_HEART, AssetDatabase.LoadAssetAtPath<GameObject>(VIEW));
        return $"Registered {NAME} {TYPE}; preview sync: {sync}";
    }

    /// <summary>
    /// Captain Antilles' lines (StageVoices.py) for this ship, as the Antilles set of UnitDialogueManifest.json lists them.
    /// Needs the sound row of <see cref="Register"/>.
    /// </summary>
    public static string Voices()
    {
        RequireEditMode();
        AssetDatabase.Refresh();
        JToken actions = JObject.Parse(File.ReadAllText("Tools/Audio/UnitDialogueManifest.json"))["sets"]
            .Single(set => (string)set["name"] == VOICE_SET)["actions"];
        var peer = (AudioImporter)AssetImporter.GetAtPath(VOICE_PEER);
        string[] own = VOICE_ACTIONS.SelectMany(action => actions[action].Values<string>()).Where(path => path.Contains("/" + VOICE_SET + "/")).ToArray();
        foreach (string path in own)
        {
            var importer = (AudioImporter)AssetImporter.GetAtPath(path);
            importer.defaultSampleSettings = peer.defaultSampleSettings;
            importer.forceToMono = peer.forceToMono;
            importer.loadInBackground = peer.loadInBackground;
            importer.ambisonic = peer.ambisonic;
            importer.SaveAndReimport();
        }

        const int TYPE = (int)KnownShips.SUNDERED_HEART;
        var audio = Load("Assets/Settings/Data/Models/Audio/ShipSfxData.asset");
        SerializedProperty rows = audio.FindProperty("shipVoices.keyValue");
        CloneRow(rows, (int)KnownShips.CORELLIAN_CORVETTE, TYPE);
        SerializedProperty voices = Entry(rows, TYPE);
        foreach (string action in VOICE_ACTIONS)
        {
            string[] clips = actions[action].Values<string>().ToArray();
            SerializedProperty array = voices.FindPropertyRelative(action + ".array");
            array.arraySize = clips.Length;
            for (int i = 0; i < clips.Length; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = Clip(clips[i]);
        }
        // Heroes announce themselves with their first selection line (as Bossk and IG-88).
        Entry(audio.FindProperty("ships.keyValue"), TYPE).FindPropertyRelative("ready").objectReferenceValue = Clip((string)actions["selection"][0]);
        Save(audio);
        AssetDatabase.SaveAssetIfDirty(audio.targetObject);
        return $"{own.Length} own clips; " + string.Join(", ", VOICE_ACTIONS.Select(action => action + " " + actions[action].Count()));
    }

    private static AudioClip Clip(string path)
    {
        var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        return clip != null ? clip : throw new FileNotFoundException(path);
    }

    /// <summary>
    /// Role flags from the shared rules. Needs the registered roster entry. The hero is the third Rebel corvette, so the rules
    /// now compare the Corellian Corvette inside its own faction and its flags change too.
    /// </summary>
    public static string Roles()
    {
        RequireEditMode();
        List<ShipRoleEntry> roster = ShipRoleRoster.Load();
        var weapons = AssetDatabase.LoadAssetAtPath<WeaponsData>("Assets/Settings/Data/Models/Weapon/WeaponsData.asset");
        return string.Join("; ", new[] { DATA, DONOR_DATA }.Select(path =>
        {
            ShipRoleEntry own = roster.Single(entry => entry.IsOwner && AssetDatabase.GetAssetPath(entry.Ship) == path);
            UnitRole roles = ShipRoleRules.Propose(own, ShipRoleRoster.ClassMates(roster, own), weapons);
            SerializedObject data = Load(path);
            data.FindProperty("roles").intValue = (int)roles;
            Save(data);
            AssetDatabase.SaveAssetIfDirty(data.targetObject);
            return own.Ship.name + ": " + roles;
        }));
    }

    // ---------- Helpers ----------

    private static void RequireEditMode()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode required.");
    }

    private static JObject Mounts() => JObject.Parse(File.ReadAllText(MOUNTS));
    private static Vector3 Vector(JToken row) => new Vector3((float)row[0], (float)row[1], (float)row[2]);
    private static string Folder(string path) => Path.GetDirectoryName(path).Replace('\\', '/');

    private static Vector3[] Points(Transform space, MeshRenderer renderer) => renderer.GetComponent<MeshFilter>().sharedMesh.vertices
        .Select(vertex => space.InverseTransformPoint(renderer.transform.TransformPoint(vertex))).ToArray();

    private static Bounds BoundsOf(Vector3[] points)
    {
        var bounds = new Bounds(points[0], Vector3.zero);
        foreach (Vector3 point in points) bounds.Encapsulate(point);
        return bounds;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        EnsureFolder(Folder(path));
        AssetDatabase.CreateFolder(Folder(path), Path.GetFileName(path));
    }

    /// <summary>A rerun overwrites the target in place, so its GUID and every registration stay valid.</summary>
    private static void CopyPrefab(string source, string target)
    {
        if (!File.Exists(target))
        {
            if (!AssetDatabase.CopyAsset(source, target)) throw new InvalidOperationException($"CopyAsset failed: {target}");
            return;
        }
        GameObject donor = PrefabUtility.LoadPrefabContents(source);
        try { PrefabUtility.SaveAsPrefabAsset(donor, target); }
        finally { PrefabUtility.UnloadPrefabContents(donor); }
    }

    private static SerializedObject CopyData(string source, string target)
    {
        var existing = AssetDatabase.LoadAssetAtPath<ScriptableObject>(target);
        if (existing == null)
        {
            if (!AssetDatabase.CopyAsset(source, target)) throw new InvalidOperationException($"CopyAsset failed: {target}");
            existing = AssetDatabase.LoadAssetAtPath<ScriptableObject>(target);
        }
        else
            EditorUtility.CopySerialized(AssetDatabase.LoadAssetAtPath<ScriptableObject>(source), existing);
        existing.name = Path.GetFileNameWithoutExtension(target);
        return new SerializedObject(existing);
    }

    private static void Float(SerializedObject data, string name, float value) =>
        data.FindProperty($"<{name}>k__BackingField").floatValue = value;

    private static MonoBehaviour Component(GameObject root, string typeName) =>
        root.GetComponentsInChildren<MonoBehaviour>(true).Single(c => c != null && c.GetType().Name == typeName);

    private static SerializedObject Config(GameObject root, string typeName) => new SerializedObject(Component(root, typeName));

    private static void SetReferences(Object target, string field, params Object[] values)
    {
        var config = new SerializedObject(target);
        SerializedProperty array = config.FindProperty(field);
        array.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        Save(config);
    }

    private static void CloneRow(SerializedProperty array, int source, int target)
    {
        int Find(int key) => Enumerable.Range(0, array.arraySize)
            .Where(i => array.GetArrayElementAtIndex(i).FindPropertyRelative("key").intValue == key).DefaultIfEmpty(-1).First();
        if (Find(target) >= 0) return;
        int donor = Find(source);
        array.InsertArrayElementAtIndex(donor);
        array.GetArrayElementAtIndex(donor + 1).FindPropertyRelative("key").intValue = target;
    }

    private static SerializedProperty Entry(SerializedProperty array, object key)
    {
        for (int i = 0; i < array.arraySize; i++)
        {
            SerializedProperty row = array.GetArrayElementAtIndex(i);
            SerializedProperty k = row.FindPropertyRelative("key");
            if (key is int n ? k.intValue == n : k.stringValue == (string)key) return row.FindPropertyRelative("value");
        }
        int index = array.arraySize++;
        SerializedProperty entry = array.GetArrayElementAtIndex(index);
        if (key is int number) entry.FindPropertyRelative("key").intValue = number;
        else entry.FindPropertyRelative("key").stringValue = (string)key;
        return entry.FindPropertyRelative("value");
    }

    private static SerializedObject Load(string path) => new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(path));

    private static void Save(SerializedObject data)
    {
        data.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(data.targetObject);
        // DictionaryWrapper caches its dictionary; clear it so the next read reflects the serialized rows.
        foreach (var field in data.targetObject.GetType()
                     .GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                     .Where(f => f.FieldType.IsGenericType &&
                                 f.FieldType.GetGenericTypeDefinition() == typeof(Utilities.ScriptUtils.EditorSerialization.DictionaryWrapper<,>)))
        {
            var dictionary = field.FieldType.GetField("dictionary", BindingFlags.Instance | BindingFlags.NonPublic);
            object wrapper = field.GetValue(data.targetObject);
            if (dictionary != null && wrapper != null) dictionary.SetValue(wrapper, null);
        }
    }
}
