using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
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
/// Builds and registers the Underworld Keldabe-class battleship (ShipType 404) from the staged FBX and textures.
/// Run in order: --entry KeldabeBuilder.Build, .SetPowerAbilities, .Register, then .SetRoles (see README.md). All are safe to rerun.
/// </summary>
public static class KeldabeBuilder
{
    private const string NAME = "Keldabe";
    private const string MOUNTS = "Tools/Blender/Keldabe/Mounts.json";
    private const string MODEL = "Assets/Art/Models/UnderworldShips/Keldabe/Keldabe.fbx";
    private const string TEXTURES = "Assets/Art/Textures/Models/UnderworldShips/Keldabe";
    private const string MATERIALS = "Assets/Art/Materials/Models/UnderworldShips/Keldabe";
    private const string VISUAL = "Assets/Prefabs/Models/Ships/Underworld/Models/Keldabe.prefab";
    private const string VIEW = "Assets/Prefabs/Models/Ships/Underworld/View/KeldabeShipView.prefab";
    private const string DATA = "Assets/Settings/Data/Ship/Underworld/KeldabeShipData.asset";
    private const string WRECK_DATA = "Assets/Settings/Data/Models/Wrecks/Underworld/KeldabeWreckData.asset";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/KeldabeReinforcementView.prefab";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/ShipIcon/Underworld/KeldabeIcon.png";
    private const string UNIT_GROUP = "UnderworldUnitViews";
    private const string FACTION = "Assets/Settings/Data/Factions/Underworld/UnderworldFaction.asset";

    private const string SHIELD_REGEN_TIERS = "Assets/Settings/Data/Ship/Underworld/UnderworldShipShieldRegenTiersData.asset";

    private const string DONOR_VIEW = "Assets/Prefabs/Models/Ships/Separatist/View/BulwarkIIShipView.prefab";
    private const string DONOR_VISUAL_CHILD = "BulwarkII";
    private const string DONOR_DATA = "Assets/Settings/Data/Ship/Separatist/BulwarkIIShipData.asset";
    private const string DONOR_WRECK = "Assets/Settings/Data/Models/Wrecks/Separatist/BulwarkIIWreckData.asset";
    private const string DONOR_PREVIEW = "Assets/Prefabs/Ui/Reinforcement/BulwarkIIReinforcementView.prefab";
    // Vanilla gives the Keldabe the Calamari engine and death sounds; the voice comes from the faction row.
    private const ShipType AUDIO_DONOR = KnownShips.MON_CAL_CRUISER;

    private const string SHIP_LIT = "EmpireAtWar/Ship Lit";
    private const float RING_VISIBLE_FRACTION = 1038f / 1254f;
    private const float RING_MARGIN = 1.15f;
    private const float MUZZLE_CLEARANCE = 0.3f;
    // UNIT_LIGHT_BRIGHTNESS: overlay offset 1.5 per mille of the hull radius.
    private const float LIGHT_OFFSET_SHARE = 0.0015f;
    // Tuned with Tools/ShipLights/FarNear.cs to the 0.010 target (0.0040 at white, ×2.5 linear).
    private static readonly Color LIGHT_COLOR = new Color(1.52f, 1.52f, 1.52f, 1f);
    // HullDamageMarkScaleTool: Victory's hull radius is the reference for mark scale 1.3.
    private const string MARK_REFERENCE_VIEW = "Assets/Prefabs/Models/Ships/Empire/View/VictoryShipView.prefab";
    private const float MARK_REFERENCE_SCALE = 1.3f;

    private const float HULL = 48000f, SHIELDS = 36000f,SPEED = 30f, WEAPON_DAMAGE_MULTIPLIER = 1.8f;
    // Enlarged from the converted 148.5 units on the model transform, so the mesh keeps its UV2 and baked AO map.
    private const float LENGTH = 165f;
    // The banked hull fits between the Lowest (Lucrehulk) and LowMid (Captor) spans only at Low.
    private const ShipHeightTier HEIGHT_TIER = ShipHeightTier.Low;
    // The Bulwark II banks 31.2 degrees at 54 units of width; every capital as wide as the Keldabe (86) banks 23.4.
    private const float BANK_ANGLE = 23.4f;
    private const int PRICE = 11000, BUILD_TIME = 54, CAPACITY = 12;
    // User 2026-12-23: Power to Shields and Power to Weapons, in the slot order of the other capitals.
    private static readonly ShipAbilityId[] ABILITIES = { EmpireAtWar.Editor.EditorAbilityCatalog.Ability("BoostShieldPower"), EmpireAtWar.Editor.EditorAbilityCatalog.Ability("BoostWeaponPower") };
    // Not in the plan: copied from the Bulwark II roster entry.
    private const int LEVEL = 4, MAX_COUNT = 10;
    private const string DISPLAY_NAME = "Keldabe";
    private const string FULL_NAME = "Keldabe-class Battleship";
    private const string ROLE = "Capital / Battle line / carrier";
    // Bays of the ISD I: fighters, interceptors, bombers. HangarMaxActive = the active slots of all bays.
    private static readonly HangarBay[] HANGAR_BAYS =
    {
        new HangarBay(KnownSquadrons.ASSAULT_FIGHTER, 5, 1),
        new HangarBay(KnownSquadrons.STAR_VIPER, 3, 1),
        new HangarBay(KnownSquadrons.SKIPRAY_BLASTBOAT, 4, 1),
    };
    // Inside the sloped front face of the ventral keel, under the neck root; the hardpoint drops to the hull surface.
    private static readonly Vector3 HANGAR_INSIDE = new Vector3(0f, 0f, 17f);
    // Squadrons appear this far below the hardpoint.
    private const float HANGAR_LAUNCH_DROP = 12f;

