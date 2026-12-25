using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Editor;
using EmpireAtWar.Editor.Rendering;
using EmpireAtWar.Editor.Ship;
using EmpireAtWar.Game.Content;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>
/// Builds and registers the Pirate Interceptor Frigate (ShipType 500) from the converted FBX and textures.
/// Entries, in order: InterceptorFrigateBuilder.BuildArt, .Build, .Register. All of them can run again. See README.md.
/// .ApplyArmament writes only the guns, loadout and radar into the saved view and data, and keeps their GUIDs;
/// .ApplyStats does the same for hull, shields, speed and the damage multiplier.
/// </summary>
public static class InterceptorFrigateBuilder
{
    private const string NAME = "InterceptorFrigate";
    private const int SHIP_TYPE = 500;
    private const string MODEL = "Assets/Art/Models/PirateShips/InterceptorFrigate/InterceptorFrigate.fbx";
    private const string TEXTURES = "Assets/Art/Textures/Models/PirateShips/InterceptorFrigate";
    private const string MATERIALS = "Assets/Art/Materials/Models/PirateShips/InterceptorFrigate";
    private const string SHIPS = "Assets/Prefabs/Models/Ships/Pirate/";
    private const string VISUAL = SHIPS + "Models/InterceptorFrigate.prefab";
    private const string VIEW = SHIPS + "View/InterceptorFrigateShipView.prefab";
    private const string DATA = "Assets/Settings/Data/Ship/Pirate/InterceptorFrigateShipData.asset";
    private const string WRECK_DATA = "Assets/Settings/Data/Models/Wrecks/Pirate/InterceptorFrigateWreckData.asset";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/InterceptorFrigateReinforcementView.prefab";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/ShipIcon/Pirate/InterceptorFrigateIcon.png";
    private const string UNIT_GROUP = "View";
    private const string DONOR_VIEW = "Assets/Prefabs/Models/Ships/Rebellion/View/CD273ShipView.prefab";
    private const string DONOR_DATA = "Assets/Settings/Data/Ship/Rebellion/CD273ShipData.asset";
    private const string DONOR_WRECK = "Assets/Settings/Data/Models/Wrecks/Rebellion/CD273WreckData.asset";
    private const string DONOR_PREVIEW = "Assets/Prefabs/Ui/Reinforcement/CD273ReinforcementView.prefab";
    // The source unit uses the Nebulon-B engine loops; CD-273 has no sound rows of its own.
    private const int SOUND_DONOR = (int)KnownShips.NEBULON_B;
    // Vanilla puts it above the Nebulon-B (273 against 209 units; 63 in this project). Kept under that hull and the heavier
    // Interceptor IV (63), and just above CD-273 (53), because this is a cheaper frigate.
    private const float LENGTH = 58f;
    private const string WORK = "Temp/BlenderConversion/InterceptorFrigate/";
    private const string SHIP_LIT = "EmpireAtWar/Ship Lit";
    private const float RING_VISIBLE_FRACTION = 1038f / 1254f;
    private const float RING_MARGIN = 1.15f;

    // Hull, shields and damage are the user's values (2026-12-23); vanilla has 3,200 / 700.
    private const float HULL = 6000f, SHIELDS = 3000f, SPEED = 45f, WEAPON_DAMAGE_MULTIPLIER = 2f;
    // Medium guns: WeaponTaxonomyTests bans heavy turbolasers on frigates. Same gun as on the Interceptor IV.
    private static readonly WeaponType TURBOLASER = EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumQuadTurbolaser");
    // Two point defense lasers (user, 2026-12-23) on the flat shoulders beside the engine block: the other guns sit at the
    // bow and on the wings. They follow torpedo, turbolasers, engines and generator in ShipUnits.
    private const int FIRST_POINT_DEFENSE_ID = 5;
    private static readonly (string Name, Vector3 Position)[] POINT_DEFENSE =
    {
        ("PointDefenseLeft", new Vector3(-5f, 3.5f, -16f)), ("PointDefenseRight", new Vector3(5f, 3.5f, -16f))
    };
    // Longest weapon range (Medium Quad Turbolaser, 776.25) x 1.16, as Nebulon-B and Pelta with the same reach.
    private const float RADAR_RANGE = 900f;
    private const string REGEN_TIERS = "Assets/Settings/Data/Ship/Republic/RepublicShipShieldRegenTiersData.asset";

    // ---------- Art ----------

