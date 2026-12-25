using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Editor;
using EmpireAtWar.Editor.AI;
using EmpireAtWar.Editor.Rendering;
using EmpireAtWar.Editor.Ship;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Builds and registers the underworld Vengeance frigate (ShipType 402) from the staged FBX and textures.
/// Entries, in order: Art, Build, (Render.cs), Register, Verify. Each rewrites only this ship's assets and can run again.
/// </summary>
public static class VengeanceBuilder
{
    const string NAME = "Vengeance";
    const int SHIP_TYPE = 402;
    const string FBX = "Assets/Art/Models/UnderworldShips/Vengeance/Vengeance.fbx";
    const string TEXTURES = "Assets/Art/Textures/Models/UnderworldShips/Vengeance/";
    const string MATERIALS = "Assets/Art/Materials/Models/UnderworldShips/Vengeance";
    const string VISUAL = "Assets/Prefabs/Models/Ships/Underworld/Models/Vengeance.prefab";
    const string VIEW = "Assets/Prefabs/Models/Ships/Underworld/View/VengeanceShipView.prefab";
    const string DATA = "Assets/Settings/Data/Ship/Underworld/VengeanceShipData.asset";
    const string WRECK = "Assets/Prefabs/Models/Wrecks/VengeanceWreckView.prefab";
    const string WRECK_DATA = "Assets/Settings/Data/Models/Wrecks/Underworld/VengeanceWreckData.asset";
    const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/VengeanceReinforcementView.prefab";
    const string ICON = "Assets/Art/Textures/Ui/Icons/ShipIcon/Underworld/VengeanceIcon.png";
    const string FACTION = "Assets/Settings/Data/Factions/Underworld/UnderworldFaction.asset";
    const string REGEN_TIERS = "Assets/Settings/Data/Ship/Underworld/UnderworldShipShieldRegenTiersData.asset";
    const string FLEET_JOBS = "Assets/Settings/Data/AI/FleetJobs/UnderworldFleetJobs.asset";
    const string WEAPONS = "Assets/Settings/Data/Models/Weapon/WeaponsData.asset";
    const string GROUP = "UnderworldUnitViews";

    // View wiring from the only other cloaking ship; data, wreck data and movement from the plan's peer.
    const string DONOR_VIEW = "Assets/Prefabs/Models/Ships/Republic/View/StealthCorvetteShipView.prefab";
    const string DONOR_PREVIEW = "Assets/Prefabs/Ui/Reinforcement/StealthCorvetteReinforcementView.prefab";
    const string DONOR_DATA = "Assets/Settings/Data/Ship/Republic/ArquitensShipData.asset";
    const string DONOR_WRECK_DATA = "Assets/Settings/Data/Models/Wrecks/Republic/ArquitensWreckData.asset";
    const int DONOR_SFX = 300; // Nebulon-B: the source unit plays the Nebulon engine loops.

    // Source hull (188.506 x scale 0.9) against the source Star Destroyer (642.5) x the project's 168-unit ISD I.
    const float LENGTH = 168f * 188.506f * 0.9f / 642.5f;
    // The 49-unit keel would cross the Acclamator's height band below, so the hull rides above the flight height.
    const float RISE = 7f;
    // Source bank is 5 degrees; a steeper roll swings the keel into the ships below.
    const float BANK = 15f;
    const float RING = 1.15f * 1254f / 1038f;
    // Measured with Tools/ShipLights/FarNear.cs: average light per hull pixel 0.0023 at white, target 0.010.
    const float LIGHT_COLOR = 1.94f;
    const string SHIP_LIT = "EmpireAtWar/Ship Lit";

    // Plan values; level and max count are the Arquitens'.
    const float HULL = 22100f, SPEED = 45f;
    // User decision 2026-12-23: 900-1,000 damage/s from the same eight guns (553.6 x 1.7).
    const float DAMAGE_MULTIPLIER = 1.7f;
    const int PRICE = 4800, BUILD_TIME = 29, POPULATION = 4, LEVEL = 3, MAX_COUNT = 20;

