using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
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
/// Builds and registers the Underworld Interceptor IV frigate (ShipType 401) from the staged FBX.
/// Entries, in order: InterceptorIVBuilder.BuildArt, .Build, .Register. All of them can run again. See README.md.
/// </summary>
public static class InterceptorIVBuilder
{
    private const string NAME = "InterceptorIV";
    private const int SHIP_TYPE = 401;
    private const string MODEL = "Assets/Art/Models/UnderworldShips/InterceptorIV/InterceptorIV.fbx";
    private const string TEXTURES = "Assets/Art/Textures/Models/UnderworldShips/InterceptorIV";
    private const string MATERIALS = "Assets/Art/Materials/Models/UnderworldShips/InterceptorIV";
    private const string SHIPS = "Assets/Prefabs/Models/Ships/Underworld/";
    private const string VISUAL = SHIPS + "Models/InterceptorIV.prefab";
    private const string VIEW = SHIPS + "View/InterceptorIVShipView.prefab";
    private const string DATA = "Assets/Settings/Data/Ship/Underworld/InterceptorIVShipData.asset";
    private const string WRECK_DATA = "Assets/Settings/Data/Models/Wrecks/Underworld/InterceptorIVWreckData.asset";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/InterceptorIVReinforcementView.prefab";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/ShipIcon/Underworld/InterceptorIVIcon.png";
    private const string UNIT_GROUP = "UnderworldUnitViews";
    private const string FACTION = "Assets/Settings/Data/Factions/Underworld/UnderworldFaction.asset";
    private const string SHIELD_REGEN_TIERS = "Assets/Settings/Data/Ship/Underworld/UnderworldShipShieldRegenTiersData.asset";
    private const string FLEET_JOBS = "Assets/Settings/Data/AI/FleetJobs/UnderworldFleetJobs.asset";
    // Line, Cheap, like the other 2,000-3,000 credit line ships. CD-273's Screen job needs a ship that targets strikecraft; this one does not.
    // The first row of this ship is this job; its Artillery / LastResort row is kept in the asset.
    private const int FLEET_JOB = 3, FLEET_JOB_GRADE = 2;
    private const string DONOR_VIEW = "Assets/Prefabs/Models/Ships/Rebellion/View/CD273ShipView.prefab";
    private const string DONOR_DATA = "Assets/Settings/Data/Ship/Rebellion/CD273ShipData.asset";
    private const string DONOR_WRECK = "Assets/Settings/Data/Models/Wrecks/Rebellion/CD273WreckData.asset";
    private const string DONOR_PREVIEW = "Assets/Prefabs/Ui/Reinforcement/CD273ReinforcementView.prefab";
    // The source unit uses the Nebulon-B engine loops; CD-273 has no sound rows of its own.
    private const int SOUND_DONOR = (int)KnownShips.NEBULON_B;
    // User 2026-12-23: 78 units (first import: 600 m x 0.105 = 63). Peers: Interceptor Frigate 58, Quasar Fire 70.
    private const float LENGTH = 78f;
    private const string SHIP_LIT = "EmpireAtWar/Ship Lit";
    private const float RING_VISIBLE_FRACTION = 1038f / 1254f;
    private const float RING_MARGIN = 1.15f;

    private const float HULL = 6000f, SHIELDS = 2500f, SPEED = 45f, WEAPON_DAMAGE_MULTIPLIER = 1.5f;
    // One bay per row. HangarMaxActive = the active slots of all bays, as on the other carriers.
    private static readonly HangarBay[] HANGAR_BAYS =
    {
        new HangarBay(KnownSquadrons.ASSAULT_FIGHTER, 4, 1),
        new HangarBay(KnownSquadrons.STAR_VIPER, 2, 1),
    };
    private const float HANGAR_INITIAL_DELAY = 4f, HANGAR_LAUNCH_INTERVAL = 1f;
    // The flat belly plate between the wing pods (hull surface at y -6.3); squadrons appear below it.
    private static readonly Vector3 HANGAR_POSITION = new Vector3(0f, -6.5f, -4f);
    private static readonly Vector3 HANGAR_LAUNCH_POSITION = new Vector3(0f, -15f, -2f);
    // Starboard point defense mount, on the crest of the aft side wall (hull surface at y 8.0); port mirrors it.
    // The deck between the walls lies 2 units lower, so shots to the side would cross the hull there.
    private static readonly Vector3 POINT_DEFENSE_POSITION = new Vector3(6f, 8.3f, -20f);
    private const int PRICE = 2400, BUILD_TIME = 22, CAPACITY = 4;
    // Radar must reach the longest gun (missiles 948.75); 975 as on the Assault Frigate Mk II with the same reach.
    private const float RADAR_RANGE = 975f;
    // Copied from CD-273.
    private const int LEVEL = 2, MAX_COUNT = 3;
    private const string DISPLAY_NAME = "Interceptor IV", FULL_NAME = "Interceptor IV Frigate";