    public static string BuildArt()
    {
        RequireEditMode();
        EnsureFolder(Path.GetDirectoryName(MODEL).Replace('\\', '/'));
        EnsureFolder(TEXTURES);
        EnsureFolder(MATERIALS);
        File.Copy(WORK + NAME + ".fbx", MODEL, true);
        foreach (string png in Directory.GetFiles(WORK + "Textures", "*.png"))
            File.Copy(png, TEXTURES + "/" + Path.GetFileName(png), true);
        AssetDatabase.Refresh();
        EnsureFolder(SHIPS + "Models");
        EnsureFolder(SHIPS + "View");
        ImportTexture("InterceptorFrigate_Hull");
        ImportTexture("InterceptorFrigate_Hull_TeamMask", linear: true);
        ImportTexture("InterceptorFrigate_Hull_Normal", normal: true);
        ImportTexture("InterceptorFrigate_Girders", cutout: true);
        ImportTexture("InterceptorFrigate_Window");

        Material hull = LoadMaterial("InterceptorFrigate_Hull", SHIP_LIT);
        hull.SetTexture("_BaseMap", Texture("InterceptorFrigate_Hull"));
        hull.SetTexture("_BumpMap", Texture("InterceptorFrigate_Hull_Normal"));
        hull.EnableKeyword("_NORMALMAP");
        // Source alpha marks the painted panels; the rust in the albedo is not paint, so no hue livery.
        hull.SetTexture("_TeamMaskMap", Texture("InterceptorFrigate_Hull_TeamMask"));
        hull.SetFloat("_TeamMaskStrength", 1f);
        hull.SetFloat("_TeamLiveryStrength", 0f);
        hull.SetFloat("_Smoothness", 0.25f);
        hull.SetFloat("_Metallic", 0.1f);

        // Source MeshAlpha.fx girder lattice: Ship Lit has no alpha clipping, so URP Lit cuts it out.
        Material girders = LoadMaterial("InterceptorFrigate_Girders", "Universal Render Pipeline/Lit");
        girders.SetTexture("_BaseMap", Texture("InterceptorFrigate_Girders"));
        girders.SetFloat("_AlphaClip", 1f);
        girders.SetFloat("_Cutoff", 0.4f);
        girders.SetFloat("_Cull", (float)CullMode.Off);
        girders.SetFloat("_Smoothness", 0.25f);
        girders.EnableKeyword("_ALPHATEST_ON");
        girders.SetOverrideTag("RenderType", "TransparentCutout");
        girders.renderQueue = (int)RenderQueue.AlphaTest;

        Material window = LoadMaterial("InterceptorFrigate_Window", UnitLightsSetup.OVERLAY_SHADER_NAME);
        window.SetTexture("_BaseMap", Texture("InterceptorFrigate_Window"));
        window.SetColor("_BaseColor", Color.white * WINDOW_BRIGHTNESS + new Color(0f, 0f, 0f, 1f - WINDOW_BRIGHTNESS));
        window.SetFloat("_UseTextureAlpha", 0f);
        window.SetFloat("_SurfaceOffset", 0.0015f * LENGTH * 0.5f);
        window.SetFloat("_ViewPull", 0.00002f);
        window.SetFloat("_HullDamageMarkScale", hull.GetFloat("_HullDamageMarkScale"));
        window.SetFloat("_HullDamageOpacityScale", hull.GetFloat("_HullDamageOpacityScale"));

        var model = (ModelImporter)AssetImporter.GetAtPath(MODEL);
        model.globalScale = 1f;
        model.preserveHierarchy = true;
        model.importAnimation = false;
        model.isReadable = true;
        model.weldVertices = false;
        model.meshCompression = ModelImporterMeshCompression.Off;
        model.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        foreach (Material material in new[] { hull, girders, window })
        {
            EditorUtility.SetDirty(material);
            model.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), material.name), material);
        }
        AssetDatabase.SaveAssets();
        model.SaveAndReimport();
        return BuildVisual();
    }

    private const float WINDOW_BRIGHTNESS = 1.3f;

    private static void ImportTexture(string stem, bool normal = false, bool linear = false, bool cutout = false)
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath($"{TEXTURES}/{stem}.png");
        importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        importer.sRGBTexture = !normal && !linear;
        importer.flipGreenChannel = normal;
        importer.alphaIsTransparency = cutout;
        importer.mipMapsPreserveCoverage = cutout;
        importer.alphaTestReferenceValue = 0.4f;
        importer.mipmapEnabled = true;
        importer.SaveAndReimport();
    }

    private static Material LoadMaterial(string name, string shader)
    {
        string path = $"{MATERIALS}/{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null)
        {
            material.shader = Shader.Find(shader);
            return material;
        }
        material = new Material(Shader.Find(shader));
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    private static Texture2D Texture(string stem)
    {
        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TEXTURES}/{stem}.png");
        if (texture == null) throw new InvalidOperationException("Missing staged texture " + stem);
        return texture;
    }

    // Source damage decals, shadow volume and collision hull: kept in the FBX, dropped from every prefab.
    private static readonly string[] HELPERS = { "BlastFront", "BlastLeft", "BlastRight", "Shadow", "Collision" };

    private static string BuildVisual()
    {
        var root = new GameObject(NAME);
        try
        {
            var geometry = new GameObject("Geometry");
            geometry.transform.SetParent(root.transform, false);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(MODEL), geometry.transform);
            PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            foreach (MeshRenderer helper in instance.GetComponentsInChildren<MeshRenderer>(true).Where(r => HELPERS.Contains(r.name)).ToArray())
                Object.DestroyImmediate(helper.gameObject);
            Transform[] mounts = instance.GetComponentsInChildren<Transform>(true);
            float NozzleZ() => root.transform.InverseTransformPoint(Bone(mounts, "Mount_Nozzle_01").position).z;
            if (NozzleZ() > 0f) geometry.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            Bounds bounds = BoundsOf(Points(root.transform, HullRenderers(root)));
            float scale = LENGTH / bounds.size.z;
            geometry.transform.localScale = Vector3.one * scale;
            bounds = BoundsOf(Points(root.transform, HullRenderers(root)));
            geometry.transform.localPosition = -bounds.center;
            bounds = BoundsOf(Points(root.transform, HullRenderers(root)));
            if (NozzleZ() > 0f || bounds.size.y > bounds.size.z) throw new InvalidOperationException("Bow must face +Z.");
            PrefabUtility.SaveAsPrefabAsset(root, VISUAL);
            return $"visual size={bounds.size} scale={scale} mounts: " + string.Join(" ", mounts.Where(t => t.name.StartsWith("Mount_"))
                .Select(t => t.name + root.transform.InverseTransformPoint(t.position).ToString("F2")));
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    // ---------- Gameplay view ----------

    private const float NOZZLE_GLOW_DIAMETER = 2.4f;

    public static string Build()
    {
        RequireEditMode();
        EnsureFolder(Path.GetDirectoryName(DATA).Replace('\\', '/'));
        EnsureFolder(Path.GetDirectoryName(WRECK_DATA).Replace('\\', '/'));
        Bounds bounds = BuildView();
        string glow = ShipEngineGlowSetup.Apply(VIEW);
        string lamps = (string)Invoke(typeof(WeaponPowerBeaconSetup), "Apply", VIEW);
        SetHullDamageScale();
        UnitWreckVfx wreckView = ShipWreckBuilder.Build(VIEW);
        BuildWreckData(wreckView);
        BuildData();
        BuildPreview(bounds);
        AssetDatabase.SaveAssets();
        return $"view size={bounds.size} | {glow.Trim()} | {lamps} | wreck {AssetDatabase.GetAssetPath(wreckView)}";
    }

    /// <summary>HullDamageMarkScaleTool.Run for this hull only; before the wreck copies the material.</summary>
    private static void SetHullDamageScale()
    {
        UnitRenderStateComponent State(string path) =>
            AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentInChildren<UnitRenderStateComponent>(true);
        const BindingFlags CONSTANTS = BindingFlags.NonPublic | BindingFlags.Static;
        Type tool = typeof(HullDamageMarkScaleTool);
        string reference = (string)tool.GetField("REFERENCE_VIEW_PATH", CONSTANTS).GetValue(null);
        float scale = (float)tool.GetField("REFERENCE_MARK_SCALE", CONSTANTS).GetValue(null) *
            (float)Invoke(tool, "GetHullRadius", State(VIEW)) / (float)Invoke(tool, "GetHullRadius", State(reference));
        foreach (string name in new[] { "InterceptorFrigate_Hull", "InterceptorFrigate_Window" })
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>($"{MATERIALS}/{name}.mat");
            material.SetFloat("_HullDamageMarkScale", scale);
            EditorUtility.SetDirty(material);
        }
    }

    private static object Invoke(Type type, string method, params object[] arguments) =>
        type.GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, arguments);

    private static Bounds BuildView()
    {
        CopyAsset(DONOR_VIEW, VIEW);
        GameObject root = PrefabUtility.LoadPrefabContents(VIEW);
        Vector3[] nozzles;
        Bounds bounds;
        try
        {
            root.name = NAME + "ShipView";
            root.transform.localScale = Vector3.one;
            var body = (Transform)Config(root, "ShipMoveComponent").FindProperty("bodyTransform").objectReferenceValue;
            body.localPosition = Vector3.zero;
            body.localRotation = Quaternion.identity;
            body.localScale = Vector3.one;

            HardPoint[] donorPoints = root.GetComponentsInChildren<HardPoint>(true);
            var container = new GameObject("Hardpoints").transform;
            container.SetParent(root.transform, false);
            T Template<T>(Func<T, bool> match) where T : HardPoint =>
                Object.Instantiate(donorPoints.OfType<T>().First(match), container);
            WeaponHardPoint torpedo = Template<WeaponHardPoint>(p => true);
            WeaponHardPoint left = Template<WeaponHardPoint>(p => true);
            WeaponHardPoint right = Template<WeaponHardPoint>(p => true);
            HardPoint engine = Template<HardPoint>(p => p.HardPointType == HardPointType.Engines);
            HardPoint generator = Template<HardPoint>(p => p.HardPointType == HardPointType.ShieldGenerator);
            MeshRenderer discTemplate = Object.Instantiate(root.GetComponentsInChildren<MeshRenderer>(true)
                .First(r => r.name.StartsWith("EngineGlowDisc", StringComparison.Ordinal)), root.transform);

            // The alert lamps are placed again on this hull by WeaponPowerBeaconSetup.
            foreach (Transform child in body.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
            Object.DestroyImmediate(root.transform.Find("WeaponPowerBeacons").gameObject);
            Object.DestroyImmediate(root.transform.Find("lamps3export").gameObject);
            container.SetParent(body, false);

            var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL), body);
            Transform[] sockets = visual.GetComponentsInChildren<Transform>(true);
            Vector3 Mount(string name) => root.transform.InverseTransformPoint(Bone(sockets, "Mount_" + name).position);
            Vector3 Between(string a, string b) => (Mount(a) + Mount(b)) * 0.5f;
            nozzles = Enumerable.Range(1, 4).Select(i => Mount("Nozzle_0" + i)).ToArray();
            MeshRenderer[] hull = HullRenderers(visual);
            Vector3[] points = Points(root.transform, hull);
            bounds = BoundsOf(points);

            // The bow launcher covers a little more than the source 130-degree cone. The wing turbolasers fire ahead together and each
            // covers its own side; as main batteries they keep the bow on the target.
            ConfigureWeapon(torpedo, "TorpedoLauncher", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumProtonTorpedo"), -90f, 90f, false);
            ConfigureWeapon(left, "TurbolaserLeft", TURBOLASER, -135f, 30f, true);
            ConfigureWeapon(right, "TurbolaserRight", TURBOLASER, -30f, 135f, true);
            engine.name = "Engines";
            generator.name = "ShieldGenerator";
            Place(torpedo.transform, root.transform.TransformPoint(Between("FP_F-L_00", "FP_F-R_00")), root.transform);
            Place(left.transform, root.transform.TransformPoint(Between("FP_B-L_00", "FP_B-L_01")), root.transform);
            Place(right.transform, root.transform.TransformPoint(Between("FP_B-R_00", "FP_B-R_01")), root.transform);
            Vector3 engineCenter = nozzles.Aggregate(Vector3.zero, (sum, p) => sum + p) / nozzles.Length;
            Place(engine.transform, root.transform.TransformPoint(engineCenter), root.transform);
            // Neither engines nor a shield generator are hardpoints in the source: the generator sits on the raised dorsal block over the engines.
            Vector3[] dorsal = points.Where(p => p.y > bounds.max.y - 0.5f).ToArray();
            Place(generator.transform, root.transform.TransformPoint(new Vector3(0f, bounds.max.y, dorsal.Average(p => p.z))), root.transform);

            HardPoint[] all = { torpedo, left, right, engine, generator };
            for (int i = 0; i < all.Length; i++) ConfigurePoint(root.transform, all[i], points, i, all[i].HardPointType);

            // One pair of glow discs per nozzle, as on the donor.
            float discSize = Mathf.Max(discTemplate.localBounds.size.x, discTemplate.localBounds.size.y);
            for (int i = 0; i < nozzles.Length; i++)
                foreach (string suffix in new[] { "", "b" })
                {
                    MeshRenderer disc = Object.Instantiate(discTemplate, body);
                    disc.name = $"EngineGlowDisc_{i + 1:00}{suffix}";
                    disc.transform.localPosition = nozzles[i] + Vector3.back * 0.05f;
                    disc.transform.localScale = Vector3.one * (NOZZLE_GLOW_DIAMETER / discSize);
                }
            Object.DestroyImmediate(discTemplate.gameObject);

            MonoBehaviour health = Component(root, "HealthComponent");
            SetReferences(health, "<ShipUnits>k__BackingField", all);
            SetReferences(Component(root, "WeaponComponent"), "hardPoints", new Object[] { torpedo, left, right });
            MonoBehaviour bindings = Component(root, "EntityBindings");
            Object[] kept = Refs(bindings, "<Injectables>k__BackingField").Where(o => o != null && !(o is HardPoint)).ToArray();
            SetReferences(bindings, "<Injectables>k__BackingField", kept.Concat(all).ToArray());
            var bindingConfig = new SerializedObject(bindings);
            bindingConfig.FindProperty("<WeaponPowerBeacons>k__BackingField").objectReferenceValue = null;
            Save(bindingConfig);
            SetReferences(Component(root, "Ship"), "explosionHullRenderers", hull);
            var shield = (Shield)new SerializedObject(health).FindProperty("shieldView").objectReferenceValue;
            ShieldHullBaker.Bake(root.transform, shield);
            MonoBehaviour renderState = Component(root, "UnitRenderStateComponent");
            SetReferences(renderState, "meshRenderers", ShipLitSetupTool.TeamColoredRenderers(root));
            SetReferences(renderState, UnitLightsSetup.LIGHT_RENDERERS_PROPERTY, UnitLightsSetup.LightRenderers(root));
            SetReferences(Component(root, "FogVisibilityComponent"), "renderers",
                root.GetComponentsInChildren<Renderer>(true).Where(r => !(r is SpriteRenderer) && !(r is TrailRenderer)).ToArray());

            var collider = root.GetComponent<BoxCollider>();
            collider.center = bounds.center;
            collider.size = bounds.size;

            var selection = Config(root, "SelectionComponent");
            selection.FindProperty("ringSize").vector2Value =
                Vector2.one * (Mathf.Max(bounds.size.x, bounds.size.z) * RING_MARGIN / RING_VISIBLE_FRACTION);
            // The donor's anchor sat 42.6 units under its hull; keep it just below this one.
            var selectionRoot = (Transform)selection.FindProperty("selectionRoot").objectReferenceValue;
            selectionRoot.localPosition = new Vector3(0f, bounds.min.y - 5f, 0f);
            selectionRoot.localScale = Vector3.one;
            var selected = (SpriteRenderer)selection.FindProperty("selectedRenderer").objectReferenceValue;
            selected.transform.position = new Vector3(bounds.center.x, selected.transform.position.y, bounds.center.z);
            Save(selection);
            ApplyPointDefense(root);
            PrefabUtility.SaveAsPrefabAsset(root, VIEW);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
        GameObject donor = AssetDatabase.LoadAssetAtPath<GameObject>(DONOR_VIEW);
        float plume = donor.GetComponentsInChildren<TrailRenderer>(true).Average(t => t.widthMultiplier);
        ShipEnginePlumeSetup.Apply(VIEW, nozzles, nozzles.Select(_ => plume).ToArray());
        return bounds;
    }

    /// <summary>
    /// Creates or resets the point defense mounts and lists them after every other hardpoint, because damage is routed
    /// by ShipUnits index. The first turbolaser is the template; all mounts share the component setup.
    /// </summary>
    private static void ApplyPointDefense(GameObject root)
    {
        WeaponHardPoint[] saved = root.GetComponentsInChildren<WeaponHardPoint>(true);
        WeaponHardPoint template = saved.Single(p => p.name == "TurbolaserLeft");
        Vector3[] hull = Points(root.transform,
            Refs(Component(root, "Ship"), "explosionHullRenderers").Cast<MeshRenderer>().ToArray());
        var mounts = new List<Object>();
        foreach ((string name, Vector3 position) in POINT_DEFENSE)
        {
            WeaponHardPoint point = saved.SingleOrDefault(p => p.name == name);
            if (point == null) point = Object.Instantiate(template, template.transform.parent);
            ConfigureWeapon(point, name, EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense"), -180f, 180f, false);
            Place(point.transform, root.transform.TransformPoint(position), root.transform);
            ConfigurePoint(root.transform, point, hull, FIRST_POINT_DEFENSE_ID + mounts.Count, HardPointType.Weapon);
            mounts.Add(point);
        }
        foreach ((string owner, string field) in new[]
                 {
                     ("HealthComponent", "<ShipUnits>k__BackingField"), ("WeaponComponent", "hardPoints"),
                     ("EntityBindings", "<Injectables>k__BackingField")
                 })
        {
            MonoBehaviour list = Component(root, owner);
            SetReferences(list, field, Refs(list, field).Except(mounts).Concat(mounts).ToArray());
        }
    }

    private static void ConfigureWeapon(WeaponHardPoint point, string name, WeaponType type, float minYaw, float maxYaw, bool mainBattery)
    {
        point.name = name;
        var config = new SerializedObject(point);
        config.FindProperty("<WeaponType>k__BackingField").intValue = (int)type;
        config.FindProperty("yAxisRange.<Min>k__BackingField").floatValue = minYaw;
        config.FindProperty("yAxisRange.<Max>k__BackingField").floatValue = maxYaw;
        config.FindProperty("mainBattery").boolValue = mainBattery;
        Save(config);
    }

    private static void Place(Transform point, Vector3 worldPosition, Transform root)
    {
        point.position = worldPosition;
        point.rotation = root.rotation;
        point.localScale = Vector3.one;
    }

    private static void ConfigurePoint(Transform root, HardPoint point, Vector3[] hull, int id, HardPointType type)
    {
        var config = new SerializedObject(point);
        config.FindProperty("<Id>k__BackingField").intValue = id;
        config.FindProperty("<HardPointType>k__BackingField").intValue = (int)type;
        config.FindProperty("healthOverride").floatValue = 0f;
        config.FindProperty("healthWeight").floatValue = 1f;
        config.FindProperty("unlockLevel").intValue = 1;
        config.FindProperty("destroyedVfxScale").floatValue = 1f;
        var anchor = (Transform)config.FindProperty("destroyedVfxAnchor").objectReferenceValue;
        Vector3 origin = root.InverseTransformPoint(point.transform.position);
        Vector3 nearest = hull.OrderBy(vertex => (vertex - origin).sqrMagnitude).First();
        anchor.position = root.TransformPoint(nearest);
        anchor.localScale = Vector3.one;
        Save(config);
    }

    // ---------- Data and placement preview ----------

    private static void BuildWreckData(UnitWreckVfx wreckView)
    {
        CopyAsset(DONOR_WRECK, WRECK_DATA);
        var wreck = Load(WRECK_DATA);
        wreck.FindProperty("prefab.m_AssetGUID").stringValue = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(wreckView));
        Save(wreck);
        // ShipWreckBuilder files the wreck under the generic View group.
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(wreckView)), settings.FindGroup(UNIT_GROUP))
            .address = NAME + "WreckView";
    }

    private static void BuildData()
    {
        CopyAsset(DONOR_DATA, DATA);
        GameObject view = AssetDatabase.LoadAssetAtPath<GameObject>(VIEW);
        var data = Load(DATA);
        data.FindProperty("<ShipClass>k__BackingField").intValue = (int)ShipClass.Frigate;
        WriteStats(data);
        data.FindProperty("<Wreck>k__BackingField").objectReferenceValue = AssetDatabase.LoadAssetAtPath<ScriptableObject>(WRECK_DATA);
        data.FindProperty("<Range>k__BackingField").floatValue = RADAR_RANGE;
        // Carrack's tiers (65/s for a frigate, as in every faction but the Rebellion's 80), so all buyers get the same ship.
        data.FindProperty("shieldRegenTiers").objectReferenceValue = AssetDatabase.LoadAssetAtPath<ScriptableObject>(REGEN_TIERS);
        SetInts(data.FindProperty("abilities"), (int)EmpireAtWar.Editor.EditorAbilityCatalog.Ability("BoostWeaponPower"));

        Vector2[] vision = ShipVisionHullBaker.MeasureHull(view);
        SerializedProperty visionHull = data.FindProperty("visionHull");
        visionHull.arraySize = vision.Length;
        for (int i = 0; i < vision.Length; i++) visionHull.GetArrayElementAtIndex(i).vector2Value = vision[i];

        // Same measurement as ShipHullHeightBaker.BakeAll, for this ship only.
        object[] arguments = { view, data.FindProperty("<BodyRotationMaxAngle>k__BackingField").floatValue, null };
        var banked = (Bounds)typeof(ShipHullHeightBaker).GetMethod("MeasureHull", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, arguments);
        var level = (Bounds)arguments[2];
        data.FindProperty("<HullBottom>k__BackingField").floatValue = banked.min.y;
        data.FindProperty("<HullTop>k__BackingField").floatValue = banked.max.y;
        data.FindProperty("<HullHalfLength>k__BackingField").floatValue = Mathf.Max(-level.min.z, level.max.z);
        data.FindProperty("<HullHalfWidth>k__BackingField").floatValue = Mathf.Max(-level.min.x, level.max.x);
        data.FindProperty("<NavigationRadius>k__BackingField").floatValue = vision.Max(p => p.magnitude) + 2f;

        BakeLoadout(data, view);
        Save(data);
    }

    private static void BakeLoadout(SerializedObject data, GameObject view)
    {
        SerializedProperty loadout = data.FindProperty("weaponLoadout");
        var entries = EmpireAtWar.Editor.AI.WeaponLoadoutBaker.DeriveLoadout(view);
        loadout.arraySize = entries.Count;
        for (int i = 0; i < entries.Count; i++)
        {
            loadout.GetArrayElementAtIndex(i).FindPropertyRelative("weaponType").intValue = (int)entries[i].WeaponType;
            loadout.GetArrayElementAtIndex(i).FindPropertyRelative("count").intValue = entries[i].Count;
        }
    }

    private static void WriteStats(SerializedObject data)
    {
        data.FindProperty("<Hull>k__BackingField").floatValue = HULL;
        data.FindProperty("<Shields>k__BackingField").floatValue = SHIELDS;
        data.FindProperty("<Speed>k__BackingField").floatValue = SPEED;
        data.FindProperty("<WeaponDamageMultiplier>k__BackingField").floatValue = WEAPON_DAMAGE_MULTIPLIER;
    }

    public static string ApplyStats()
    {
        RequireEditMode();
        var data = Load(DATA);
        WriteStats(data);
        Save(data);
        AssetDatabase.SaveAssetIfDirty(data.targetObject);
        var ship = (ShipData)data.targetObject;
        return $"hull {ship.Hull}; shields {ship.Shields}; speed {ship.Speed}; damage x{ship.WeaponDamageMultiplier}";
    }

    public static string ApplyArmament()
    {
        RequireEditMode();
        GameObject root = PrefabUtility.LoadPrefabContents(VIEW);
        try
        {
            foreach (WeaponHardPoint gun in root.GetComponentsInChildren<WeaponHardPoint>(true).Where(p => p.name.StartsWith("Turbolaser")))
            {
                var config = new SerializedObject(gun);
                config.FindProperty("<WeaponType>k__BackingField").intValue = (int)TURBOLASER;
                Save(config);
            }
            ApplyPointDefense(root);
            PrefabUtility.SaveAsPrefabAsset(root, VIEW);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
        var data = Load(DATA);
        data.FindProperty("<Range>k__BackingField").floatValue = RADAR_RANGE;
        BakeLoadout(data, AssetDatabase.LoadAssetAtPath<GameObject>(VIEW));
        Save(data);
        AssetDatabase.SaveAssetIfDirty(data.targetObject);
        var ship = (ShipData)data.targetObject;
        var weapons = AssetDatabase.LoadAssetAtPath<WeaponsData>("Assets/Settings/Data/Models/Weapon/WeaponsData.asset");
        return $"loadout {string.Join(", ", ship.WeaponLoadout.Select(e => e.Count + "x " + e.WeaponType))}; radar {ship.Range}; " +
               $"damage/s={ShipRoleRules.TotalDamage(ship, weapons):F1}";
    }

    private static void SetInts(SerializedProperty array, params int[] values)
    {
        array.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) array.GetArrayElementAtIndex(i).intValue = values[i];
    }

    private static void BuildPreview(Bounds bounds)
    {
        CopyAsset(DONOR_PREVIEW, PREVIEW);
        GameObject root = PrefabUtility.LoadPrefabContents(PREVIEW);
        try
        {
            root.name = NAME + "ReinforcementView";
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            root.transform.localScale = Vector3.one;
            foreach (Transform child in root.transform.Cast<Transform>().ToArray())
                Object.DestroyImmediate(child.gameObject);
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL), root.transform);
            Material hologram = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/Vfx/Hologram.mat");
            MeshRenderer[] renderers = visual.GetComponentsInChildren<MeshRenderer>(true);
            foreach (MeshRenderer renderer in renderers)
            {
                renderer.enabled = renderer.enabled && renderer.sharedMaterials.All(m => m != null && m.shader.name == SHIP_LIT);
                if (renderer.enabled) renderer.sharedMaterials = Enumerable.Repeat(hologram, renderer.sharedMaterials.Length).ToArray();
            }
            MonoBehaviour spawn = Component(root, "UnitSpawnView");
            var config = new SerializedObject(spawn);
            config.FindProperty("hologramMaterial").objectReferenceValue = hologram;
            Save(config);
            SetReferences(spawn, "meshRenderers", renderers.Where(r => r.enabled).ToArray());
            var collider = root.GetComponent<BoxCollider>();
            collider.center = bounds.center;
            collider.size = bounds.size;
            collider.isTrigger = true;
            PrefabUtility.SaveAsPrefabAsset(root, PREVIEW);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // ---------- Registration ----------

    public static string Register()
    {
        RequireEditMode();
        RegisterShip();
        AssetDatabase.SaveAssets();
        string synced = ShipReinforcementPreviewSync.Sync((ShipType)SHIP_TYPE, AssetDatabase.LoadAssetAtPath<GameObject>(VIEW));
        AssetDatabase.SaveAssets();
        return $"registered; preview {synced}; roles and rosters: Tools/DockShop/PirateShipRosters.cs";
    }

    private static void RegisterShip()
    {
        var audio = Load("Assets/Settings/Data/Models/Audio/ShipSfxData.asset");
        CloneRow(audio.FindProperty("ships.keyValue"), SOUND_DONOR, SHIP_TYPE);
        CloneRow(audio.FindProperty("shipVoices.keyValue"), SOUND_DONOR, SHIP_TYPE);
        Save(audio);

        var icon = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
        if (icon == null || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(icon, out string iconGuid, out long localId))
            throw new InvalidOperationException("Missing icon sprite " + ICON);
        string iconKey = iconGuid + ":" + localId;

        var settings = AddressableAssetSettingsDefaultObject.Settings;
        var unitGroup = settings.FindGroup(UNIT_GROUP);
        var dataGroup = settings.FindGroup("Data");
        var iconGroup = settings.FindGroup("SharedIcons");
        var mapping = Load("Assets/Settings/AssetMappingData.asset");
        foreach (string path in new[] { VIEW, DATA })
        {
            string guid = AssetDatabase.AssetPathToGUID(path);
            string address = Path.GetFileNameWithoutExtension(path);
            Entry(mapping.FindProperty("assetMappings.keyValue"), address).FindPropertyRelative("m_AssetGUID").stringValue = guid;
            settings.CreateOrMoveEntry(guid, path == VIEW ? unitGroup : dataGroup).address = address;
        }
        Save(mapping);
        settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(PREVIEW), unitGroup).address = NAME + "ReinforcementView";
        settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID("Assets/Prefabs/Models/Wrecks/" + NAME + "WreckView.prefab"), unitGroup)
            .address = NAME + "WreckView";
        settings.CreateOrMoveEntry(iconGuid, iconGroup).address = ICON;
        EditorUtility.SetDirty(unitGroup);
        EditorUtility.SetDirty(dataGroup);
        EditorUtility.SetDirty(iconGroup);
        EditorUtility.SetDirty(settings);

        var ships = Load("Assets/Settings/Data/Ship/Shared/ShipsData.asset");
        Entry(ships.FindProperty("shipsData.keyValue"), SHIP_TYPE).FindPropertyRelative("m_AssetGUID").stringValue =
            AssetDatabase.AssetPathToGUID(DATA);
        Save(ships);

        var ui = Load("Assets/Settings/Data/Models/ShipUi/ShipUiData.asset");
        Entry(ui.FindProperty("shipIconWrapper.keyValue"), SHIP_TYPE).objectReferenceValue = icon;
        Save(ui);

        var tooltip = Load("Assets/Settings/Data/Tooltip/TooltipIconData.asset");
        SerializedProperty icons = tooltip.FindProperty("icons");
        int index = Enumerable.Range(0, icons.arraySize)
            .Where(i => icons.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue == iconKey)
            .DefaultIfEmpty(-1).First();
        if (index < 0) { index = icons.arraySize; icons.arraySize++; }
        icons.GetArrayElementAtIndex(index).FindPropertyRelative("key").stringValue = iconKey;
        icons.GetArrayElementAtIndex(index).FindPropertyRelative("sprite").objectReferenceValue = icon;
        Save(tooltip);

        var reinforcement = Load("Assets/Settings/Data/Reinforcement/ReinforcementData.asset");
        Entry(reinforcement.FindProperty("spawnShipWrapper.keyValue"), SHIP_TYPE).FindPropertyRelative("m_AssetGUID").stringValue =
            AssetDatabase.AssetPathToGUID(PREVIEW);
        Save(reinforcement);
    }

    private static void RequireEditMode()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Requires Edit Mode.");
    }

    // ---------- Helpers ----------

    private static MeshRenderer[] HullRenderers(GameObject root) => root.GetComponentsInChildren<MeshRenderer>(true)
        .Where(r => r.enabled && r.sharedMaterials.All(m => m != null && m.shader.name == SHIP_LIT)).ToArray();

    private static Vector3[] Points(Transform space, MeshRenderer[] renderers) => renderers
        .SelectMany(r => r.GetComponent<MeshFilter>().sharedMesh.vertices
            .Select(vertex => space.InverseTransformPoint(r.transform.TransformPoint(vertex)))).ToArray();

    private static Bounds BoundsOf(Vector3[] points)
    {
        var bounds = new Bounds(points[0], Vector3.zero);
        foreach (Vector3 point in points) bounds.Encapsulate(point);
        return bounds;
    }

    private static Transform Bone(Transform[] transforms, string name) =>
        transforms.Single(t => string.Equals(t.name, name, StringComparison.OrdinalIgnoreCase));

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string[] parts = path.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }

    private static void CopyAsset(string source, string target)
    {
        if (File.Exists(target)) AssetDatabase.DeleteAsset(target);
        if (!AssetDatabase.CopyAsset(source, target)) throw new InvalidOperationException($"CopyAsset failed: {source} -> {target}");
    }

    private static MonoBehaviour Component(GameObject root, string typeName) =>
        root.GetComponentsInChildren<MonoBehaviour>(true).Single(c => c != null && c.GetType().Name == typeName);

    private static SerializedObject Config(GameObject root, string typeName) => new SerializedObject(Component(root, typeName));

    private static Object[] Refs(Object target, string field)
    {
        SerializedProperty property = new SerializedObject(target).FindProperty(field);
        return Enumerable.Range(0, property.arraySize).Select(i => property.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
    }

    private static void SetReferences(Object target, string field, Object[] values)
    {
        var config = new SerializedObject(target);
        SerializedProperty refs = config.FindProperty(field);
        refs.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) refs.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        Save(config);
    }

    private static void CloneRow(SerializedProperty array, int source, int target)
    {
        for (int i = 0; i < array.arraySize; i++)
            if (array.GetArrayElementAtIndex(i).FindPropertyRelative("key").intValue == target) return;
        int donor = Enumerable.Range(0, array.arraySize)
            .Single(i => array.GetArrayElementAtIndex(i).FindPropertyRelative("key").intValue == source);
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
        int index = array.arraySize;
        array.arraySize++;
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