    readonly struct Mount
    {
        public readonly string Name; public readonly string[] Sockets; public readonly HardPointType Type;
        public readonly WeaponType Weapon; public readonly float Min, Max;
        // Set = a mount without a source gun bone, on the hull surface (root space).
        public readonly Vector3? Position;
        public readonly bool MainBattery;
        public Mount(string name, WeaponType weapon, float min, float max, Vector3 position)
        { Name = name; Type = HardPointType.Weapon; Weapon = weapon; Min = min; Max = max; Sockets = new string[0]; Position = position; MainBattery = false; }
        public Mount(string name, HardPointType type, WeaponType weapon, float min, float max, params string[] sockets)
        { Name = name; Type = type; Weapon = weapon; Min = min; Max = max; Sockets = sockets; Position = null;
          MainBattery = weapon == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyQuadMassDriver"); }
    }

    // Index = ShipUnits index = hardpoint id. Yaw 0 = bow, positive = starboard. Cone widths are the source's 45 and 180.
    static readonly Mount[] MOUNTS =
    {
        new Mount("MassDriverPort", HardPointType.Weapon, EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyQuadMassDriver"), -22.5f, 22.5f, "MuzzleA_00", "MuzzleA_01"),
        new Mount("MassDriverStarboard", HardPointType.Weapon, EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyQuadMassDriver"), -22.5f, 22.5f, "MuzzleA_02", "MuzzleA_03"),
        new Mount("TurbolaserPort", HardPointType.Weapon, EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("DualHeavyTurboLaser"), -135f, 45f, "MuzzleB_00"),
        new Mount("TurbolaserStarboard", HardPointType.Weapon, EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("DualHeavyTurboLaser"), -45f, 135f, "MuzzleB_01"),
        // The source engine bone floats above the pod; the pod nozzle marker is the visible engine.
        new Mount("Engines", HardPointType.Engines, default, 0f, 0f, "engine2"),
        // Added after the engines so older indices keep their damage routing. Dorsal: the two empty turret rings on the
        // wing; cheek: outer faces of the gun pods. The hull has no turret model for them.
        new Mount("MediumTurbolaserDorsalPort", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumQuadTurbolaser"), -135f, 45f, new Vector3(-8.35f, 17.1f, 0f)),
        new Mount("MediumTurbolaserDorsalStarboard", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumQuadTurbolaser"), -45f, 135f, new Vector3(8.35f, 17.1f, 0f)),
        new Mount("MediumTurbolaserCheekPort", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumQuadTurbolaser"), -165f, 15f, new Vector3(-16f, 14.8f, 4f)),
        new Mount("MediumTurbolaserCheekStarboard", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumQuadTurbolaser"), -15f, 165f, new Vector3(16f, 14.8f, 4f)),
    };

    // Nozzle exits measured on the hull mesh (source units, x left, y aft, z up) and their diameters.
    static readonly Vector4[] NOZZLES = { new Vector4(0, 41, 25.9f, 10.6f), new Vector4(0, 41, 13f, 10.6f), new Vector4(0, 37, -65, 14f) };

    public static string Art()
    {
        RequireEditMode();
        AssetDatabase.Refresh();
        EnsureFolder(MATERIALS);
        foreach (string name in new[] { "Hull_Albedo", "Hull_Normal", "Hull_TeamMask", "Lights" })
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(TEXTURES + NAME + "_" + name + ".png");
            bool normal = name == "Hull_Normal";
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.flipGreenChannel = normal;
            importer.sRGBTexture = name == "Hull_Albedo" || name == "Lights";
            importer.alphaSource = TextureImporterAlphaSource.None;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }
        Material hull = GetMaterial(MATERIALS + "/Vengeance_Hull.mat", SHIP_LIT);
        hull.SetTexture("_BaseMap", Tex("Hull_Albedo"));
        hull.SetTexture("_BumpMap", Tex("Hull_Normal"));
        hull.SetTexture("_TeamMaskMap", Tex("Hull_TeamMask"));
        hull.SetFloat("_TeamMaskStrength", 1f);
        hull.SetFloat("_TeamLiveryStrength", 0f);
        hull.SetFloat("_TeamRimStrength", 0f);
        hull.SetFloat("_Smoothness", 0.25f);
        hull.SetFloat("_Metallic", 0.1f);
        EditorUtility.SetDirty(hull);
        Material lights = GetMaterial(MATERIALS + "/Vengeance_Lights.mat", UnitLightsSetup.OVERLAY_SHADER_NAME);
        lights.SetTexture("_BaseMap", Tex("Lights"));
        lights.SetFloat("_UseTextureAlpha", 0f);
        lights.SetColor("_BaseColor", new Color(LIGHT_COLOR, LIGHT_COLOR, LIGHT_COLOR, 1f));
        EditorUtility.SetDirty(lights);

        var model = (ModelImporter)AssetImporter.GetAtPath(FBX);
        model.globalScale = 0.02f;
        model.preserveHierarchy = true;
        model.importAnimation = false;
        model.isReadable = true;
        model.importNormals = ModelImporterNormals.Import;
        model.meshCompression = ModelImporterMeshCompression.Off;
        model.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Vengeance_Hull"), hull);
        model.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Vengeance_Lights"), lights);
        AssetDatabase.SaveAssets();
        model.SaveAndReimport();

        var root = new GameObject(NAME);
        try
        {
            var geometry = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(FBX), root.transform);
            PrefabUtility.UnpackPrefabInstance(geometry, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            geometry.name = "Geometry";
            // Source shadow, collision and stealth shells stay in the FBX only.
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.name == "Vengeance_BaseMesh") continue;
                if (renderer.name != "Vengeance_lighting") { Object.DestroyImmediate(renderer.gameObject); continue; }
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            Bounds bounds = HullBounds(root);
            if (Socket(root, "MuzzleA_00").z < Socket(root, "engine2").z) throw new InvalidOperationException("The bow must face +Z.");
            geometry.transform.localScale *= LENGTH / bounds.size.z;
            geometry.transform.localPosition = -HullBounds(root).center + Vector3.up * RISE;
            bounds = HullBounds(root);
            lights.SetFloat("_SurfaceOffset", bounds.extents.magnitude * 0.0015f);
            EditorUtility.SetDirty(lights);
            EnsureFolder(Path.GetDirectoryName(VISUAL).Replace('\\', '/'));
            PrefabUtility.SaveAsPrefabAsset(root, VISUAL);
            AssetDatabase.SaveAssets();
            return $"Visual size {bounds.size}, center {bounds.center}, renderers " +
                string.Join(", ", root.GetComponentsInChildren<MeshRenderer>(true).Select(r => r.name + ":" + r.sharedMaterial.name));
        }
        finally { Object.DestroyImmediate(root); }
    }

    public static string Build()
    {
        RequireEditMode();
        foreach (var (source, target) in new[] { (DONOR_VIEW, VIEW), (DONOR_DATA, DATA), (DONOR_WRECK_DATA, WRECK_DATA), (DONOR_PREVIEW, PREVIEW) })
        {
            EnsureFolder(Path.GetDirectoryName(target).Replace('\\', '/'));
            if (AssetDatabase.LoadAssetAtPath<Object>(target) == null && !AssetDatabase.CopyAsset(source, target)) throw new InvalidOperationException(target);
        }
        Bounds bounds;
        float radius;
        var visualPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL);
        GameObject root = PrefabUtility.LoadPrefabContents(VIEW);
        try
        {
            root.name = NAME + "ShipView";
            root.transform.localScale = Vector3.one;
            var body = (Transform)new SerializedObject(root.GetComponent<ShipMoveComponent>()).FindProperty("bodyTransform").objectReferenceValue;
            body.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            body.localScale = Vector3.one;
            foreach (GameObject old in body.Cast<Transform>().Select(t => t.gameObject)
                         .Where(o => PrefabUtility.IsAnyPrefabInstanceRoot(o) && o.GetComponent<TrailRenderer>() == null).ToArray())
                Object.DestroyImmediate(old);
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(visualPrefab, body);
            MeshRenderer hull = Part(root, "Vengeance_BaseMesh"), light = Part(root, "Vengeance_lighting");
            bounds = HullBounds(root);
            // Shield shell stays: CloakComponent needs its renderer. At 0 shields it never shows.
            Shield shield = root.GetComponentInChildren<Shield>(true);
            MeshRenderer shieldRenderer = shield.GetComponent<MeshRenderer>();
            ShieldHullBaker.Bake(root.transform, shield);

            HardPoint[] old2 = root.GetComponentsInChildren<HardPoint>(true).OrderBy(p => p.Id).ToArray();
            foreach (HardPoint point in old2.Where(p => p.HardPointType == HardPointType.ShieldGenerator)) Object.DestroyImmediate(point.gameObject);
            // Donor ids already run weapons first, engines fifth; a rebuild finds its own ids.
            List<HardPoint> pointList = old2.Where(p => p != null).OrderBy(p => p.Id).ToList();
            while (pointList.Count < MOUNTS.Length) pointList.Add(Object.Instantiate(pointList[2], body));
            HardPoint[] points = pointList.ToArray();
            for (int i = 0; i < points.Length; i++)
                if (i >= MOUNTS.Length || points[i] is WeaponHardPoint != (MOUNTS[i].Type == HardPointType.Weapon))
                    throw new InvalidOperationException($"Hardpoint {i} {points[i].name} does not match the mount list.");
            for (int i = 0; i < MOUNTS.Length; i++)
            {
                Mount mount = MOUNTS[i];
                HardPoint point = points[i];
                point.name = mount.Name;
                point.transform.SetParent(body, false);
                point.transform.localScale = Vector3.one;
                point.transform.localRotation = Quaternion.identity;
                point.transform.position = mount.Position.HasValue ? root.transform.TransformPoint(mount.Position.Value) : mount.Sockets.Select(s => Bone(root, s).position).Aggregate(Vector3.zero, (a, b) => a + b) / mount.Sockets.Length;
                var config = new SerializedObject(point);
                config.FindProperty("<Id>k__BackingField").intValue = i;
                config.FindProperty("<HardPointType>k__BackingField").intValue = (int)mount.Type;
                config.FindProperty("healthOverride").floatValue = 0f;
                config.FindProperty("healthWeight").floatValue = 1f;
                config.FindProperty("unlockLevel").intValue = 1;
                config.FindProperty("destroyedVfxScale").floatValue = 1f;
                var anchor = (Transform)config.FindProperty("destroyedVfxAnchor").objectReferenceValue;
                anchor.localScale = Vector3.one;
                // Mass driver muzzles sit in front of the barrels; the wreck fire burns on the pod behind them.
                anchor.position = i < 2 ? Bone(root, i == 0 ? "HP_Lft_MDC_Bone" : "HP_Rgt_MDC_Bone").position : point.transform.position;
                if (mount.Type == HardPointType.Weapon)
                {
                    config.FindProperty("<WeaponType>k__BackingField").intValue = (int)mount.Weapon;
                    config.FindProperty("mainBattery").boolValue = mount.MainBattery;
                    config.FindProperty("yAxisRange.<Min>k__BackingField").floatValue = mount.Min;
                    config.FindProperty("yAxisRange.<Max>k__BackingField").floatValue = mount.Max;
                }
                config.ApplyModifiedPropertiesWithoutUndo();
            }
            Assign(root.GetComponent<HealthComponent>(), "<ShipUnits>k__BackingField", points);
            Assign(root.GetComponentInChildren<WeaponComponent>(true), "hardPoints", points.OfType<WeaponHardPoint>().ToArray());
            var injected = References(new SerializedObject(root.GetComponent<EntityBindings>()).FindProperty("<Injectables>k__BackingField"))
                .Where(o => o != null && !(o is HardPoint));
            Assign(root.GetComponent<EntityBindings>(), "<Injectables>k__BackingField", points.Cast<Object>().Concat(injected).ToArray());
            Assign(root.GetComponent<Ship>(), "explosionHullRenderers", new Object[] { hull });
            Assign(root.GetComponent<CloakComponent>(), "hullRenderers", new Object[] { hull, light });
            Assign(root.GetComponent<UnitRenderStateComponent>(), "meshRenderers", ShipLitSetupTool.TeamColoredRenderers(root));
            UnitLightsSetup.AssignLightRenderers(root, new StringBuilder());
            Assign(root.GetComponent<FogVisibilityComponent>(), "renderers",
                new Object[] { hull, light, shieldRenderer, root.GetComponent<LineRenderer>() });

            var collider = root.GetComponent<BoxCollider>();
            collider.center = bounds.center;
            collider.size = bounds.size;
            radius = Mathf.Ceil(new Vector2(bounds.extents.x, bounds.extents.z).magnitude * 1.1f);
            var selection = new SerializedObject(root.GetComponent<SelectionComponent>());
            float ring = Mathf.Max(bounds.size.x, bounds.size.z) * RING;
            selection.FindProperty("ringSize").vector2Value = Vector2.one * ring;
            selection.ApplyModifiedPropertiesWithoutUndo();
            var canvas = (RectTransform)root.transform.Find("SelectedCanvas");
            canvas.localScale = Vector3.one;
            canvas.localPosition = new Vector3(0f, bounds.min.y - 1f, 0f);
            var ringRenderer = (SpriteRenderer)selection.FindProperty("selectedRenderer").objectReferenceValue;
            ringRenderer.transform.localScale = new Vector3(ring / ringRenderer.sprite.bounds.size.x, ring / ringRenderer.sprite.bounds.size.y, 1f);
            PrefabUtility.SaveAsPrefabAsset(root, VIEW);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }

        float unit = LENGTH / 188.506f;
        var view = AssetDatabase.LoadAssetAtPath<GameObject>(VIEW);
        // Source axes to the root: the engine2 marker fixes the offset.
        Vector3 marker = view.transform.InverseTransformPoint(Bone(view, "engine2").position) - new Vector3(0f, -65.0f, -33.1f) * unit;
        ShipEnginePlumeSetup.Apply(VIEW, NOZZLES.Select(n => marker + new Vector3(-n.x, n.z, -n.y) * unit).ToArray(),
            NOZZLES.Select(n => n.w * unit * 0.8f).ToArray());

        SetHullDamageScale();
        BuildWreck();
        BuildData(radius);
        BuildPreview(bounds);
        AssetDatabase.SaveAssets();
        return $"View saved: bounds {bounds.size} at {bounds.center}, radius {radius}";
    }

    // The value HullDamageMarkScaleTool.Run would set, for this ship's materials only.
    static void SetHullDamageScale()
    {
        MethodInfo measure = typeof(HullDamageMarkScaleTool).GetMethod("GetHullRadius", BindingFlags.Static | BindingFlags.NonPublic);
        float Radius(string path) => (float)measure.Invoke(null, new object[] {
            AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentInChildren<UnitRenderStateComponent>(true) });
        float scale = 1.3f * Radius(VIEW) / Radius("Assets/Prefabs/Models/Ships/Empire/View/VictoryShipView.prefab");
        var hull = AssetDatabase.LoadAssetAtPath<Material>(MATERIALS + "/Vengeance_Hull.mat");
        var lights = AssetDatabase.LoadAssetAtPath<Material>(MATERIALS + "/Vengeance_Lights.mat");
        hull.SetFloat("_HullDamageMarkScale", scale);
        lights.SetFloat("_HullDamageMarkScale", scale);
        lights.SetFloat("_HullDamageOpacityScale", hull.GetFloat("_HullDamageOpacityScale"));
        EditorUtility.SetDirty(hull);
        EditorUtility.SetDirty(lights);
        AssetDatabase.SaveAssets();
    }

    static void BuildWreck()
    {
        ShipWreckBuilder.Build(VIEW);
        // The builder files every wreck under the generic View group.
        Address(WRECK, GROUP, NAME + "WreckView");
        SerializedObject wreck = Load(WRECK_DATA);
        wreck.targetObject.name = NAME + "WreckData";
        wreck.FindProperty("prefab.m_AssetGUID").stringValue = AssetDatabase.AssetPathToGUID(WRECK);
        Save(wreck);
    }

    /// <summary>Writes the ship data only; use it when no mount or geometry changed.</summary>
    public static string Data()
    {
        RequireEditMode();
        BuildData(Field(Load(DATA), "NavigationRadius").floatValue);
        AssetDatabase.SaveAssets();
        return "Ship data saved";
    }

    static void BuildData(float radius)
    {
        SerializedObject data = Load(DATA);
        data.targetObject.name = NAME + "ShipData";
        Field(data, "ShipClass").intValue = (int)ShipClass.Cruiser;
        Field(data, "Hull").floatValue = HULL;
        Field(data, "Shields").floatValue = 0f;
        // Underworld hardpoints split hull x 2.0 instead of x 1.35 (user 2026-12-23).
        Field(data, "HardPointBudgetMultiplier").floatValue = 1.5f;
        // Regeneration counts as durability in UnitStrengthMark even when there is no shield to refill.
        Field(data, "ShieldRegenMultiplier").floatValue = 0f;
        data.FindProperty("shieldRegenTiers").objectReferenceValue = AssetDatabase.LoadMainAssetAtPath(REGEN_TIERS) ?? throw new InvalidOperationException(REGEN_TIERS);
        Field(data, "Speed").floatValue = SPEED;
        Field(data, "BodyRotationMaxAngle").floatValue = BANK;
        Field(data, "NavigationRadius").floatValue = radius;
        Field(data, "ShowBattleMarker").boolValue = true;
        Field(data, "HangarMaxActive").intValue = -1;
        Field(data, "WeaponDamageMultiplier").floatValue = DAMAGE_MULTIPLIER;
        Field(data, "Wreck").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Object>(WRECK_DATA);
        data.FindProperty("hangarBays").arraySize = 0;
        SerializedProperty abilities = data.FindProperty("abilities");
        abilities.arraySize = 1;
        abilities.GetArrayElementAtIndex(0).intValue = (int)EmpireAtWar.Editor.EditorAbilityCatalog.Ability("Cloak");

        // Same measurement as ShipHullHeightBaker: renderer bounds over the whole bank range.
        var view = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL));
        try
        {
            MeshRenderer[] renderers = view.GetComponentsInChildren<MeshRenderer>();
            Bounds level = default, banked = default;
            for (float angle = -BANK - 1f; angle <= BANK; angle += 1f)
            {
                view.transform.rotation = Quaternion.Euler(0f, 0f, angle < -BANK ? 0f : angle);
                Bounds now = renderers[0].bounds;
                foreach (MeshRenderer renderer in renderers) now.Encapsulate(renderer.bounds);
                if (angle < -BANK) level = banked = now; else banked.Encapsulate(now);
            }
            Field(data, "HullBottom").floatValue = banked.min.y;
            Field(data, "HullTop").floatValue = banked.max.y;
            Field(data, "HullHalfLength").floatValue = Mathf.Max(-level.min.z, level.max.z);
            Field(data, "HullHalfWidth").floatValue = Mathf.Max(-level.min.x, level.max.x);
        }
        finally { Object.DestroyImmediate(view); }

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(VIEW);
        Vector2[] outline = ShipVisionHullBaker.MeasureHull(prefab);
        SerializedProperty vision = data.FindProperty("visionHull");
        vision.arraySize = outline.Length;
        for (int i = 0; i < outline.Length; i++) vision.GetArrayElementAtIndex(i).vector2Value = outline[i];
        List<WeaponLoadoutEntry> loadout = WeaponLoadoutBaker.DeriveLoadout(prefab);
        SerializedProperty baked = data.FindProperty("weaponLoadout");
        baked.arraySize = loadout.Count;
        for (int i = 0; i < loadout.Count; i++)
        {
            baked.GetArrayElementAtIndex(i).FindPropertyRelative("weaponType").intValue = (int)loadout[i].WeaponType;
            baked.GetArrayElementAtIndex(i).FindPropertyRelative("count").intValue = loadout[i].Count;
        }
        Save(data);
    }

    static void BuildPreview(Bounds bounds)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(PREVIEW);
        try
        {
            root.name = NAME + "ReinforcementView";
            root.transform.localScale = Vector3.one;
            foreach (GameObject child in root.transform.Cast<Transform>().Select(t => t.gameObject).ToArray()) Object.DestroyImmediate(child);
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL), root.transform);
            var hologram = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/Vfx/Hologram.mat");
            MeshRenderer hull = Part(root, "Vengeance_BaseMesh");
            hull.sharedMaterials = new[] { hologram };
            Part(root, "Vengeance_lighting").enabled = false;
            var spawn = root.GetComponent<UnitSpawnView>();
            Assign(spawn, "meshRenderers", new Object[] { hull });
            var config = new SerializedObject(spawn);
            config.FindProperty("hologramMaterial").objectReferenceValue = hologram;
            config.ApplyModifiedPropertiesWithoutUndo();
            var collider = root.GetComponent<BoxCollider>();
            collider.center = bounds.center;
            collider.size = bounds.size;
            collider.isTrigger = true;
            PrefabUtility.SaveAsPrefabAsset(root, PREVIEW);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    public static string Register()
    {
        RequireEditMode();
        var icon = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
        if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(icon, out string iconGuid, out long iconId)) throw new InvalidOperationException(ICON);
        string iconKey = iconGuid + ":" + iconId;
        Address(VIEW, GROUP, NAME + "ShipView");
        Address(WRECK, GROUP, NAME + "WreckView");
        Address(PREVIEW, GROUP, NAME + "ReinforcementView");
        Address(DATA, "Data", NAME + "ShipData");
        Address(ICON, "SharedIcons", ICON);

        SerializedObject mapping = Load("Assets/Settings/AssetMappingData.asset");
        foreach (string path in new[] { VIEW, DATA })
            Row(mapping.FindProperty("assetMappings.keyValue"), Path.GetFileNameWithoutExtension(path)).FindPropertyRelative("m_AssetGUID").stringValue = AssetDatabase.AssetPathToGUID(path);
        Save(mapping);
        SerializedObject ships = Load("Assets/Settings/Data/Ship/Shared/ShipsData.asset");
        Row(ships.FindProperty("shipsData.keyValue"), SHIP_TYPE).FindPropertyRelative("m_AssetGUID").stringValue = AssetDatabase.AssetPathToGUID(DATA);
        Save(ships);
        SerializedObject reinforcement = Load("Assets/Settings/Data/Reinforcement/ReinforcementData.asset");
        Row(reinforcement.FindProperty("spawnShipWrapper.keyValue"), SHIP_TYPE).FindPropertyRelative("m_AssetGUID").stringValue = AssetDatabase.AssetPathToGUID(PREVIEW);
        Save(reinforcement);
        SerializedObject ui = Load("Assets/Settings/Data/Models/ShipUi/ShipUiData.asset");
        Row(ui.FindProperty("shipIconWrapper.keyValue"), SHIP_TYPE).objectReferenceValue = icon;
        Save(ui);

        SerializedObject tooltip = Load("Assets/Settings/Data/Tooltip/TooltipIconData.asset");
        SerializedProperty icons = tooltip.FindProperty("icons");
        int index = Enumerable.Range(0, icons.arraySize).FirstOrDefault(i => icons.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue == iconKey);
        if (icons.GetArrayElementAtIndex(index).FindPropertyRelative("key").stringValue != iconKey) index = icons.arraySize++;
        icons.GetArrayElementAtIndex(index).FindPropertyRelative("key").stringValue = iconKey;
        icons.GetArrayElementAtIndex(index).FindPropertyRelative("sprite").objectReferenceValue = icon;
        Save(tooltip);

        SerializedObject sfx = Load("Assets/Settings/Data/Models/Audio/ShipSfxData.asset");
        SerializedProperty units = sfx.FindProperty("ships.keyValue");
        if (Find(units, SHIP_TYPE) < 0)
        {
            int donor = Find(units, DONOR_SFX);
            units.InsertArrayElementAtIndex(donor); // copies the donor row
            units.GetArrayElementAtIndex(donor + 1).FindPropertyRelative("key").intValue = SHIP_TYPE;
        }
        Save(sfx);

        WriteRosterRow(icon, iconKey);

        // Line, Quality: the job and grade of the Arquitens. Anchor, LastResort: stands in until the capitals unlock.
        SerializedObject jobs = Load(FLEET_JOBS);
        SerializedProperty entries = jobs.FindProperty("entries");
        foreach (var (job, grade) in new[] { (FleetJob.Line, FleetJobGrade.Quality), (FleetJob.Anchor, FleetJobGrade.LastResort) })
        {
            int index2 = Enumerable.Range(0, entries.arraySize).Where(i => entries.GetArrayElementAtIndex(i).FindPropertyRelative("ship").intValue == SHIP_TYPE &&
                entries.GetArrayElementAtIndex(i).FindPropertyRelative("job").intValue == (int)job).DefaultIfEmpty(-1).First();
            if (index2 < 0) index2 = entries.arraySize++;
            SerializedProperty entry = entries.GetArrayElementAtIndex(index2);
            entry.FindPropertyRelative("job").intValue = (int)job;
            entry.FindPropertyRelative("grade").intValue = (int)grade;
            entry.FindPropertyRelative("ship").intValue = SHIP_TYPE;
            entry.FindPropertyRelative("squadron").intValue = 0;
        }
        Save(jobs);
        AssetDatabase.SaveAssets();
        return "Registered " + iconKey;
    }

