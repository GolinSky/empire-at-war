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
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Editor;
using EmpireAtWar.Editor.Rendering;
using EmpireAtWar.Editor.Ship;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Builds and registers the underworld Aggressor-class Star Destroyer (ShipType 403) from the staged FBX.
/// Run in order: unity command script run --file Tools/Blender/Aggressor/BuildAggressor.cs --entry AggressorBuilder.Art,
/// then .Build, then Render.cs, then .Register. Every step rewrites its own assets and can run again.
/// </summary>
public static class AggressorBuilder
{
    private const string NAME = "Aggressor";
    private const int SHIP_TYPE = 403;
    private const string FACTION = "Underworld";
    private const string ART = "Assets/Art/{0}UnderworldShips/Aggressor";
    private const string SHIPS = "Assets/Prefabs/Models/Ships/Underworld/";
    public const string VISUAL = SHIPS + "Models/Aggressor.prefab";
    public const string VIEW = SHIPS + "View/AggressorShipView.prefab";
    public const string DATA = "Assets/Settings/Data/Ship/Underworld/AggressorShipData.asset";
    public const string WRECK_DATA = "Assets/Settings/Data/Models/Wrecks/Underworld/AggressorWreckData.asset";
    public const string WRECK = "Assets/Prefabs/Models/Wrecks/AggressorWreckView.prefab";
    public const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/AggressorReinforcementView.prefab";
    public const string ICON = "Assets/Art/Textures/Ui/Icons/ShipIcon/Underworld/AggressorIcon.png";
    private const string SHIELD_REGEN = "Assets/Settings/Data/Ship/Underworld/UnderworldShipShieldRegenTiersData.asset";
    private const string FACTION_ASSET = "Assets/Settings/Data/Factions/Underworld/UnderworldFaction.asset";

    // ISD I: the plan's peer and the donor of the prefab wiring, data defaults and sounds.
    private const string DONOR_VIEW = "Assets/Prefabs/Models/Ships/Empire/View/ISDIShipView.prefab";
    private const string DONOR_VISUAL_CHILD = "ISDI";
    private const string DONOR_DATA = "Assets/Settings/Data/Ship/Empire/ISDIShipData.asset";
    private const string DONOR_WRECK = "Assets/Settings/Data/Models/Wrecks/Empire/ISDIWreckData.asset";
    private const string DONOR_PREVIEW = "Assets/Prefabs/Ui/Reinforcement/ISDIReinforcementView.prefab";
    private const int DONOR_SHIP_TYPE = 201;

    // "Similar in size to an Imperial-class Star Destroyer": between the ISD I (168) and the Tector (180).
    public const float LENGTH = 175f;
    // Positions below were measured on the hull at this length; SCALE carries them to LENGTH.
    private const float MEASURED_LENGTH = 147.6432f;
    private const float SCALE = LENGTH / MEASURED_LENGTH;
    private const string SHIP_LIT = "EmpireAtWar/Ship Lit";
    private const float RING_VISIBLE_FRACTION = 1038f / 1254f;
    private const float RING_MARGIN = 1.15f;
    private const float LIGHT_OFFSET_PER_RADIUS = 0.0015f;
    // Gamma value. White measured 0.0026 light per hull pixel (FarNear, 12 views); x3.65 linear brings it near 0.010.
    private const float LIGHT_COLOR = 1.8f;

    // Plan values (Underworld_And_Black_Sun_Import). Level and max count copy the ISD I.
    private const float HULL = 32000f, SHIELDS = 12000f, SPEED = 25f;
    private const int PRICE = 9000, BUILD_TIME = 58, CAPACITY = 10, LEVEL = 4, MAX_COUNT = 3;