    // ---------- Art ----------

    public static string BuildArt()
    {
        RequireEditMode();
        AssetDatabase.Refresh();
        EnsureFolder(MATERIALS);
        EnsureFolder(SHIPS + "Models");
        EnsureFolder(SHIPS + "View");
        ImportTexture("InterceptorIV_Hull");
        ImportTexture("InterceptorIV_Hull_TeamMask", linear: true);
        ImportTexture("InterceptorIV_Hull_Normal", normal: true);
        ImportTexture("InterceptorIV_Girders", cutout: true);
        ImportTexture("InterceptorIV_Window");

        Material hull = LoadMaterial("InterceptorIV_Hull", SHIP_LIT);
        hull.SetTexture("_BaseMap", Texture("InterceptorIV_Hull"));
        hull.SetTexture("_BumpMap", Texture("InterceptorIV_Hull_Normal"));
        hull.EnableKeyword("_NORMALMAP");
        // Source alpha marks the painted stripes; the albedo is grey, so no hue livery.
        hull.SetTexture("_TeamMaskMap", Texture("InterceptorIV_Hull_TeamMask"));
        hull.SetFloat("_TeamMaskStrength", 1f);
        hull.SetFloat("_TeamLiveryStrength", 0f);
        hull.SetFloat("_Smoothness", 0.25f);
        hull.SetFloat("_Metallic", 0.1f);

        // Source MeshAlpha.fx girder lattice: Ship Lit has no alpha clipping, so URP Lit cuts it out.
        Material girders = LoadMaterial("InterceptorIV_Girders", "Universal Render Pipeline/Lit");
        girders.SetTexture("_BaseMap", Texture("InterceptorIV_Girders"));
        girders.SetFloat("_AlphaClip", 1f);
        girders.SetFloat("_Cutoff", 0.4f);
        girders.SetFloat("_Cull", (float)CullMode.Off);
        girders.SetFloat("_Smoothness", 0.25f);
        girders.EnableKeyword("_ALPHATEST_ON");
        girders.SetOverrideTag("RenderType", "TransparentCutout");
        girders.renderQueue = (int)RenderQueue.AlphaTest;

        Material window = LoadMaterial("InterceptorIV_Window", UnitLightsSetup.OVERLAY_SHADER_NAME);
        window.SetTexture("_BaseMap", Texture("InterceptorIV_Window"));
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

    /// <summary>Resizes the visual from the imported FBX without touching textures, materials or the model import.</summary>
    public static string BuildVisual()
    {
        var root = new GameObject(NAME);
        try
        {
            var geometry = new GameObject("Geometry");
            geometry.transform.SetParent(root.transform, false);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(MODEL), geometry.transform);
            PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            Transform[] mounts = instance.GetComponentsInChildren<Transform>(true);
            float NozzleZ() => root.transform.InverseTransformPoint(Bone(mounts, "Mount_engines").position).z;
            if (NozzleZ() > 0f) geometry.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            Bounds bounds = BoundsOf(Points(root.transform, HullRenderers(root)));
            float scale = LENGTH / bounds.size.z;
            geometry.transform.localScale = Vector3.one * scale;
            bounds = BoundsOf(Points(root.transform, HullRenderers(root)));
            geometry.transform.localPosition = -bounds.center;
            bounds = BoundsOf(Points(root.transform, HullRenderers(root)));
            if (NozzleZ() > 0f || bounds.size.y > bounds.size.z) throw new InvalidOperationException("Bow must face +Z.");
            // The added turbolasers are half-size copies of the source wing pods, set into the aft shoulders.
            Transform[] parts = instance.GetComponentsInChildren<Transform>(true);
            AddPod(root.transform, parts, "TurbolaserLeft", "L", SHOULDER_MUZZLE);
            AddPod(root.transform, parts, "TurbolaserRight", "R", Vector3.Scale(SHOULDER_MUZZLE, new Vector3(-1f, 1f, 1f)));
            // Hatches that the hull already shows: the dorsal spine cell block and the bow flank bays.
            AddMount(root.transform, "Mount_DorsalLauncher", new Vector3(0f, 5.2f, 1.2f));
            AddMount(root.transform, "Mount_FlankLaserLeft", new Vector3(-5.4f, -4.3f, 20.5f));
            AddMount(root.transform, "Mount_FlankLaserRight", new Vector3(5.4f, -4.3f, 20.5f));
            PrefabUtility.SaveAsPrefabAsset(root, VISUAL);
            return $"visual size={bounds.size} scale={scale} mounts: " + string.Join(" ", mounts.Where(t => t.name.StartsWith("Mount_"))
                .Select(t => t.name + root.transform.InverseTransformPoint(t.position).ToString("F2")));
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private const float POD_SCALE = 0.5f;
    // Port muzzle of the added pair, in ship units on the 78-unit hull.
    private static readonly Vector3 SHOULDER_MUZZLE = new Vector3(-8.9f, 2.4f, -5.4f);

    private static void AddPod(Transform root, Transform[] parts, string part, string side, Vector3 muzzle)
    {
        Transform source = parts.Single(t => t.name == part && t.GetComponent<MeshRenderer>() != null);
        Vector3 sourceMuzzle = (Bone(parts, $"Mount_FP_B-{side}_00").position + Bone(parts, $"Mount_FP_B-{side}_01").position) * 0.5f;
        Transform pod = Object.Instantiate(source, source.parent);
        pod.name = "Shoulder" + part;
        pod.localScale = source.localScale * POD_SCALE;
        pod.position = root.TransformPoint(muzzle) - (sourceMuzzle - source.position) * POD_SCALE;
        AddMount(root, "Mount_Shoulder" + part, muzzle);
    }

    private static void AddMount(Transform root, string name, Vector3 position)
    {
        var mount = new GameObject(name).transform;
        mount.SetParent(root, false);
        mount.localPosition = position;
    }

    // ---------- Gameplay view ----------

    private const string ROLE = "Line frigate / Light carrier";
    private const float NOZZLE_GLOW_DIAMETER = 3.2f;

    public static string Build()
    {
        RequireEditMode();
        EnsureFolder(Path.GetDirectoryName(DATA).Replace('\\', '/'));
        EnsureFolder(Path.GetDirectoryName(WRECK_DATA).Replace('\\', '/'));
        Bounds bounds = BuildView();
        string glow = ShipEngineGlowSetup.Apply(VIEW);
        UnitWreckVfx wreckView = ShipWreckBuilder.Build(VIEW);
        BuildWreckData(wreckView);
        BuildData();
        BuildPreview(bounds);
        AssetDatabase.SaveAssets();
        return $"view size={bounds.size} | {glow.Trim()} | wreck {AssetDatabase.GetAssetPath(wreckView)}";
    }

    private static Bounds BuildView()
    {
        // Saving the edited donor over the existing view keeps its GUID and every reference to it.
        GameObject root = PrefabUtility.LoadPrefabContents(DONOR_VIEW);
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
            WeaponHardPoint missile = Template<WeaponHardPoint>(p => true);
            WeaponHardPoint left = Template<WeaponHardPoint>(p => true);
            WeaponHardPoint right = Template<WeaponHardPoint>(p => true);
            HardPoint engine = Template<HardPoint>(p => p.HardPointType == HardPointType.Engines);
            HardPoint generator = Template<HardPoint>(p => p.HardPointType == HardPointType.ShieldGenerator);
            MeshRenderer discTemplate = Object.Instantiate(root.GetComponentsInChildren<MeshRenderer>(true)
                .First(r => r.name.StartsWith("EngineGlowDisc", StringComparison.Ordinal)), root.transform);

            // Full Salvo needs no alert lamps; the donor's belong to its weapon-power ability.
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

            // The bow launcher covers the source 180-degree cone. The wing turbolasers fire ahead together and each
            // covers its own side; as main batteries they keep the bow on the target.
            ConfigureWeapon(missile, "MissileLauncher", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumDualMissileLauncher"), -90f, 90f, false);
            ConfigureWeapon(left, "TurbolaserLeft", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumQuadTurbolaser"), -135f, 30f, true);
            ConfigureWeapon(right, "TurbolaserRight", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumQuadTurbolaser"), -30f, 135f, true);
            engine.name = "Engines";
            generator.name = "ShieldGenerator";
            Place(missile.transform, root.transform.TransformPoint(Between("FP_F-L_00", "FP_F-R_00")), root.transform);
            Place(left.transform, root.transform.TransformPoint(Between("FP_B-L_00", "FP_B-L_01")), root.transform);
            Place(right.transform, root.transform.TransformPoint(Between("FP_B-R_00", "FP_B-R_01")), root.transform);
            Vector3 engineCenter = nozzles.Aggregate(Vector3.zero, (sum, p) => sum + p) / nozzles.Length;
            Place(engine.transform, root.transform.TransformPoint(engineCenter), root.transform);
            // The source has no shield generator bone: it sits on the raised dorsal block over the engines.
            var added = new List<WeaponHardPoint>();
            void Add(string name, WeaponType type, float minYaw, float maxYaw, bool mainBattery, Vector3 position)
            {
                WeaponHardPoint point = Object.Instantiate(missile, container);
                ConfigureWeapon(point, name, type, minYaw, maxYaw, mainBattery);
                Place(point.transform, root.transform.TransformPoint(position), root.transform);
                added.Add(point);
            }
            Add("ShoulderTurbolaserLeft", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumQuadTurbolaser"), -135f, 30f, true, Mount("ShoulderTurbolaserLeft"));
            Add("ShoulderTurbolaserRight", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumQuadTurbolaser"), -30f, 135f, true, Mount("ShoulderTurbolaserRight"));
            Add("DorsalLauncher", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumDualMissileLauncher"), -142f, 142f, false, Mount("DorsalLauncher"));
            Add("FlankLaserLeft", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumDualLaser"), -165f, 15f, false, Mount("FlankLaserLeft"));
            Add("FlankLaserRight", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumDualLaser"), -15f, 165f, false, Mount("FlankLaserRight"));
            Vector3[] dorsal = points.Where(p => p.y > bounds.max.y - 0.5f).ToArray();
            Place(generator.transform, root.transform.TransformPoint(new Vector3(0f, bounds.max.y, dorsal.Average(p => p.z))), root.transform);

            HardPoint hangar = Object.Instantiate(generator, container);
            hangar.name = "HangarBay";
            Place(hangar.transform, root.transform.TransformPoint(HANGAR_POSITION), root.transform);

            // Damage is routed by index: new mounts go at the end.
            var all = new List<HardPoint> { missile, left, right, engine, generator };
            all.AddRange(added);
            all.Add(hangar);
            added.Clear();
            Add("PointDefenseLeft", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense"), -180f, 180f, false, Vector3.Scale(POINT_DEFENSE_POSITION, new Vector3(-1f, 1f, 1f)));
            Add("PointDefenseRight", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense"), -180f, 180f, false, POINT_DEFENSE_POSITION);
            all.AddRange(added);
            for (int i = 0; i < all.Count; i++)
                ConfigurePoint(root.transform, all[i], points, i, all[i] == hangar ? HardPointType.Hangar : all[i].HardPointType);
            HangarComponent hangarComponent = AddHangar(root.transform, body, hangar);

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
            SetReferences(health, "<ShipUnits>k__BackingField", all.ToArray());
            SetReferences(Component(root, "WeaponComponent"), "hardPoints", all.OfType<WeaponHardPoint>().ToArray<Object>());
            MonoBehaviour bindings = Component(root, "EntityBindings");
            Object[] kept = Refs(bindings, "<Injectables>k__BackingField").Where(o => o != null && !(o is HardPoint)).ToArray();
            SetReferences(bindings, "<Injectables>k__BackingField", kept.Concat(all).ToArray());
            var bindingConfig = new SerializedObject(bindings);
            bindingConfig.FindProperty("<WeaponPowerBeacons>k__BackingField").objectReferenceValue = null;
            bindingConfig.FindProperty("<Hangar>k__BackingField").objectReferenceValue = hangarComponent;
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
            PrefabUtility.SaveAsPrefabAsset(root, VIEW);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
        GameObject donor = AssetDatabase.LoadAssetAtPath<GameObject>(DONOR_VIEW);
        float plume = donor.GetComponentsInChildren<TrailRenderer>(true).Average(t => t.widthMultiplier) * LENGTH / 63f;
        ShipEnginePlumeSetup.Apply(VIEW, nozzles, nozzles.Select(_ => plume).ToArray());
        return bounds;
    }

    /// <summary>The donor has no hangar. Laid out as on the Nebulon-B: the component on the root, the launch point on the body.</summary>
    private static HangarComponent AddHangar(Transform root, Transform body, HardPoint hangar)
    {
        var component = new GameObject("Hangar").AddComponent<HangarComponent>();
        component.transform.SetParent(root, false);
        var launchPoint = new GameObject("HangarLaunchPoint").transform;
        launchPoint.SetParent(body, false);
        launchPoint.SetPositionAndRotation(root.TransformPoint(HANGAR_LAUNCH_POSITION), root.rotation);
        var config = new SerializedObject(component);
        config.FindProperty("launchPoint").objectReferenceValue = launchPoint;
        config.FindProperty("hangarHardPoint").objectReferenceValue = hangar;
        Save(config);
        return component;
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
        if (!File.Exists(WRECK_DATA)) CopyAsset(DONOR_WRECK, WRECK_DATA);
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
        if (!File.Exists(DATA)) CopyAsset(DONOR_DATA, DATA);
        GameObject view = AssetDatabase.LoadAssetAtPath<GameObject>(VIEW);
        var data = Load(DATA);
        data.FindProperty("<ShipClass>k__BackingField").intValue = (int)ShipClass.Frigate;
        data.FindProperty("<Hull>k__BackingField").floatValue = HULL;
        data.FindProperty("<Shields>k__BackingField").floatValue = SHIELDS;
        // Underworld hardpoints split hull x 2.0 instead of x 1.35 (user 2026-12-23).
        data.FindProperty("<HardPointBudgetMultiplier>k__BackingField").floatValue = 1.5f;
        data.FindProperty("<Speed>k__BackingField").floatValue = SPEED;
        data.FindProperty("<WeaponDamageMultiplier>k__BackingField").floatValue = WEAPON_DAMAGE_MULTIPLIER;
        data.FindProperty("<Wreck>k__BackingField").objectReferenceValue = AssetDatabase.LoadAssetAtPath<ScriptableObject>(WRECK_DATA);
        data.FindProperty("<Range>k__BackingField").floatValue = RADAR_RANGE;
        data.FindProperty("shieldRegenTiers").objectReferenceValue = LoadShieldRegenTiers();
        SetInts(data.FindProperty("abilities"), (int)EmpireAtWar.Editor.EditorAbilityCatalog.Ability("FullSalvo"));
        SerializedProperty bays = data.FindProperty("hangarBays");
        bays.arraySize = HANGAR_BAYS.Length;
        for (int i = 0; i < HANGAR_BAYS.Length; i++)
        {
            SerializedProperty bay = bays.GetArrayElementAtIndex(i);
            bay.FindPropertyRelative("squadronType").intValue = (int)HANGAR_BAYS[i].SquadronType;
            bay.FindPropertyRelative("reserve").intValue = HANGAR_BAYS[i].Reserve;
            bay.FindPropertyRelative("maxActive").intValue = HANGAR_BAYS[i].MaxActive;
        }
        data.FindProperty("<HangarMaxActive>k__BackingField").intValue = HANGAR_BAYS.Sum(bay => bay.MaxActive);
        data.FindProperty("<HangarInitialDelay>k__BackingField").floatValue = HANGAR_INITIAL_DELAY;
        data.FindProperty("<HangarLaunchInterval>k__BackingField").floatValue = HANGAR_LAUNCH_INTERVAL;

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

        SerializedProperty loadout = data.FindProperty("weaponLoadout");
        var entries = EmpireAtWar.Editor.AI.WeaponLoadoutBaker.DeriveLoadout(view);
        loadout.arraySize = entries.Count;
        for (int i = 0; i < entries.Count; i++)
        {
            loadout.GetArrayElementAtIndex(i).FindPropertyRelative("weaponType").intValue = (int)entries[i].WeaponType;
            loadout.GetArrayElementAtIndex(i).FindPropertyRelative("count").intValue = entries[i].Count;
        }
        Save(data);
    }

    private static void SetInts(SerializedProperty array, params int[] values)
    {
        array.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) array.GetArrayElementAtIndex(i).intValue = values[i];
    }

    private static void BuildPreview(Bounds bounds)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(DONOR_PREVIEW);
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
        RegisterFleetJob();
        AssetDatabase.SaveAssets();
        List<ShipRoleEntry> roster = ShipRoleRoster.Load();
        ShipRoleEntry entry = roster.Single(e => AssetDatabase.GetAssetPath(e.Ship) == DATA);
        var weapons = AssetDatabase.LoadAssetAtPath<WeaponsData>("Assets/Settings/Data/Models/Weapon/WeaponsData.asset");
        UnitRole roles = ShipRoleRules.Propose(entry, ShipRoleRoster.ClassMates(roster, entry), weapons);
        var data = Load(DATA);
        data.FindProperty("roles").intValue = (int)roles;
        data.FindProperty("shieldRegenTiers").objectReferenceValue = LoadShieldRegenTiers();
        Save(data);
        string synced = ShipReinforcementPreviewSync.Sync((ShipType)SHIP_TYPE, AssetDatabase.LoadAssetAtPath<GameObject>(VIEW));
        AssetDatabase.SaveAssets();
        return $"registered; roles={roles}; damage/s={ShipRoleRules.TotalDamage(entry.Ship, weapons):F1}; preview {synced}";
    }

    private static ScriptableObject LoadShieldRegenTiers()
    {
        var tiers = AssetDatabase.LoadAssetAtPath<ScriptableObject>(SHIELD_REGEN_TIERS);
        if (tiers == null) throw new InvalidOperationException("Missing " + SHIELD_REGEN_TIERS);
        return tiers;
    }

    private static void RegisterFleetJob()
    {
        var jobs = Load(FLEET_JOBS);
        SerializedProperty entries = jobs.FindProperty("entries");
        int index = Enumerable.Range(0, entries.arraySize)
            .Where(i => entries.GetArrayElementAtIndex(i).FindPropertyRelative("ship").intValue == SHIP_TYPE)
            .DefaultIfEmpty(entries.arraySize).First();
        if (index == entries.arraySize) entries.arraySize++;
        SerializedProperty entry = entries.GetArrayElementAtIndex(index);
        entry.FindPropertyRelative("job").intValue = FLEET_JOB;
        entry.FindPropertyRelative("grade").intValue = FLEET_JOB_GRADE;
        entry.FindPropertyRelative("ship").intValue = SHIP_TYPE;
        entry.FindPropertyRelative("squadron").intValue = 0;
        Save(jobs);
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

        var faction = Load(FACTION);
        SerializedProperty unit = Entry(faction.FindProperty("ships.keyValue"), SHIP_TYPE);
        unit.FindPropertyRelative("displayName").stringValue = DISPLAY_NAME;
        unit.FindPropertyRelative("<Name>k__BackingField").stringValue = FULL_NAME;
        unit.FindPropertyRelative("role").stringValue = ROLE;
        unit.FindPropertyRelative("description").stringValue = string.Empty;
        unit.FindPropertyRelative("iconKey").stringValue = iconKey;
        unit.FindPropertyRelative("<Icon>k__BackingField").objectReferenceValue = icon;
        unit.FindPropertyRelative("isHero").boolValue = false;
        unit.FindPropertyRelative("isUnique").boolValue = false;
        unit.FindPropertyRelative("<MaxCount>k__BackingField").intValue = MAX_COUNT;
        unit.FindPropertyRelative("<AvailableLevel>k__BackingField").intValue = LEVEL;
        unit.FindPropertyRelative("<Price>k__BackingField").intValue = PRICE;
        unit.FindPropertyRelative("<BuildTime>k__BackingField").intValue = BUILD_TIME;
        unit.FindPropertyRelative("<UnitCapacity>k__BackingField").intValue = CAPACITY;
        Save(faction);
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