    /// <summary>Writes only this ship's roster row; use it when price or limits changed.</summary>
    public static string Roster()
    {
        RequireEditMode();
        var icon = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(icon, out string guid, out long id);
        WriteRosterRow(icon, guid + ":" + id);
        AssetDatabase.SaveAssets();
        return "Roster row saved";
    }

    static void WriteRosterRow(Sprite icon, string iconKey)
    {
        SerializedObject faction = Load(FACTION);
        SerializedProperty unit = Row(faction.FindProperty("ships.keyValue"), SHIP_TYPE);
        unit.FindPropertyRelative("displayName").stringValue = NAME;
        Field(unit, "Name").stringValue = "Vengeance-class Frigate";
        unit.FindPropertyRelative("description").stringValue = "";
        unit.FindPropertyRelative("role").stringValue = "Cruiser \u00b7 Cloaked ambusher";
        unit.FindPropertyRelative("iconKey").stringValue = iconKey;
        unit.FindPropertyRelative("isHero").boolValue = false;
        unit.FindPropertyRelative("isUnique").boolValue = false;
        Field(unit, "MaxCount").intValue = MAX_COUNT;
        Field(unit, "AvailableLevel").intValue = LEVEL;
        Field(unit, "Price").intValue = PRICE;
        Field(unit, "BuildTime").intValue = BUILD_TIME;
        Field(unit, "UnitCapacity").intValue = POPULATION;
        Field(unit, "Icon").objectReferenceValue = icon;
        Save(faction);
    }