    // Order = ShipUnits index = hardpoint id: add new mounts at the end (damage is routed by index).
    private static readonly Mount[] MOUNTS =
    {
        new Mount("TurbolaserLeft", "MuzzleB_01", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyOctupleTurbolaser"), -135f, 20f),
        new Mount("TurbolaserRight", "MuzzleB_00", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyOctupleTurbolaser"), -20f, 135f),
        new Mount("ShieldGenerator", "HP_Shld_00_Bone", HardPointType.ShieldGenerator),
        new Mount("Engines", "HP_E_MainEngines", HardPointType.Engines),
        // One combo: the ion salvo leads the plasma salvo (salvoFollower), so both arcs stay equal. 40 degrees is the source value.
        new Mount("IonMegaCannon", "MuzzleA_00", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("AggressorIonMegaCannon"), -20f, 20f),
        new Mount("PlasmaMegaCannon", "MuzzleA_01", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("AggressorPlasmaMegaCannon"), -20f, 20f),
        // Launchers sit on the slotted ports painted on the hull flanks: upper forward pair, lower midship pair.
        new Mount("MissileLauncherForwardLeft", new Vector3(-5.63f, 3.88f, 14.37f), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyDualMissileLauncher"), -160f, 15f),
        new Mount("MissileLauncherForwardRight", new Vector3(5.63f, 3.88f, 14.37f), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyDualMissileLauncher"), -15f, 160f),
        new Mount("MissileLauncherAftLeft", new Vector3(-10.27f, -7.43f, -19.92f), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyDualMissileLauncher"), -160f, 15f),
        new Mount("MissileLauncherAftRight", new Vector3(10.27f, -7.43f, -19.92f), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyDualMissileLauncher"), -15f, 160f),
        // Point defense: bow deck, wing decks and the belly of the lower engine boom (aft and ventral side).
        new Mount("PointDefenseBowLeft", new Vector3(-3f, 11.4f, 50f), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense"), -180f, 180f),
        new Mount("PointDefenseBowRight", new Vector3(3f, 11.4f, 50f), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense"), -180f, 180f),
        new Mount("PointDefenseWingLeft", new Vector3(-24f, -2.2f, -10f), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense"), -180f, 180f),
        new Mount("PointDefenseWingRight", new Vector3(24f, -2.2f, -10f), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense"), -180f, 180f),
        new Mount("PointDefenseAftLeft", new Vector3(-3.6f, -17.37f, -44f), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense"), -180f, 180f),
        new Mount("PointDefenseAftRight", new Vector3(3.6f, -17.37f, -44f), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense"), -180f, 180f),
    };

    // Nozzle exits measured on the hull mesh (root space, MEASURED_LENGTH hull): the cone rims of the four main engines
    // and the four small ones. The source has particle exhausts only, so the glow uses the project's shared disc.
    private static readonly Vector3[] MAIN_NOZZLES =
    {
        new Vector3(0f, 7.75f, -64.75f), new Vector3(0f, 2.24f, -50.69f),
        new Vector3(0f, -8.51f, -50.69f), new Vector3(0f, -13.88f, -64.75f),
    };
    private static readonly Vector3[] SMALL_NOZZLES =
    {
        new Vector3(-8.18f, 1.13f, -37.34f), new Vector3(8.18f, 1.13f, -37.34f),
        new Vector3(-8.18f, -7.31f, -37.34f), new Vector3(8.18f, -7.31f, -37.34f),
    };
    private const float MAIN_DIAMETER = 4.4f, SMALL_DIAMETER = 2.9f;
    private const float DISC_INSET = 0.2f; // forward of the rim, so the disc sits in the nozzle mouth
    private const float CAPITAL_PLUME_WIDTH = 0.45f; // x nozzle diameter (SHIP_ENGINE_TRAIL_GUIDE)
    private const string GLOW_MESH = "Assets/Art/Models/EmpireShips/EngineGlowDisc.asset";
    private const string GLOW_MATERIAL = "Assets/Art/Materials/Models/EngineGlow_Yellow.mat";

    private static IEnumerable<(Vector3 Position, float Diameter)> ExhaustDiscs() =>
        MAIN_NOZZLES.Select(n => ((n + Vector3.forward * DISC_INSET) * SCALE, MAIN_DIAMETER * SCALE * 0.9f))
            .Concat(SMALL_NOZZLES.Select(n => ((n + Vector3.forward * DISC_INSET) * SCALE, SMALL_DIAMETER * SCALE * 0.9f)));

    private readonly struct Mount
    {
        public readonly string Name, Socket;
        public readonly HardPointType Type;
        public readonly WeaponType Weapon;
        public readonly float Min, Max;
        public readonly Vector3 Point;

        public Mount(string name, string socket, HardPointType type)
        {
            Name = name; Socket = socket; Type = type; Weapon = default; Min = Max = 0f; Point = default;
        }

        public Mount(string name, string socket, WeaponType weapon, float min, float max)
        {
            Name = name; Socket = socket; Type = HardPointType.Weapon; Weapon = weapon; Min = min; Max = max;
            Point = default;
        }

        /// <summary>A mount without source socket, at a measured hull-surface point.</summary>
        public Mount(string name, Vector3 point, WeaponType weapon, float min, float max)
            : this(name, (string)null, weapon, min, max) => Point = point * SCALE;

        public bool IsWeapon => Type == HardPointType.Weapon;
    }

    // ---------- Art ----------

    public static string Art()
    {
        RequireEditMode();
        AssetDatabase.Refresh();
        string textures = string.Format(ART, "Textures/Models/"), materials = string.Format(ART, "Materials/Models/");
        EnsureFolder(materials);
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { textures }))
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid));
            if (importer.assetPath.EndsWith("_AO.png", StringComparison.Ordinal)) continue; // baked by ShipAoBaker, linear
            bool normal = importer.assetPath.EndsWith("_Normal.png", StringComparison.Ordinal);
            bool mask = importer.assetPath.EndsWith("_TeamMask.png", StringComparison.Ordinal);
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = !normal && !mask;
            importer.flipGreenChannel = normal;
            importer.alphaSource = TextureImporterAlphaSource.None;
            importer.mipmapEnabled = true;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }

        Material hull = GetMaterial(materials + "/Aggressor_Hull.mat", SHIP_LIT);
        hull.SetTexture("_BaseMap", Texture(textures, "Aggressor_Hull"));
        hull.SetTexture("_BumpMap", Texture(textures, "Aggressor_Hull_Normal"));
        hull.EnableKeyword("_NORMALMAP");
        hull.SetColor("_BaseColor", Color.white);
        hull.SetTexture("_TeamMaskMap", Texture(textures, "Aggressor_Hull_TeamMask"));
        hull.SetFloat("_TeamMaskStrength", 1f);
        hull.SetFloat("_TeamLiveryStrength", 0f);
        hull.SetFloat("_Smoothness", 0.25f);
        hull.SetFloat("_Metallic", 0.1f);
        EditorUtility.SetDirty(hull);

        Material lights = GetMaterial(materials + "/Aggressor_Lights.mat", UnitLightsSetup.OVERLAY_SHADER_NAME);
        lights.SetTexture("_BaseMap", Texture(textures, "Aggressor_Lights"));
        lights.SetFloat("_UseTextureAlpha", 0f);
        lights.SetColor("_BaseColor", new Color(LIGHT_COLOR, LIGHT_COLOR, LIGHT_COLOR, 1f));
        lights.SetFloat("_HullDamageMarkScale", hull.GetFloat("_HullDamageMarkScale"));
        lights.SetFloat("_HullDamageOpacityScale", hull.GetFloat("_HullDamageOpacityScale"));
        EditorUtility.SetDirty(lights);

        string fbx = string.Format(ART, "Models/") + "/Aggressor.fbx";
        var model = (ModelImporter)AssetImporter.GetAtPath(fbx);
        model.globalScale = 0.02f;
        model.preserveHierarchy = true;
        model.importAnimation = false;
        model.isReadable = true;
        model.weldVertices = true;
        model.importNormals = ModelImporterNormals.Import;
        model.meshCompression = ModelImporterMeshCompression.Off;
        model.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Aggressor_Hull"), hull);
        model.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Aggressor_Lights"), lights);
        AssetDatabase.SaveAssets();
        model.SaveAndReimport();
        return Visual();
    }

    /// <summary>The scaled geometry prefab alone. Enough after a length change: textures and FBX stay untouched.</summary>
    public static string Visual()
    {
        RequireEditMode();
        string fbx = string.Format(ART, "Models/") + "/Aggressor.fbx";
        var lights = AssetDatabase.LoadAssetAtPath<Material>(string.Format(ART, "Materials/Models/") + "/Aggressor_Lights.mat");
        lights.SetFloat("_SurfaceOffset", LENGTH * 0.5f * LIGHT_OFFSET_PER_RADIUS);
        EditorUtility.SetDirty(lights);
        EnsureFolder(Path.GetDirectoryName(VISUAL).Replace('\\', '/'));
        var root = new GameObject(NAME);
        try
        {
            var geometry = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(fbx), root.transform);
            PrefabUtility.UnpackPrefabInstance(geometry, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            geometry.name = "Geometry";
            Bounds bounds = BoundsOf(Points(root.transform, HullRenderers(root)));
            Transform[] sockets = root.GetComponentsInChildren<Transform>(true);
            if (Local(root, sockets, "HP_E_Bone").z > Local(root, sockets, "MuzzleA_00").z)
                throw new InvalidOperationException("The bow must face +Z.");
            geometry.transform.localScale *= LENGTH / bounds.size.z;
            bounds = BoundsOf(Points(root.transform, HullRenderers(root)));
            geometry.transform.localPosition = -bounds.center;
            foreach (MeshRenderer renderer in UnitLightsSetup.LightRenderers(root))
            {
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            foreach ((Vector3 position, float diameter) in ExhaustDiscs())
            {
                var disc = new GameObject("EngineGlowDisc");
                disc.transform.SetParent(root.transform, false);
                disc.transform.localPosition = position;
                disc.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                disc.transform.localScale = Vector3.one * diameter;
                disc.AddComponent<MeshFilter>().sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(GLOW_MESH);
                var renderer = disc.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(GLOW_MATERIAL);
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            bounds = BoundsOf(Points(root.transform, HullRenderers(root)));
            PrefabUtility.SaveAsPrefabAsset(root, VISUAL);
            AssetDatabase.SaveAssets();
            return $"Aggressor visual: size {bounds.size} center {bounds.center}; " + string.Join("; ", MOUNTS.Where(m => m.Socket != null).Select(m =>
                m.Name + " " + Local(root, sockets, m.Socket)));
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>Gives both mega-cannons the range of the Heavy Dual Missile Launcher. Damage and reload stay.</summary>
    public static string Cannons()
    {
        RequireEditMode();
        const string WEAPONS = "Assets/Settings/Data/Models/Weapon/WeaponsData.asset";
        var asset = AssetDatabase.LoadAssetAtPath<WeaponsData>(WEAPONS);
        float target = asset.GetProfile(EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyDualMissileLauncher")).Range;
        var data = new SerializedObject(asset);
        SerializedProperty rows = data.FindProperty("weapons");
        foreach (WeaponType type in new[] { EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("AggressorIonMegaCannon"), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("AggressorPlasmaMegaCannon") })
        {
            SerializedProperty row = Enumerable.Range(0, rows.arraySize).Select(rows.GetArrayElementAtIndex)
                .Single(r => r.FindPropertyRelative("weaponType").intValue == (int)type);
            SerializedProperty multiplier = row.FindPropertyRelative("rangeMultiplier");
            float current = asset.GetProfile(type).Range;
            if (Mathf.Abs(current - target) > 0.01f) multiplier.floatValue *= target / current;
            SerializedProperty reason = row.FindPropertyRelative("reason");
            reason.stringValue = reason.stringValue.Replace("at heavy turbolaser range", "at heavy missile launcher range");
        }
        Save(data);
        AssetDatabase.SaveAssets();
        return $"Mega-cannon range set to {target}";
    }

    // ---------- Gameplay view, data, wreck, placement preview ----------

    public static string Build()
    {
        RequireEditMode();
        EnsureFolder(Path.GetDirectoryName(VIEW).Replace('\\', '/'));
        EnsureFolder(Path.GetDirectoryName(DATA).Replace('\\', '/'));
        EnsureFolder(Path.GetDirectoryName(WRECK_DATA).Replace('\\', '/'));
        Fit fit = BuildView();
        ShipEnginePlumeSetup.Apply(VIEW, MAIN_NOZZLES.Select(n => n * SCALE).ToArray(),
            MAIN_NOZZLES.Select(_ => MAIN_DIAMETER * SCALE * CAPITAL_PLUME_WIDTH).ToArray());
        string glow = ShipEngineGlowSetup.Apply(VIEW);
        BuildData(fit);
        BuildPreview(fit.Bounds);
        AssetDatabase.SaveAssets();
        return $"view size {fit.Bounds.size} radius {fit.Radius} heights {fit.Bottom:F2}..{fit.Top:F2}; {glow}; {fit.Lights}";
    }

    private struct Fit
    {
        public Bounds Bounds;
        public float Bottom, Top, Radius;
        public string Lights;
    }

    private static Fit BuildView()
    {
        // The donor is edited in memory and saved at the Aggressor path, so a rerun keeps this prefab's GUID.
        GameObject root = PrefabUtility.LoadPrefabContents(DONOR_VIEW);
        try
        {
            root.name = NAME + "ShipView";
            root.transform.localScale = Vector3.one;
            var body = (Transform)Config(root, "ShipMoveComponent").FindProperty("bodyTransform").objectReferenceValue;
            Object.DestroyImmediate(body.Find(DONOR_VISUAL_CHILD).gameObject);
            body.localPosition = Vector3.zero;
            body.localRotation = Quaternion.identity;
            body.localScale = Vector3.one;
            HardPoint[] donorPoints = root.GetComponentsInChildren<HardPoint>(true);

            // No hangar, no weapon-power ability, no donor exhaust particles.
            foreach (GameObject part in new[]
                     {
                         root.transform.Find("Engines").gameObject, Component(root, "HangarComponent").gameObject,
                         body.Find("HangarLaunchPoint").gameObject, Component(root, "WeaponPowerBeaconComponent").gameObject,
                     })
                Object.DestroyImmediate(part);
            var bindings = Config(root, "EntityBindings");
            bindings.FindProperty("<Hangar>k__BackingField").objectReferenceValue = null;
            bindings.FindProperty("<WeaponPowerBeacons>k__BackingField").objectReferenceValue = null;
            Save(bindings);
            var dialog = Config(root, "AudioDialogShipComponent");
            dialog.FindProperty("voicedAbility").intValue = 0;
            dialog.FindProperty("abilityVoice").objectReferenceValue = null;
            Save(dialog);

            var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL), body);
            Transform[] sockets = visual.GetComponentsInChildren<Transform>(true);
            MeshRenderer[] hull = HullRenderers(visual);
            Vector3[] points = Points(root.transform, hull);
            Bounds bounds = BoundsOf(points);

            var units = new List<HardPoint>();
            foreach (Mount mount in MOUNTS)
            {
                HardPoint template = mount.IsWeapon
                    ? donorPoints.OfType<WeaponHardPoint>().First()
                    : donorPoints.First(p => !(p is WeaponHardPoint) && p.HardPointType == mount.Type);
                HardPoint point = Object.Instantiate(template, body);
                point.name = mount.Name;
                Vector3 muzzle = mount.Socket == null ? mount.Point
                    : root.transform.InverseTransformPoint(sockets.Single(t => t.name == mount.Socket).position);
                // Source bow-cannon muzzle bones sit 3-4 units inside the barrel; shots start at the hardpoint transform.
                if (mount.Name.EndsWith("MegaCannon", StringComparison.Ordinal))
                    muzzle.z = Points(root.transform, hull.Where(r => r.name == mount.Name).ToArray()).Max(p => p.z);
                point.transform.SetPositionAndRotation(root.transform.TransformPoint(muzzle), root.transform.rotation);
                point.transform.localScale = Vector3.one;
                Configure(root.transform, point, mount, units.Count, points);
                units.Add(point);
            }
            foreach (HardPoint old in donorPoints) Object.DestroyImmediate(old.gameObject);
            WeaponHardPoint Cannon(WeaponType type) => units.OfType<WeaponHardPoint>().Single(w => w.WeaponType == type);
            var ion = new SerializedObject(Cannon(EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("AggressorIonMegaCannon")));
            ion.FindProperty("salvoFollower").objectReferenceValue = Cannon(EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("AggressorPlasmaMegaCannon"));
            Save(ion);

            MonoBehaviour health = Component(root, "HealthComponent");
            SetReferences(health, "<ShipUnits>k__BackingField", units);
            SetReferences(Component(root, "WeaponComponent"), "hardPoints", units.OfType<WeaponHardPoint>());
            MonoBehaviour entity = Component(root, "EntityBindings");
            SetReferences(entity, "<Injectables>k__BackingField", References(entity, "<Injectables>k__BackingField")
                .Where(o => o != null && !(o is HardPoint)).Concat(units));
            SetReferences(Component(root, "Ship"), "explosionHullRenderers", hull);
            var shield = (Shield)new SerializedObject(health).FindProperty("shieldView").objectReferenceValue;
            ShieldHullBaker.Bake(root.transform, shield);
            SetReferences(Component(root, "UnitRenderStateComponent"), "meshRenderers",
                visual.GetComponentsInChildren<MeshRenderer>(true).Append(shield.GetComponent<MeshRenderer>()));
            var problems = new StringBuilder();
            string lights = UnitLightsSetup.AssignLightRenderers(root, problems);
            if (problems.Length > 0) throw new InvalidOperationException(problems.ToString());
            SetReferences(Component(root, "FogVisibilityComponent"), "renderers",
                root.GetComponentsInChildren<Renderer>(true).Where(r => !(r is SpriteRenderer) && !(r is TrailRenderer)));

            float bank = AssetDatabase.LoadAssetAtPath<ShipData>(DONOR_DATA).BodyRotationMaxAngle;
            Bounds banked = BoundsOf(Enumerable.Range(-6, 13).SelectMany(step =>
                points.Select(p => Quaternion.Euler(0f, 0f, bank * step / 6f) * p)).ToArray());
            var collider = root.GetComponent<BoxCollider>();
            collider.enabled = true;
            collider.center = bounds.center;
            collider.size = bounds.size;

            var selection = Config(root, "SelectionComponent");
            float diameter = Mathf.Max(bounds.size.x, bounds.size.z);
            selection.FindProperty("ringSize").vector2Value = Vector2.one * (diameter * RING_MARGIN / RING_VISIBLE_FRACTION);
            Save(selection);
            var selectionRoot = (Transform)selection.FindProperty("selectionRoot").objectReferenceValue;
            selectionRoot.localPosition = new Vector3(0f, banked.min.y - 2f, 0f);
            Transform ring = ((SpriteRenderer)selection.FindProperty("selectedRenderer").objectReferenceValue).transform;
            ring.position = new Vector3(bounds.center.x, ring.position.y, bounds.center.z);

            PrefabUtility.SaveAsPrefabAsset(root, VIEW);
            return new Fit
            {
                Bounds = bounds, Bottom = banked.min.y, Top = banked.max.y, Lights = lights,
                Radius = Mathf.Ceil(points.Max(p => new Vector2(p.x, p.z).magnitude)) + 2f,
            };
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void Configure(Transform root, HardPoint point, Mount mount, int id, Vector3[] hull)
    {
        var config = new SerializedObject(point);
        config.FindProperty("<Id>k__BackingField").intValue = id;
        config.FindProperty("<HardPointType>k__BackingField").intValue = (int)mount.Type;
        config.FindProperty("healthOverride").floatValue = 0f;
        config.FindProperty("healthWeight").floatValue = mount.Name.EndsWith("MegaCannon", StringComparison.Ordinal) ? 2f : 1f;
        config.FindProperty("unlockLevel").intValue = 1;
        config.FindProperty("destroyedVfxScale").floatValue = 1f;
        if (mount.IsWeapon)
        {
            config.FindProperty("<WeaponType>k__BackingField").intValue = (int)mount.Weapon;
            config.FindProperty("yAxisRange.<Min>k__BackingField").floatValue = mount.Min;
            config.FindProperty("yAxisRange.<Max>k__BackingField").floatValue = mount.Max;
            // A main-battery muzzle blast scales with the shot width and would be huge for the plasma shot.
            config.FindProperty("mainBattery").boolValue = false;
            config.FindProperty("salvoFollower").objectReferenceValue = null;
        }
        var anchor = (Transform)config.FindProperty("destroyedVfxAnchor").objectReferenceValue;
        Vector3 origin = root.InverseTransformPoint(point.transform.position);
        anchor.position = root.TransformPoint(hull.OrderBy(vertex => (vertex - origin).sqrMagnitude).First());
        anchor.localScale = Vector3.one;
        Save(config);
    }

    private static void BuildData(Fit fit)
    {
        // ShipWreckBuilder puts the wreck into the generic View group; Register moves it to the faction group.
        UnitWreckVfx wreckView = ShipWreckBuilder.Build(VIEW);
        var wreck = CopyData(DONOR_WRECK, WRECK_DATA);
        wreck.FindProperty("prefab.m_AssetGUID").stringValue = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(wreckView));
        Save(wreck);

        var data = CopyData(DONOR_DATA, DATA);
        GameObject view = AssetDatabase.LoadAssetAtPath<GameObject>(VIEW);
        Float(data, "Hull", HULL);
        Float(data, "Shields", SHIELDS);
        // Underworld hardpoints split hull x 2.0 instead of x 1.35 (user 2026-12-23).
        // Both mega cannons have double health: total weight 17 -> 19, so the other hardpoints keep theirs.
        Float(data, "HardPointBudgetMultiplier", 1.5f * 19f / 17f);
        Float(data, "Speed", SPEED);
        Float(data, "WeaponDamageMultiplier", 1f);
        Float(data, "HullBottom", fit.Bottom);
        Float(data, "HullTop", fit.Top);
        Float(data, "HullHalfLength", fit.Bounds.extents.z);
        Float(data, "HullHalfWidth", fit.Bounds.extents.x);
        Float(data, "NavigationRadius", fit.Radius);
        data.FindProperty("<ShipClass>k__BackingField").intValue = (int)ShipClass.Capital;
        var regen = AssetDatabase.LoadAssetAtPath<ShipShieldRegenTiersData>(SHIELD_REGEN);
        if (regen == null) throw new InvalidOperationException("Missing " + SHIELD_REGEN);
        data.FindProperty("shieldRegenTiers").objectReferenceValue = regen;
        data.FindProperty("<Wreck>k__BackingField").objectReferenceValue = wreck.targetObject;
        data.FindProperty("<HangarMaxActive>k__BackingField").intValue = 0;
        data.FindProperty("hangarBays").arraySize = 0;
        // Artillery: holds at launcher range. Every standoff ship carries Full Salvo (ShipAbilityCatalogTests).
        data.FindProperty("usesArtilleryStandoff").boolValue = true;
        SerializedProperty abilities = data.FindProperty("abilities");
        abilities.arraySize = 1;
        abilities.GetArrayElementAtIndex(0).intValue = (int)EmpireAtWar.Editor.EditorAbilityCatalog.Ability("FullSalvo");
        Vector2[] outline = ShipVisionHullBaker.MeasureHull(view);
        SerializedProperty vision = data.FindProperty("visionHull");
        vision.arraySize = outline.Length;
        for (int i = 0; i < outline.Length; i++) vision.GetArrayElementAtIndex(i).vector2Value = outline[i];
        var weapons = MOUNTS.Where(m => m.IsWeapon).GroupBy(m => m.Weapon).OrderBy(g => (int)g.Key).ToArray();
        SerializedProperty loadout = data.FindProperty("weaponLoadout");
        loadout.arraySize = weapons.Length;
        for (int i = 0; i < weapons.Length; i++)
        {
            loadout.GetArrayElementAtIndex(i).FindPropertyRelative("weaponType").intValue = (int)weapons[i].Key;
            loadout.GetArrayElementAtIndex(i).FindPropertyRelative("count").intValue = weapons[i].Count();
        }
        Save(data);
    }

    private static void BuildPreview(Bounds bounds)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(DONOR_PREVIEW);
        try
        {
            root.name = NAME + "ReinforcementView";
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            root.transform.localScale = Vector3.one;
            foreach (Transform child in root.transform.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL), root.transform);
            MeshRenderer[] hull = HullRenderers(visual);
            var hologram = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/Vfx/Hologram.mat");
            foreach (MeshRenderer renderer in visual.GetComponentsInChildren<MeshRenderer>(true)) renderer.enabled = hull.Contains(renderer);
            foreach (MeshRenderer renderer in hull) renderer.sharedMaterials = new[] { hologram };
            MonoBehaviour spawn = Component(root, "UnitSpawnView");
            var config = new SerializedObject(spawn);
            config.FindProperty("hologramMaterial").objectReferenceValue = hologram;
            Save(config);
            SetReferences(spawn, "meshRenderers", hull);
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
        var icon = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
        if (icon == null || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(icon, out string iconGuid, out long localId))
            throw new InvalidOperationException("Missing icon sprite " + ICON);
        string iconKey = iconGuid + ":" + localId;

        var settings = AddressableAssetSettingsDefaultObject.Settings;
        var units = settings.FindGroup("UnderworldUnitViews");
        if (units == null) throw new InvalidOperationException("The UnderworldUnitViews group does not exist yet.");
        var changed = new HashSet<Object> { units, settings };
        void Address(string path, UnityEditor.AddressableAssets.Settings.AddressableAssetGroup group, string address)
        {
            string guid = AssetDatabase.AssetPathToGUID(path);
            var existing = settings.FindAssetEntry(guid);
            if (existing != null) changed.Add(existing.parentGroup);
            settings.CreateOrMoveEntry(guid, group).address = address;
            changed.Add(group);
        }
        foreach (string path in new[] { VIEW, WRECK, PREVIEW }) Address(path, units, Path.GetFileNameWithoutExtension(path));
        Address(DATA, settings.FindGroup("Data"), Path.GetFileNameWithoutExtension(DATA));
        Address(ICON, settings.FindGroup("SharedIcons"), ICON);
        foreach (Object asset in changed) EditorUtility.SetDirty(asset);

        var mapping = Load("Assets/Settings/AssetMappingData.asset");
        foreach (string path in new[] { VIEW, DATA })
            Entry(mapping.FindProperty("assetMappings.keyValue"), Path.GetFileNameWithoutExtension(path))
                .FindPropertyRelative("m_AssetGUID").stringValue = AssetDatabase.AssetPathToGUID(path);
        Save(mapping);

        var ships = Load("Assets/Settings/Data/Ship/Shared/ShipsData.asset");
        Entry(ships.FindProperty("shipsData.keyValue"), SHIP_TYPE).FindPropertyRelative("m_AssetGUID").stringValue =
            AssetDatabase.AssetPathToGUID(DATA);
        Save(ships);

        var reinforcement = Load("Assets/Settings/Data/Reinforcement/ReinforcementData.asset");
        Entry(reinforcement.FindProperty("spawnShipWrapper.keyValue"), SHIP_TYPE).FindPropertyRelative("m_AssetGUID").stringValue =
            AssetDatabase.AssetPathToGUID(PREVIEW);
        Save(reinforcement);

        var ui = Load("Assets/Settings/Data/Models/ShipUi/ShipUiData.asset");
        Entry(ui.FindProperty("shipIconWrapper.keyValue"), SHIP_TYPE).objectReferenceValue = icon;
        Save(ui);

        var tooltip = Load("Assets/Settings/Data/Tooltip/TooltipIconData.asset");
        SerializedProperty icons = tooltip.FindProperty("icons");
        int index = Enumerable.Range(0, icons.arraySize)
            .Where(i => icons.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue == iconKey)
            .DefaultIfEmpty(-1).First();
        if (index < 0) index = icons.arraySize++;
        icons.GetArrayElementAtIndex(index).FindPropertyRelative("key").stringValue = iconKey;
        icons.GetArrayElementAtIndex(index).FindPropertyRelative("sprite").objectReferenceValue = icon;
        Save(tooltip);

        // Engine, explosion and alarm sounds of the ISD I. No shipVoices row: the ship speaks with the underworld voices.
        var audio = Load("Assets/Settings/Data/Models/Audio/ShipSfxData.asset");
        CloneRow(audio.FindProperty("ships.keyValue"), DONOR_SHIP_TYPE, SHIP_TYPE);
        Save(audio);

        var faction = Load(FACTION_ASSET);
        SerializedProperty unit = Entry(faction.FindProperty("ships.keyValue"), SHIP_TYPE);
        unit.FindPropertyRelative("displayName").stringValue = "Aggressor";
        unit.FindPropertyRelative("<Name>k__BackingField").stringValue = "Aggressor-class Star Destroyer";
        unit.FindPropertyRelative("description").stringValue = string.Empty;
        unit.FindPropertyRelative("role").stringValue = "Capital ship / Long-range artillery";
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

        // The AI buys only ships its faction's job list names. A standoff ship is Artillery only: no faction's
        // artillery ship is an Anchor (the Keldabe anchors the Underworld fleet).
        var jobs = Load("Assets/Settings/Data/AI/FleetJobs/UnderworldFleetJobs.asset");
        SerializedProperty entries = jobs.FindProperty("entries");
        for (int i = entries.arraySize - 1; i >= 0; i--)
        {
            SerializedProperty row = entries.GetArrayElementAtIndex(i);
            if (row.FindPropertyRelative("ship").intValue == SHIP_TYPE &&
                row.FindPropertyRelative("job").intValue == (int)FleetJob.Anchor) entries.DeleteArrayElementAtIndex(i);
        }
        foreach (FleetJob job in new[] { FleetJob.Artillery })
        {
            if (Enumerable.Range(0, entries.arraySize).Select(entries.GetArrayElementAtIndex).Any(row =>
                    row.FindPropertyRelative("ship").intValue == SHIP_TYPE && row.FindPropertyRelative("job").intValue == (int)job)) continue;
            SerializedProperty added = entries.GetArrayElementAtIndex(entries.arraySize++);
            added.FindPropertyRelative("job").intValue = (int)job;
            added.FindPropertyRelative("grade").intValue = (int)FleetJobGrade.Quality;
            added.FindPropertyRelative("ship").intValue = SHIP_TYPE;
            added.FindPropertyRelative("squadron").intValue = 0;
        }
        Save(jobs);
        AssetDatabase.SaveAssets();
        string sync = ShipReinforcementPreviewSync.Sync((ShipType)SHIP_TYPE, AssetDatabase.LoadAssetAtPath<GameObject>(VIEW));
        return "Registered Aggressor 403. Preview " + sync;
    }

    /// <summary>Writes the roles ShipRoleRules proposes from the registered roster. Rerun after the weapons change.</summary>
    public static string Roles()
    {
        RequireEditMode();
        List<ShipRoleEntry> roster = ShipRoleRoster.Load();
        ShipRoleEntry own = roster.Single(entry => entry.IsOwner && AssetDatabase.GetAssetPath(entry.Ship) == DATA);
        List<ShipRoleEntry> mates = ShipRoleRoster.ClassMates(roster, own);
        var weapons = AssetDatabase.LoadAssetAtPath<WeaponsData>("Assets/Settings/Data/Models/Weapon/WeaponsData.asset");
        var roles = ShipRoleRules.Propose(own, mates, weapons);
        var data = Load(DATA);
        data.FindProperty("roles").intValue = (int)roles;
        Save(data);
        AssetDatabase.SaveAssets();
        return $"{roles} from {mates.Count} class mates, damage {ShipRoleRules.TotalDamage(own.Ship, weapons):F0}/s";
    }

    // ---------- Helpers ----------

    private static void RequireEditMode()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Build the Aggressor in Edit Mode.");
    }

    private static Material GetMaterial(string path, string shader)
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material;
        material = new Material(Shader.Find(shader));
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    private static Texture2D Texture(string folder, string name)
    {
        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{folder}/{name}.png");
        if (texture == null) throw new InvalidOperationException($"Missing staged texture {folder}/{name}.png");
        return texture;
    }

    private static Vector3 Local(GameObject root, Transform[] transforms, string name) =>
        root.transform.InverseTransformPoint(transforms.Single(t => t.name == name).position);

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
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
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

    private static Object[] References(Object target, string field)
    {
        SerializedProperty array = new SerializedObject(target).FindProperty(field);
        return Enumerable.Range(0, array.arraySize).Select(i => array.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
    }

    private static void SetReferences(Object target, string field, IEnumerable<Object> values)
    {
        Object[] items = values.ToArray();
        var config = new SerializedObject(target);
        SerializedProperty array = config.FindProperty(field);
        array.arraySize = items.Length;
        for (int i = 0; i < items.Length; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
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
        array.MoveArrayElement(donor + 1, array.arraySize - 1);
    }

    private static SerializedProperty Entry(SerializedProperty array, object key)
    {
        for (int i = 0; i < array.arraySize; i++)
        {
            SerializedProperty row = array.GetArrayElementAtIndex(i);
            SerializedProperty k = row.FindPropertyRelative("key");
            if (key is int n ? k.intValue == n : k.stringValue == (string)key) return row.FindPropertyRelative("value");
        }
        SerializedProperty entry = array.GetArrayElementAtIndex(array.arraySize++);
        if (key is int number) entry.FindPropertyRelative("key").intValue = number;
        else entry.FindPropertyRelative("key").stringValue = (string)key;
        return entry.FindPropertyRelative("value");
    }

    private static SerializedObject Load(string path) => new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(path));

    private static void Save(SerializedObject data)
    {
        data.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(data.targetObject);
        // DictionaryWrapper (or a subclass of it) caches its dictionary; clear it so the next read sees the serialized rows.
        foreach (FieldInfo field in data.targetObject.GetType()
                     .GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            for (Type type = field.FieldType; type != null; type = type.BaseType)
                if (type.IsGenericType && type.GetGenericTypeDefinition() ==
                    typeof(Utilities.ScriptUtils.EditorSerialization.DictionaryWrapper<,>))
                    type.GetField("dictionary", BindingFlags.Instance | BindingFlags.NonPublic)
                        .SetValue(field.GetValue(data.targetObject), null);
    }
}