    private readonly struct Mount
    {
        public readonly string Name, SocketA, SocketB;
        public readonly WeaponType Type;
        public readonly float PivotYaw, HalfArc;
        public readonly bool MainBattery;

        public Mount(string name, WeaponType type, string socketA, string socketB, float pivotYaw, float halfArc, bool mainBattery = true)
        {
            Name = name;
            Type = type;
            SocketA = socketA;
            SocketB = socketB;
            PivotYaw = pivotYaw;
            HalfArc = halfArc;
            MainBattery = mainBattery;
        }
    }

    // One mount per vanilla hardpoint, between its two fire bones. The pivot points along the source fire bones; arcs are
    // wider than vanilla (100/180/160/170 degrees) so broadsides reach across the bow like the Bulwark II mounts.
    // Main batteries: every heavy gun that can fire forward, so the ship keeps its bow on the target.
    private static readonly Mount[] WEAPONS =
    {
        new Mount("Turbolaser_ForePort", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyOctupleTurbolaser"), "FP_TB_LFT_00", "FP_TB_LFT_01", -35f, 100f),
        new Mount("Turbolaser_ForeStarboard", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyOctupleTurbolaser"), "FP_TB_RGT_00", "FP_TB_RGT_01", 35f, 100f),
        new Mount("Turbolaser_AftPort", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyOctupleTurbolaser"), "FP_TB_LFT_02", "FP_TB_LFT_03", -90f, 105f),
        new Mount("Turbolaser_AftStarboard", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyOctupleTurbolaser"), "FP_TB_RGT_02", "FP_TB_RGT_03", 90f, 105f),
        new Mount("IonCannon_Port", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyDualIonCannon"), "FP_ION_LFT_00", "FP_ION_LFT_01", -90f, 105f),
        new Mount("IonCannon_Starboard", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyDualIonCannon"), "FP_ION_RGT_00", "FP_ION_RGT_01", 90f, 105f),
        new Mount("MassDriver_Bow", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyQuadMassDriver"), "FP_MDB_FRNT_00", "FP_MDB_FRNT_01", 0f, 135f),
        new Mount("MassDriver_Stern", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyQuadMassDriver"), "FP_MDB_BCK_00", "FP_MDB_BCK_01", 180f, 135f, false),
    };

    /// <summary>A mount without a vanilla socket: the outermost hull point above or below <see cref="Inside"/>.</summary>
    private readonly struct AddedMount
    {
        public readonly string Name;
        public readonly WeaponType Type;
        public readonly Vector3 Inside, Outward;
        public readonly float PivotYaw, HalfArc;

        public AddedMount(string name, WeaponType type, Vector3 inside, Vector3 outward, float pivotYaw, float halfArc)
        {
            Name = name;
            Type = type;
            Inside = inside;
            Outward = outward;
            PivotYaw = pivotYaw;
            HalfArc = halfArc;
        }
    }

    // Appended after the systems (damage is routed by index). Ship units at LENGTH. The dual turbolasers have the ISD I
    // broadside arc, 15 degrees across the bow to 160 aft; point defense covers the full circle in game.
    private static readonly AddedMount[] ADDED_WEAPONS =
    {
        new AddedMount("DualTurbolaser_ForePort", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("DualHeavyTurboLaser"), new Vector3(-14f, 0f, -10f), Vector3.up, -72.5f, 87.5f),
        new AddedMount("DualTurbolaser_ForeStarboard", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("DualHeavyTurboLaser"), new Vector3(14f, 0f, -10f), Vector3.up, 72.5f, 87.5f),
        new AddedMount("DualTurbolaser_FinPort", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("DualHeavyTurboLaser"), new Vector3(-28f, 0f, -54f), Vector3.up, -72.5f, 87.5f),
        new AddedMount("DualTurbolaser_FinStarboard", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("DualHeavyTurboLaser"), new Vector3(28f, 0f, -54f), Vector3.up, 72.5f, 87.5f),
        new AddedMount("PointDefense_NeckPort", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense"), new Vector3(-4.5f, 0f, 52f), Vector3.up, 0f, 180f),
        new AddedMount("PointDefense_NeckStarboard", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense"), new Vector3(4.5f, 0f, 52f), Vector3.up, 0f, 180f),
        new AddedMount("PointDefense_KeelPort", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense"), new Vector3(-28f, -12f, -54f), Vector3.down, 0f, 180f),
        new AddedMount("PointDefense_KeelStarboard", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense"), new Vector3(28f, -12f, -54f), Vector3.down, 0f, 180f),
    };

    // Appended after the hangar, which keeps its index: the bow underside and the top of the stern wings, the two
    // sides without point defense above.
    private static readonly AddedMount[] ADDED_AFTER_HANGAR =
    {
        new AddedMount("PointDefense_ChinPort", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense"), new Vector3(-3f, -20f, 62f), Vector3.down, 0f, 180f),
        new AddedMount("PointDefense_ChinStarboard", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense"), new Vector3(3f, -20f, 62f), Vector3.down, 0f, 180f),
        new AddedMount("PointDefense_WingPort", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense"), new Vector3(-41f, -4f, -38f), Vector3.up, 0f, 180f),
        new AddedMount("PointDefense_WingStarboard", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense"), new Vector3(41f, -4f, -38f), Vector3.up, 0f, 180f),
    };

    private static readonly (string Name, HardPointType Type, string Socket)[] SYSTEMS =
    {
        ("ShieldGenerator", HardPointType.ShieldGenerator, "HP_SHL_00_Bone"), // vanilla shield-leech dish on the neck
        ("Engine_Starboard", HardPointType.Engines, "HP_E_00_Bone"),
        ("Engine_Port", HardPointType.Engines, "HP_E_01_Bone"),
    };

    public static string Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Build the Keldabe in Edit Mode.");
        AssetDatabase.Refresh();
        foreach (string path in new[] { VISUAL, VIEW, DATA, WRECK_DATA, ICON, MATERIALS + "/x" })
            EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
        ConfigureArt();
        Vector3 size = BuildVisual();
        string view = BuildView();
        BuildData();
        BuildPreview();
        RenderIcon();
        AssetDatabase.SaveAssets();
        return $"size={size} | {view}";
    }

    // ---------- Art ----------

    /// <summary>Import settings and materials; run alone after changing only textures or material values.</summary>
    public static string ConfigureArt()
    {
        foreach (string stem in new[] { "Albedo", "Normal", "TeamMask", "Lights", "EngineGlow" })
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath($"{TEXTURES}/{NAME}_{stem}.png");
            bool normal = stem == "Normal";
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.flipGreenChannel = normal; // ALAMO normals
            importer.sRGBTexture = !normal && stem != "TeamMask";
            importer.alphaIsTransparency = false;
            importer.mipmapEnabled = true;
            if (stem == "EngineGlow") importer.wrapMode = TextureWrapMode.Clamp;
            var desktop = importer.GetPlatformTextureSettings("Standalone");
            desktop.overridden = true;
            desktop.format = TextureImporterFormat.BC7;
            importer.SetPlatformTextureSettings(desktop);
            importer.SaveAndReimport();
        }

        Material hull = GetMaterial("Keldabe_Hull", SHIP_LIT);
        hull.SetTexture("_BaseMap", Texture("Albedo"));
        hull.SetTexture("_BumpMap", Texture("Normal"));
        hull.SetTexture("_TeamMaskMap", Texture("TeamMask")); // authored alpha of MeshBumpColorize
        hull.SetFloat("_TeamMaskStrength", 1f);
        hull.SetFloat("_TeamLiveryStrength", 0f);
        hull.SetFloat("_Smoothness", 0.25f);
        hull.SetFloat("_Metallic", 0.1f);
        EditorUtility.SetDirty(hull);

        Material lights = GetMaterial("Keldabe_Lights", UnitLightsSetup.OVERLAY_SHADER_NAME);
        lights.SetTexture("_BaseMap", Texture("Lights"));
        lights.SetFloat("_UseTextureAlpha", 0f);
        lights.SetColor("_BaseColor", LIGHT_COLOR);
        EditorUtility.SetDirty(lights);

        Material glow = GetMaterial("Keldabe_EngineGlow", AssetDatabase.LoadAssetAtPath<Shader>(ShipEngineGlowSetup.SHADER_PATH).name);
        glow.SetTexture("_BaseMap", Texture("EngineGlow"));
        glow.SetColor("_BaseColor", new Color(1.6f, 1.6f, 1.6f, 1f));
        EditorUtility.SetDirty(glow);
        AssetDatabase.SaveAssets();

        var model = (ModelImporter)AssetImporter.GetAtPath(MODEL);
        model.globalScale = 1f;
        model.importAnimation = false;
        model.importCameras = model.importLights = false;
        model.isReadable = true;
        model.weldVertices = false;
        model.meshCompression = ModelImporterMeshCompression.Off;
        model.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        foreach (Material material in new[] { hull, lights, glow })
            model.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), material.name), material);
        model.SaveAndReimport();
        return "Keldabe materials saved";
    }

    private static Material GetMaterial(string name, string shader)
    {
        string path = $"{MATERIALS}/{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material;
        material = new Material(Shader.Find(shader));
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    private static Texture2D Texture(string stem)
    {
        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TEXTURES}/{NAME}_{stem}.png");
        if (texture == null) throw new InvalidOperationException("Missing staged texture " + stem);
        return texture;
    }

    private static Vector3 BuildVisual()
    {
        JObject mounts = Mounts();
        var root = new GameObject(NAME);
        try
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(MODEL), root.transform);
            MeshRenderer[] renderers = model.GetComponentsInChildren<MeshRenderer>(true);
            foreach (MeshRenderer renderer in renderers)
            {
                int triangles = renderer.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3;
                if (triangles != (int)mounts["triangles"][renderer.name])
                    throw new InvalidOperationException($"{renderer.name}: {triangles} triangles");
                if (renderer.name == NAME + "_Hull") continue;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            MeshRenderer hull = renderers.Single(r => r.name == NAME + "_Hull");
            Bounds bounds = BoundsOf(Points(root.transform, new[] { hull }));
            // The converter bakes final size and centering: the import must not move or scale anything.
            float expected = (float)mounts["sourceSize"][1] * (float)mounts["unitsPerSourceUnit"];
            if (Mathf.Abs(bounds.size.z - expected) > 0.01f || bounds.center.magnitude > 0.01f)
                throw new InvalidOperationException($"Hull bounds {bounds}, expected length {expected}");

            model.transform.localScale *= LENGTH / bounds.size.z;
            bounds = BoundsOf(Points(root.transform, new[] { hull }));

            float radius = bounds.extents.magnitude;
            float reference = HullRadius(AssetDatabase.LoadAssetAtPath<GameObject>(MARK_REFERENCE_VIEW));
            float mark = MARK_REFERENCE_SCALE * radius / reference;
            Material hullMaterial = hull.sharedMaterial;
            Material lights = AssetDatabase.LoadAssetAtPath<Material>(MATERIALS + "/Keldabe_Lights.mat");
            hullMaterial.SetFloat(UnitLightsHullPairing.MARK_SCALE_PROPERTY, mark);
            lights.SetFloat(UnitLightsHullPairing.MARK_SCALE_PROPERTY, mark);
            lights.SetFloat(UnitLightsHullPairing.OPACITY_SCALE_PROPERTY, hullMaterial.GetFloat(UnitLightsHullPairing.OPACITY_SCALE_PROPERTY));
            lights.SetFloat("_SurfaceOffset", radius * LIGHT_OFFSET_SHARE);
            EditorUtility.SetDirty(hullMaterial);
            EditorUtility.SetDirty(lights);
            PrefabUtility.SaveAsPrefabAsset(root, VISUAL);
            return bounds.size;
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static float HullRadius(GameObject view)
    {
        Object[] listed = Refs(Component(view, "UnitRenderStateComponent"), "meshRenderers");
        Bounds bounds = listed.Cast<MeshRenderer>().Select(r => r.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; });
        return bounds.extents.magnitude;
    }

    // ---------- Gameplay view ----------

    private static string BuildView()
    {
        CopyAsset(DONOR_VIEW, VIEW);
        GameObject root = PrefabUtility.LoadPrefabContents(VIEW);
        Vector3[] nozzles;
        float[] widths;
        string summary;
        try
        {
            root.name = NAME + "ShipView";
            root.transform.localScale = Vector3.one;
            var move = Config(root, "ShipMoveComponent");
            var body = (Transform)move.FindProperty("bodyTransform").objectReferenceValue;
            Object.DestroyImmediate(body.Find(DONOR_VISUAL_CHILD).gameObject);

            // The donor's alert lamps go; SetPowerAbilities places the Keldabe's own. Its HangarComponent stays.
            var bindings = Config(root, "EntityBindings");
            bindings.FindProperty("<WeaponPowerBeacons>k__BackingField").objectReferenceValue = null;
            Save(bindings);
            Object.DestroyImmediate(Component(root, "WeaponPowerBeaconComponent").gameObject);

            var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL), body);
            MeshRenderer[] hull = HullRenderers(visual);
            MeshRenderer[] visible = visual.GetComponentsInChildren<MeshRenderer>(true);
            Vector3[] points = Points(root.transform, hull);
            Vector3[] triangles = Triangles(root.transform, hull);
            Bounds bounds = BoundsOf(points);

            HardPoint[] donorPoints = root.GetComponentsInChildren<HardPoint>(true);
            WeaponHardPoint weaponTemplate = donorPoints.OfType<WeaponHardPoint>().First(p => !PrefabUtility.IsPartOfPrefabInstance(p));
            Transform weaponRoot = Component(root, "WeaponComponent").transform;
            JObject sockets = (JObject)Mounts()["sockets"];
            var all = new List<HardPoint>();
            foreach (Mount mount in WEAPONS)
            {
                Vector3 socket = (Socket(sockets, mount.SocketA) + Socket(sockets, mount.SocketB)) * (0.5f * SocketScale());
                Vector3 position = Surface(socket, Quaternion.Euler(0f, mount.PivotYaw, 0f) * Vector3.forward, triangles);
                all.Add(AddWeapon(weaponTemplate, weaponRoot, mount.Name, mount.Type, all.Count, position, points,
                    mount.PivotYaw, mount.HalfArc, mount.MainBattery));
            }

            foreach (var system in SYSTEMS)
            {
                HardPoint template = donorPoints.First(p => !(p is WeaponHardPoint) && p.HardPointType == system.Type);
                HardPoint point = Object.Instantiate(template, body);
                Vector3 outward = system.Type == HardPointType.Engines ? Vector3.back : Vector3.up;
                Configure(point, system.Name, all.Count, system.Type, Surface(Socket(sockets, system.Socket) * SocketScale(), outward, triangles), points);
                all.Add(point);
            }
            void AddMounts(AddedMount[] mounts)
            {
                foreach (AddedMount mount in mounts)
                    all.Add(AddWeapon(weaponTemplate, weaponRoot, mount.Name, mount.Type, all.Count,
                        Surface(mount.Inside, mount.Outward, triangles), points, mount.PivotYaw, mount.HalfArc,
                        mount.Type == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("DualHeavyTurboLaser")));
            }
            AddMounts(ADDED_WEAPONS);
            HardPoint hangar = Object.Instantiate(donorPoints.First(p => p.HardPointType == HardPointType.Hangar), body);
            Vector3 hangarPosition = Surface(HANGAR_INSIDE, Vector3.down, triangles);
            Configure(hangar, "HangarBay", all.Count, HardPointType.Hangar, hangarPosition, points);
            all.Add(hangar);
            var hangarConfig = Config(root, "HangarComponent");
            hangarConfig.FindProperty("hangarHardPoint").objectReferenceValue = hangar;
            ((Transform)hangarConfig.FindProperty("launchPoint").objectReferenceValue).position = hangarPosition + Vector3.down * HANGAR_LAUNCH_DROP;
            Save(hangarConfig);
            AddMounts(ADDED_AFTER_HANGAR);
            WeaponHardPoint[] weapons = all.OfType<WeaponHardPoint>().ToArray();
            foreach (HardPoint old in donorPoints)
            {
                Transform parent = old.transform.parent;
                Object.DestroyImmediate(old.gameObject);
                if (parent.name.EndsWith("_Arc", StringComparison.Ordinal)) Object.DestroyImmediate(parent.gameObject);
            }

            MonoBehaviour health = Component(root, "HealthComponent");
            SetReferences(health, "<ShipUnits>k__BackingField", all.ToArray());
            SetReferences(Component(root, "WeaponComponent"), "hardPoints", weapons);
            MonoBehaviour entity = Component(root, "EntityBindings");
            Object[] kept = Refs(entity, "<Injectables>k__BackingField").Where(o => o != null && !(o is HardPoint)).ToArray();
            SetReferences(entity, "<Injectables>k__BackingField", all.Cast<Object>().Concat(kept).ToArray());
            SetReferences(Component(root, "Ship"), "explosionHullRenderers", hull);
            var shield = (Shield)new SerializedObject(health).FindProperty("shieldView").objectReferenceValue;
            ShieldHullBaker.Bake(root.transform, shield);
            SetReferences(Component(root, "UnitRenderStateComponent"), "meshRenderers", visible.Append(shield.GetComponent<MeshRenderer>()).ToArray());
            var problems = new StringBuilder();
            UnitLightsSetup.AssignLightRenderers(root, problems);
            if (problems.Length > 0) throw new InvalidOperationException(problems.ToString());
            SetReferences(Component(root, "FogVisibilityComponent"), "renderers",
                root.GetComponentsInChildren<Renderer>(true).Where(r => !(r is SpriteRenderer) && !(r is TrailRenderer)).ToArray());

            var collider = root.GetComponent<BoxCollider>();
            collider.center = bounds.center;
            collider.size = bounds.size;
            float bottom = new[] { -BANK_ANGLE, 0f, BANK_ANGLE }.Min(angle => points.Min(p => (Quaternion.Euler(0f, 0f, angle) * p).y));

            // Selection ring: the visible part spans the hull length × 1.15.
            var selection = Config(root, "SelectionComponent");
            float ring = Mathf.Max(bounds.size.x, bounds.size.z) * RING_MARGIN / RING_VISIBLE_FRACTION;
            selection.FindProperty("ringSize").vector2Value = Vector2.one * ring;
            ((Transform)selection.FindProperty("selectionRoot").objectReferenceValue).localPosition = new Vector3(0f, bottom - 2f, 0f);
            var selected = (SpriteRenderer)selection.FindProperty("selectedRenderer").objectReferenceValue;
            Vector3 sprite = selected.sprite.bounds.size;
            selected.transform.localScale = new Vector3(ring / sprite.x, ring / sprite.y, 1f);
            Save(selection);

            JArray faces = (JArray)Mounts()["nozzles"];
            nozzles = faces.Select(face => Vector(face["center"]) * SocketScale()).ToArray();
            widths = faces.Select(face => (float)face["width"] * SocketScale()).ToArray();
            summary = string.Join("; ", all.Select(p => $"{p.Id} {p.name} {root.transform.InverseTransformPoint(p.transform.position):F1}"));
            PrefabUtility.SaveAsPrefabAsset(root, VIEW);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
        ShipEnginePlumeSetup.Apply(VIEW, nozzles, widths);
        return summary + " |" + ShipEngineGlowSetup.Apply(VIEW);
    }

    private static WeaponHardPoint AddWeapon(WeaponHardPoint template, Transform weaponRoot, string name, WeaponType type, int id,
        Vector3 position, Vector3[] hull, float pivotYaw, float halfArc, bool mainBattery)
    {
        var pivot = new GameObject(name + "_Arc").transform;
        pivot.SetParent(weaponRoot, false);
        pivot.localRotation = Quaternion.Euler(0f, pivotYaw, 0f);
        WeaponHardPoint point = Object.Instantiate(template, pivot);
        Configure(point, name, id, HardPointType.Weapon, position, hull);
        var config = new SerializedObject(point);
        config.FindProperty("<WeaponType>k__BackingField").intValue = (int)type;
        config.FindProperty("yAxisRange.<Min>k__BackingField").floatValue = -halfArc;
        config.FindProperty("yAxisRange.<Max>k__BackingField").floatValue = halfArc;
        config.FindProperty("mainBattery").boolValue = mainBattery;
        Save(config);
        return point;
    }

    private static void Configure(HardPoint point, string name, int id, HardPointType type, Vector3 position, Vector3[] hull)
    {
        point.name = name;
        point.transform.localScale = Vector3.one;
        point.transform.localRotation = Quaternion.identity;
        point.transform.position = position; // the contents root sits at the origin with unit scale
        var config = new SerializedObject(point);
        config.FindProperty("<Id>k__BackingField").intValue = id;
        config.FindProperty("<HardPointType>k__BackingField").intValue = (int)type;
        config.FindProperty("healthOverride").floatValue = 0f;
        config.FindProperty("healthWeight").floatValue = 1f;
        config.FindProperty("unlockLevel").intValue = 1;
        config.FindProperty("destroyedVfxScale").floatValue = 1f;
        var anchor = (Transform)config.FindProperty("destroyedVfxAnchor").objectReferenceValue;
        anchor.position = hull.OrderBy(vertex => (vertex - position).sqrMagnitude).First();
        anchor.localScale = Vector3.one;
        Save(config);
    }

    /// <summary>The socket, moved out of the hull along <paramref name="direction"/> when it sits inside it.</summary>
    private static Vector3 Surface(Vector3 socket, Vector3 direction, Vector3[] triangles)
    {
        float exit = 0f;
        for (int i = 0; i < triangles.Length; i += 3)
        {
            Vector3 ab = triangles[i + 1] - triangles[i], ac = triangles[i + 2] - triangles[i];
            Vector3 p = Vector3.Cross(direction, ac);
            float determinant = Vector3.Dot(ab, p);
            if (Mathf.Abs(determinant) < 1e-7f) continue;
            Vector3 t = socket - triangles[i];
            float u = Vector3.Dot(t, p) / determinant;
            Vector3 q = Vector3.Cross(t, ab);
            float v = Vector3.Dot(direction, q) / determinant;
            if (u < 0f || v < 0f || u + v > 1f) continue;
            exit = Mathf.Max(exit, Vector3.Dot(ac, q) / determinant);
        }
        return exit > 0f ? socket + direction * (exit + MUZZLE_CLEARANCE) : socket;
    }

    private static Vector3[] Triangles(Transform space, MeshRenderer[] renderers) => renderers.SelectMany(renderer =>
    {
        Mesh mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
        Vector3[] vertices = mesh.vertices;
        return mesh.triangles.Select(index => space.InverseTransformPoint(renderer.transform.TransformPoint(vertices[index])));
    }).ToArray();

    // ---------- Data, wreck, preview, icon ----------

    private static void BuildData()
    {
        UnitWreckVfx wreckView = ShipWreckBuilder.Build(VIEW);
        CopyAsset(DONOR_WRECK, WRECK_DATA);
        var wreck = Load(WRECK_DATA);
        wreck.FindProperty("prefab.m_AssetGUID").stringValue = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(wreckView));
        Save(wreck);

        CopyAsset(DONOR_DATA, DATA);
        var data = Load(DATA);
        Set(data, "Hull", HULL);
        Set(data, "Shields", SHIELDS);
        // Underworld hardpoints split hull x 2.0 instead of x 1.35 (user 2026-12-23).
        Set(data, "HardPointBudgetMultiplier", 1.5f);
        Set(data, "Speed", SPEED);
        Set(data, "BodyRotationMaxAngle", BANK_ANGLE);
        Set(data, "WeaponDamageMultiplier", WEAPON_DAMAGE_MULTIPLIER);
        data.FindProperty("<HeightTier>k__BackingField").intValue = (int)HEIGHT_TIER;
        data.FindProperty("<ShipClass>k__BackingField").intValue = (int)ShipClass.Capital;
        // The hull is twice as thick as the donor's: LowMid overlaps ships of the tiers above and below (ShipHeightTierTests).
        data.FindProperty("<HeightTier>k__BackingField").intValue = (int)ShipHeightTier.Low;
        data.FindProperty("<Wreck>k__BackingField").objectReferenceValue = wreck.targetObject;
        data.FindProperty("shieldRegenTiers").objectReferenceValue = AssetDatabase.LoadAssetAtPath<ScriptableObject>(SHIELD_REGEN_TIERS);
        SetAbilities(data);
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
        SerializedProperty loadout = data.FindProperty("weaponLoadout");
        var groups = WEAPONS.Select(mount => mount.Type).Concat(ADDED_WEAPONS.Concat(ADDED_AFTER_HANGAR).Select(mount => mount.Type))
            .GroupBy(type => type).ToArray();
        loadout.arraySize = groups.Length;
        for (int i = 0; i < groups.Length; i++)
        {
            loadout.GetArrayElementAtIndex(i).FindPropertyRelative("weaponType").intValue = (int)groups[i].Key;
            loadout.GetArrayElementAtIndex(i).FindPropertyRelative("count").intValue = groups[i].Count();
        }

        // Same measurements as the Bake Hull Heights / Bake Vision Hulls tools, for this ship only.
        GameObject view = AssetDatabase.LoadAssetAtPath<GameObject>(VIEW);
        MethodInfo measure = typeof(ShipHullHeightBaker).GetMethod("MeasureHull", BindingFlags.NonPublic | BindingFlags.Static);
        object[] arguments = { view, BANK_ANGLE, null };
        var banked = (Bounds)measure.Invoke(null, arguments);
        var level = (Bounds)arguments[2];
        Set(data, "HullBottom", banked.min.y);
        Set(data, "HullTop", banked.max.y);
        Set(data, "HullHalfLength", Mathf.Max(-level.min.z, level.max.z));
        Set(data, "HullHalfWidth", Mathf.Max(-level.min.x, level.max.x));
        Vector2[] vision = ShipVisionHullBaker.MeasureHull(view);
        SerializedProperty visionHull = data.FindProperty("visionHull");
        visionHull.arraySize = vision.Length;
        for (int i = 0; i < vision.Length; i++) visionHull.GetArrayElementAtIndex(i).vector2Value = vision[i];
        Set(data, "NavigationRadius", Mathf.Ceil(vision.Max(p => p.magnitude)) + 2f);
        Save(data);
    }

    private static void BuildPreview()
    {
        CopyAsset(DONOR_PREVIEW, PREVIEW);
        GameObject root = PrefabUtility.LoadPrefabContents(PREVIEW);
        try
        {
            root.name = NAME + "ReinforcementView";
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            root.transform.localScale = Vector3.one;
            foreach (Transform child in root.transform.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL), root.transform);
            var hologram = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/Vfx/Hologram.mat");
            MeshRenderer[] hull = HullRenderers(visual);
            foreach (MeshRenderer renderer in visual.GetComponentsInChildren<MeshRenderer>(true))
            {
                renderer.enabled = hull.Contains(renderer);
                if (renderer.enabled) renderer.sharedMaterial = hologram;
            }
            MonoBehaviour spawn = Component(root, "UnitSpawnView");
            var config = new SerializedObject(spawn);
            config.FindProperty("hologramMaterial").objectReferenceValue = hologram;
            Save(config);
            SetReferences(spawn, "meshRenderers", hull);
            Bounds bounds = BoundsOf(Points(root.transform, hull));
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

    /// <summary>Same camera angle, field of view and light as ShipIconGenerator, in a preview scene.</summary>
    private static void RenderIcon()
    {
        const int SIZE = 512;
        var scene = EditorSceneManager.NewPreviewScene();
        var target = new RenderTexture(SIZE, SIZE, 24, RenderTextureFormat.ARGB32);
        var texture = new Texture2D(SIZE, SIZE, TextureFormat.RGBA32, false);
        try
        {
            var ship = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL), scene);
            Bounds bounds = HullRenderers(ship)[0].bounds;
            Camera camera = AddToScene<Camera>("IconCamera", scene);
            camera.scene = scene;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.fieldOfView = 35f;
            float extent = Mathf.Max(bounds.extents.x, bounds.extents.y, bounds.extents.z);
            camera.nearClipPlane = extent * 0.01f;
            camera.farClipPlane = extent * 20f;
            camera.transform.rotation = Quaternion.Euler(40.76f, 125f, 0f);
            float distance = extent / Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.02f;
            camera.transform.position = bounds.center - camera.transform.forward * distance;
            Light light = AddToScene<Light>("IconLight", scene);
            light.type = LightType.Directional;
            light.intensity = 1.6f;
            light.transform.rotation = Quaternion.Euler(45f, 140f, 0f);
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

    private static T AddToScene<T>(string name, UnityEngine.SceneManagement.Scene scene) where T : Component
    {
        var gameObject = new GameObject(name);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(gameObject, scene);
        return gameObject.AddComponent<T>();
    }

    // ---------- Registration ----------

    public static string Register()
    {
        const int TYPE = (int)KnownShips.KELDABE;
        var icon = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
        if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(icon, out string iconGuid, out long localId))
            throw new InvalidOperationException("Missing icon sprite " + ICON);
        string iconKey = iconGuid + ":" + localId;

        var audio = Load("Assets/Settings/Data/Models/Audio/ShipSfxData.asset");
        CloneRow(audio.FindProperty("ships.keyValue"), (int)AUDIO_DONOR, TYPE);
        Save(audio);

        var settings = AddressableAssetSettingsDefaultObject.Settings;
        void Address(string path, string group, string address)
        {
            var owner = settings.FindGroup(group);
            settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(path), owner).address = address;
            EditorUtility.SetDirty(owner);
        }
        Address(VIEW, UNIT_GROUP, NAME + "ShipView");
        Address(PREVIEW, UNIT_GROUP, NAME + "ReinforcementView");
        Address("Assets/Prefabs/Models/Wrecks/KeldabeWreckView.prefab", UNIT_GROUP, NAME + "WreckView");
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

        var faction = Load(FACTION);
        SerializedProperty unit = Entry(faction.FindProperty("ships.keyValue"), TYPE);
        unit.FindPropertyRelative("displayName").stringValue = DISPLAY_NAME;
        unit.FindPropertyRelative("<Name>k__BackingField").stringValue = FULL_NAME;
        unit.FindPropertyRelative("role").stringValue = ROLE;
        unit.FindPropertyRelative("description").stringValue = string.Empty; // as every current roster entry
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

        // Anchor, Quality: since the 2026-12-23 buff it has the faction's best hull and damage together (the Aggressor
        // is a standoff ship and holds the Artillery job).
        var jobs = Load("Assets/Settings/Data/AI/FleetJobs/UnderworldFleetJobs.asset");
        SerializedProperty entries = jobs.FindProperty("entries");
        int job = Enumerable.Range(0, entries.arraySize)
            .Where(i => entries.GetArrayElementAtIndex(i).FindPropertyRelative("ship").intValue == TYPE).DefaultIfEmpty(-1).First();
        if (job < 0) job = entries.arraySize++;
        SerializedProperty fleetJob = entries.GetArrayElementAtIndex(job);
        fleetJob.FindPropertyRelative("job").intValue = (int)FleetJob.Anchor;
        fleetJob.FindPropertyRelative("grade").intValue = (int)FleetJobGrade.Quality;
        fleetJob.FindPropertyRelative("ship").intValue = TYPE;
        fleetJob.FindPropertyRelative("squadron").intValue = 0;
        Save(jobs);
        AssetDatabase.SaveAssets();
        string synced = ShipReinforcementPreviewSync.Sync(KnownShips.KELDABE, AssetDatabase.LoadAssetAtPath<GameObject>(VIEW));
        return $"Registered Keldabe {TYPE}; preview sync: {synced}";
    }

    /// <summary>
    /// The alert lamps Power to Weapons needs, and both abilities in the ship data. Run after <see cref="Build"/>, which
    /// rebuilds the view without lamps; also an entry point of its own, so it applies without rebuilding the ship.
    /// </summary>
    public static string SetPowerAbilities()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(VIEW);
        try
        {
            // WeaponPowerBeaconSetup parents the lamps to a body with this name, so they bank with the hull.
            ((Transform)Config(root, "ShipMoveComponent").FindProperty("bodyTransform").objectReferenceValue).name = "BankingBody";
            PrefabUtility.SaveAsPrefabAsset(root, VIEW);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
        var lamps = (string)typeof(WeaponPowerBeaconSetup).GetMethod("Apply", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new object[] { VIEW });
        var data = Load(DATA);
        SetAbilities(data);
        Save(data);
        AssetDatabase.SaveAssets();
        return lamps;
    }

    private static void SetAbilities(SerializedObject data)
    {
        SerializedProperty abilities = data.FindProperty("abilities");
        abilities.arraySize = ABILITIES.Length;
        for (int i = 0; i < ABILITIES.Length; i++) abilities.GetArrayElementAtIndex(i).intValue = (int)ABILITIES[i];
    }

    /// <summary>
    /// Role flags from the shared rules. Needs the registered roster entry; run it again once the faction has three
    /// capitals, because the median then compares within the faction.
    /// </summary>
    public static string SetRoles()
    {
        List<ShipRoleEntry> roster = ShipRoleRoster.Load();
        ShipRoleEntry entry = roster.Single(e => e.IsOwner && e.Ship.name == NAME + "ShipData");
        var weapons = AssetDatabase.LoadAssetAtPath<WeaponsData>("Assets/Settings/Data/Models/Weapon/WeaponsData.asset");
        UnitRole roles = ShipRoleRules.Propose(entry, ShipRoleRoster.ClassMates(roster, entry), weapons);
        var data = Load(DATA);
        data.FindProperty("roles").intValue = (int)roles;
        Save(data);
        AssetDatabase.SaveAssets();
        return $"Roles {roles}; {ShipRoleRules.TotalDamage(entry.Ship, weapons):F0} damage/s";
    }

    // ---------- Helpers ----------

    private static JObject Mounts() => JObject.Parse(File.ReadAllText(MOUNTS));
    private static Vector3 Vector(JToken row) => new Vector3((float)row[0], (float)row[1], (float)row[2]);

    /// <summary>Mounts.json holds the converted size; the visual is scaled from there to <see cref="LENGTH"/>.</summary>
    private static float SocketScale()
    {
        JObject mounts = Mounts();
        return LENGTH / ((float)mounts["sourceSize"][1] * (float)mounts["unitsPerSourceUnit"]);
    }

    private static Vector3 Socket(JObject sockets, string name) => Vector(sockets.Properties()
        .Single(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)).Value);

    private static void Set(SerializedObject data, string name, float value) =>
        data.FindProperty("<" + name + ">k__BackingField").floatValue = value;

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

    /// <summary>A rerun overwrites the target in place, so its GUID and every registration stay valid.</summary>
    private static void CopyAsset(string source, string target)
    {
        if (!File.Exists(target))
        {
            if (!AssetDatabase.CopyAsset(source, target)) throw new InvalidOperationException($"CopyAsset failed: {source} -> {target}");
        }
        else if (target.EndsWith(".prefab", StringComparison.Ordinal))
        {
            GameObject donor = PrefabUtility.LoadPrefabContents(source);
            try { PrefabUtility.SaveAsPrefabAsset(donor, target); }
            finally { PrefabUtility.UnloadPrefabContents(donor); }
        }
        else
        {
            var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(target);
            EditorUtility.CopySerialized(AssetDatabase.LoadAssetAtPath<ScriptableObject>(source), asset);
            asset.name = Path.GetFileNameWithoutExtension(target);
            EditorUtility.SetDirty(asset);
        }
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