    // After every registration: roles compare the ship with its class mates.
    public static string Roles()
    {
        var weapons = AssetDatabase.LoadAssetAtPath<WeaponsData>(WEAPONS);
        List<ShipRoleEntry> roster = ShipRoleRoster.Load();
        ShipRoleEntry entry = roster.Single(e => e.Ship.name == NAME + "ShipData" && e.IsOwner);
        UnitRole roles = ShipRoleRules.Propose(entry, ShipRoleRoster.ClassMates(roster, entry), weapons);
        SerializedObject data = Load(DATA);
        data.FindProperty("roles").intValue = (int)roles;
        Save(data);
        AssetDatabase.SaveAssets();
        string cruisers = string.Join("; ", roster.Where(e => e.IsOwner && e.Ship.ShipClass == ShipClass.Cruiser)
            .Select(e => (e.Ship, Now: ShipRoleRules.Propose(e, ShipRoleRoster.ClassMates(roster, e), weapons)))
            .Select(e => $"{e.Ship.name} saved {e.Ship.Roles}, rule {e.Now}{(e.Ship.Roles == e.Now ? "" : " <<<")}"));
        return roles.ToString() + "; cruisers: " + cruisers + "; class mates " + string.Join(",", ShipRoleRoster.ClassMates(roster, entry).Select(m => m.Ship.name));
    }

    // ---------- Helpers ----------

    static void RequireEditMode()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Build the Vengeance in Edit Mode.");
    }
    static Material GetMaterial(string path, string shader)
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material;
        material = new Material(Shader.Find(shader));
        AssetDatabase.CreateAsset(material, path);
        return material;
    }
    static Texture2D Tex(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>(TEXTURES + NAME + "_" + name + ".png") ?? throw new InvalidOperationException(name);
    static Transform Bone(GameObject root, string name) => root.GetComponentsInChildren<Transform>(true).Single(t => t.name == name);
    static Vector3 Socket(GameObject root, string name) => root.transform.InverseTransformPoint(Bone(root, name).position);
    static MeshRenderer Part(GameObject root, string name) => root.GetComponentsInChildren<MeshRenderer>(true).Single(r => r.name == name);
    static Bounds HullBounds(GameObject root)
    {
        MeshRenderer hull = Part(root, "Vengeance_BaseMesh");
        Vector3[] points = hull.GetComponent<MeshFilter>().sharedMesh.vertices.Select(v => root.transform.InverseTransformPoint(hull.transform.TransformPoint(v))).ToArray();
        var bounds = new Bounds(points[0], Vector3.zero);
        foreach (Vector3 point in points) bounds.Encapsulate(point);
        return bounds;
    }
    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
    static void Assign(Object component, string field, IReadOnlyList<Object> objects)
    {
        var config = new SerializedObject(component);
        SerializedProperty array = config.FindProperty(field);
        array.arraySize = objects.Count;
        for (int i = 0; i < objects.Count; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = objects[i];
        config.ApplyModifiedPropertiesWithoutUndo();
    }
    static Object[] References(SerializedProperty array) => Enumerable.Range(0, array.arraySize).Select(i => array.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
    static void Address(string path, string group, string address)
    {
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        var target = settings.FindGroup(group) ?? throw new InvalidOperationException("Missing Addressables group " + group);
        var old = settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(path))?.parentGroup;
        var entry = settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(path), target);
        entry.address = address;
        if (old != null) EditorUtility.SetDirty(old);
        EditorUtility.SetDirty(target);
        EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssets();
    }
    static int Find(SerializedProperty rows, int key) =>
        Enumerable.Range(0, rows.arraySize).Where(i => rows.GetArrayElementAtIndex(i).FindPropertyRelative("key").intValue == key).DefaultIfEmpty(-1).First();
    static SerializedProperty Row(SerializedProperty rows, int key)
    {
        int index = Find(rows, key);
        if (index < 0) { index = rows.arraySize++; rows.GetArrayElementAtIndex(index).FindPropertyRelative("key").intValue = key; }
        return rows.GetArrayElementAtIndex(index).FindPropertyRelative("value");
    }
    static SerializedProperty Row(SerializedProperty rows, string key)
    {
        int index = Enumerable.Range(0, rows.arraySize).Where(i => rows.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue == key).DefaultIfEmpty(-1).First();
        if (index < 0) { index = rows.arraySize++; rows.GetArrayElementAtIndex(index).FindPropertyRelative("key").stringValue = key; }
        return rows.GetArrayElementAtIndex(index).FindPropertyRelative("value");
    }
    static SerializedProperty Field(SerializedObject data, string name) => data.FindProperty("<" + name + ">k__BackingField");
    static SerializedProperty Field(SerializedProperty data, string name) => data.FindPropertyRelative("<" + name + ">k__BackingField");
    static SerializedObject Load(string path) => new SerializedObject(AssetDatabase.LoadMainAssetAtPath(path) ?? throw new InvalidOperationException(path));
    static void Save(SerializedObject data)
    {
        data.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(data.targetObject);
        // A changed row must also drop the wrapper's lazily built lookup.
        foreach (FieldInfo field in data.targetObject.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                     .Where(f => f.FieldType.IsGenericType && f.FieldType.Name.StartsWith("DictionaryWrapper")))
            field.FieldType.GetField("dictionary", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(field.GetValue(data.targetObject), null);
    }
}
