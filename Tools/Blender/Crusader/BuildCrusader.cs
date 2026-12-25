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
using Object = UnityEngine.Object;

/// <summary>
/// Builds and registers the Underworld Crusader gunship (ShipType 400) from the files staged by Stage.py.
/// Run in order with unity command script run --file Tools/Blender/Crusader/BuildCrusader.cs --entry:
/// CrusaderBuilder.Build, then Render.cs (icon), then CrusaderBuilder.Register. Every step can run twice.
/// </summary>
public static class CrusaderBuilder
{
    private const string NAME = "Crusader";
    private const int SHIP_TYPE = (int)KnownShips.CRUSADER;
    private const string FBX = "Assets/Art/Models/UnderworldShips/Crusader/Crusader.fbx";
    private const string GLOW_MESH = "Assets/Art/Models/UnderworldShips/Crusader/Crusader_EngineGlow.asset";
    private const string TEXTURES = "Assets/Art/Textures/Models/UnderworldShips/Crusader/Crusader_";
    private const string MATERIALS = "Assets/Art/Materials/Models/UnderworldShips/Crusader";
    private const string HULL_MATERIAL = MATERIALS + "/Crusader_Hull.mat";
    private const string GLOW_MATERIAL = MATERIALS + "/Crusader_EngineGlow.mat";
    private const string SHIPS = "Assets/Prefabs/Models/Ships/Underworld/";
    private const string VISUAL = SHIPS + "Models/Crusader.prefab";
    private const string VIEW = SHIPS + "View/CrusaderShipView.prefab";
    private const string DATA = "Assets/Settings/Data/Ship/Underworld/CrusaderShipData.asset";
    private const string REGEN_TIERS = "Assets/Settings/Data/Ship/Underworld/UnderworldShipShieldRegenTiersData.asset";
    private const string WRECK_DATA = "Assets/Settings/Data/Models/Wrecks/Underworld/CrusaderWreckData.asset";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/CrusaderReinforcementView.prefab";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/ShipIcon/Underworld/CrusaderIcon.png";

    // CR90 view: small corvette with an engine, a shield generator and no hangar; the power lamps are placed on this hull. Data: the Tartan peer.
    private const string DONOR_VIEW = "Assets/Prefabs/Models/Ships/Rebellion/View/CorellianCorvetteShipView.prefab";
    private const string DONOR_DATA = "Assets/Settings/Data/Ship/Empire/TartanShipData.asset";
    private const string DONOR_WRECK = "Assets/Settings/Data/Models/Wrecks/Empire/TartanWreckData.asset";
    private const string DONOR_PREVIEW = "Assets/Prefabs/Ui/Reinforcement/TartanReinforcementView.prefab";
    private const int SOUND_DONOR = (int)KnownShips.CORELLIAN_CORVETTE;

    private const string HULL_MESH = "UV_CrusaderClassCorvette_LOD1"; // LOD1 is the full 1,482-triangle hull, LOD0 the reduced one
    private const string ENGINE_BONE = "p_CrusaderEngines";
    private const string SHIP_LIT = "EmpireAtWar/Ship Lit";
    // 150 m x 0.105 units/m, the length the CR90 and Raider use.
    private const float LENGTH = 150f * 0.105f;
    private const float RING_VISIBLE_FRACTION = 1038f / 1254f;
    private const float RING_MARGIN = 1.15f;
    private const float NAVIGATION_MARGIN = 1.15f;
    // Exhaust slits of the 512 px source atlas (left, top, right, bottom); the glow mesh copies the triangles inside.
    private static readonly Rect EXHAUST = Rect.MinMaxRect(262f / 512f, 1f - 392f / 512f, 360f / 512f, 1f - 371f / 512f);
    private const float GLOW_LIFT = 0.02f;
    private const float CENTER_PLUME_WIDTH = 0.9f, NACELLE_PLUME_WIDTH = 0.6f;

    private const float HULL = 1400f, SHIELDS = 1000f, SPEED = 50f;
    private const int MAX_COUNT = 20, LEVEL = 1, PRICE = 1600, BUILD_TIME = 20, CAPACITY = 3; // level and count: Tartan

    // Source bone -> weapon. The bow pair and three broadside lasers per side stay dual lasers; two per side are point defense.
    private static readonly (string Bone, WeaponType Type)[] WEAPONS =
    {
        ("MuzzleA_00", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("DualLaser")), ("MuzzleA_01", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("DualLaser")),
        ("MuzzleA_02", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("DualLaser")), ("MuzzleA_03", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense")), ("MuzzleA_04", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("DualLaser")),
        ("MuzzleA_05", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("DualLaser")), ("MuzzleA_06", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense")),
        ("MuzzleA_07", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("DualLaser")), ("MuzzleA_08", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense")), ("MuzzleA_09", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("DualLaser")),
        ("MuzzleA_10", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("DualLaser")), ("MuzzleA_11", EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense")),
    };

    private static void RequireEditMode()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Build the Crusader in Edit Mode.");
    }

    public static string Build()
    {
        RequireEditMode();
        AssetDatabase.Refresh();
        ConfigureArt();
        string visual = BuildVisual();
        Bounds bounds = BuildView();
        BuildData();
        SetWeaponPower();
        BuildPreview(bounds);
        AssetDatabase.SaveAssets();
        return visual + " | view " + bounds.size;
    }

    // ---------- Art ----------

    private static void ConfigureArt()
    {
        foreach (string map in new[] { "Albedo", "Normal", "TeamMask", "Lights" })
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(TEXTURES + map + ".png");
            importer.textureType = map == "Normal" ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.flipGreenChannel = map == "Normal";
            importer.sRGBTexture = map == "Albedo" || map == "Lights";
            importer.alphaSource = TextureImporterAlphaSource.None;
            importer.mipmapEnabled = true;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }

        EnsureFolder(MATERIALS);
        Material hull = LoadOrCreate(HULL_MATERIAL, Shader.Find(SHIP_LIT));
        hull.SetTexture("_BaseMap", Texture("Albedo"));
        hull.SetTexture("_BumpMap", Texture("Normal"));
        hull.EnableKeyword("_NORMALMAP");
        hull.SetTexture("_TeamMaskMap", Texture("TeamMask"));
        hull.SetFloat("_TeamMaskStrength", 0.9f);
        hull.SetFloat("_TeamLiveryStrength", 0f);
        hull.SetFloat("_TeamRimStrength", 0f);
        hull.SetTexture("_EmissionMap", Texture("Lights"));
        hull.SetColor("_EmissionColor", Color.white * EMISSION);
        hull.SetFloat("_Smoothness", 0.25f);
        hull.SetFloat("_Metallic", 0.15f);
        EditorUtility.SetDirty(hull);

        Material glow = LoadOrCreate(GLOW_MATERIAL, AssetDatabase.LoadAssetAtPath<Shader>(ShipEngineGlowSetup.SHADER_PATH));
        glow.SetTexture("_BaseMap", Texture("Albedo"));
        glow.SetColor("_BaseColor", new Color(0.85f, 0.8f, 1.5f, 1f));
        EditorUtility.SetDirty(glow);

        var model = (ModelImporter)AssetImporter.GetAtPath(FBX);
        model.globalScale = 0.02f;
        model.preserveHierarchy = true;
        model.importAnimation = false;
        model.isReadable = true;
        model.weldVertices = false;
        model.meshCompression = ModelImporterMeshCompression.Off;
        model.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        model.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Crusader_" + HULL_MESH), hull);
        AssetDatabase.SaveAssets();
        model.SaveAndReimport();
    }

    // Linear multiplier of the window dots; measured with Tools/ShipLights/FarNear.cs against the Tector.
    private const float EMISSION = 8f;

    private static Material LoadOrCreate(string path, Shader shader)
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        material.shader = shader;
        return material;
    }

    private static Texture2D Texture(string map) => AssetDatabase.LoadAssetAtPath<Texture2D>(TEXTURES + map + ".png")
        ?? throw new InvalidOperationException("Missing staged texture " + map);

    private static string BuildVisual()
    {
        var root = new GameObject(NAME);
        try
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(FBX), root.transform);
            PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            foreach (LODGroup lod in model.GetComponentsInChildren<LODGroup>(true)) Object.DestroyImmediate(lod);
            // Reduced hull, shadow volume, collision box and muzzle flash cards stay in the FBX only.
            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true).ToArray())
                if (renderer.name != HULL_MESH) Object.DestroyImmediate(renderer.gameObject);
            MeshRenderer hull = model.GetComponentsInChildren<MeshRenderer>(true).Single();
            hull.name = "Crusader_Hull";
            hull.enabled = true;

            Transform engine = Bone(model.GetComponentsInChildren<Transform>(true), ENGINE_BONE);
            Bounds bounds = BoundsOf(Points(root.transform, new[] { hull }));
            if (root.transform.InverseTransformPoint(engine.position).z > bounds.center.z)
                model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f) * model.transform.localRotation;
            bounds = BoundsOf(Points(root.transform, new[] { hull }));
            float scale = LENGTH / bounds.size.z;
            model.transform.localScale *= scale;
            bounds = BoundsOf(Points(root.transform, new[] { hull }));
            model.transform.localPosition -= bounds.center;
            bounds = BoundsOf(Points(root.transform, new[] { hull }));
            int triangles = AddEngineGlow(hull);
            EnsureFolder(Path.GetDirectoryName(VISUAL).Replace('\\', '/'));
            PrefabUtility.SaveAsPrefabAsset(root, VISUAL);
            return $"visual size={bounds.size} scale={scale:F5} glow triangles={triangles}";
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static int AddEngineGlow(MeshRenderer hull)
    {
        Mesh source = hull.GetComponent<MeshFilter>().sharedMesh;
        Vector3[] vertices = source.vertices, normals = source.normals;
        Vector2[] uvs = source.uv;
        int[] triangles = source.triangles;
        var picked = new List<int>();
        for (int i = 0; i < triangles.Length; i += 3)
            if (Enumerable.Range(i, 3).All(k => EXHAUST.Contains(new Vector2(uvs[triangles[k]].x, Mathf.Repeat(uvs[triangles[k]].y, 1f))))) picked.AddRange(new[] { triangles[i], triangles[i + 1], triangles[i + 2] });
        if (picked.Count == 0) throw new InvalidOperationException("No exhaust triangles in the Crusader atlas rectangle.");
        float lift = GLOW_LIFT / hull.transform.lossyScale.x;
        var mesh = new Mesh
        {
            name = "Crusader_EngineGlow",
            vertices = picked.Select(i => vertices[i] + normals[i] * lift).ToArray(),
            normals = picked.Select(i => normals[i]).ToArray(),
            uv = picked.Select(i => uvs[i]).ToArray(),
            triangles = Enumerable.Range(0, picked.Count).ToArray(),
        };
        mesh.RecalculateBounds();
        var saved = AssetDatabase.LoadAssetAtPath<Mesh>(GLOW_MESH);
        if (saved == null) AssetDatabase.CreateAsset(saved = mesh, GLOW_MESH);
        else { EditorUtility.CopySerialized(mesh, saved); Object.DestroyImmediate(mesh); EditorUtility.SetDirty(saved); }
        var glow = new GameObject("Crusader_EngineGlow");
        glow.transform.SetParent(hull.transform, false);
        glow.AddComponent<MeshFilter>().sharedMesh = saved;
        var renderer = glow.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(GLOW_MATERIAL);
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return picked.Count / 3;
    }

    // ---------- Gameplay view ----------

    private static Bounds BuildView()
    {
        EnsureFolder(Path.GetDirectoryName(VIEW).Replace('\\', '/'));
        // Edit the donor's contents and save them over the target, so a rerun keeps the target GUID.
        GameObject root = PrefabUtility.LoadPrefabContents(DONOR_VIEW);
        Bounds bounds;
        Vector3[] nozzles;
        try
        {
            root.name = NAME + "ShipView";
            root.transform.localScale = Vector3.one;
            var body = (Transform)Config(root, "ShipMoveComponent").FindProperty("bodyTransform").objectReferenceValue;
            HardPoint[] donorPoints = root.GetComponentsInChildren<HardPoint>(true);
            WeaponHardPoint weaponTemplate = donorPoints.OfType<WeaponHardPoint>().First();
            HardPoint engineTemplate = donorPoints.Single(p => p.HardPointType == HardPointType.Engines);
            HardPoint shieldTemplate = donorPoints.Single(p => p.HardPointType == HardPointType.ShieldGenerator);
            MonoBehaviour health = Component(root, "HealthComponent"), weaponComponent = Component(root, "WeaponComponent");
            var shield = (Shield)new SerializedObject(health).FindProperty("shieldView").objectReferenceValue;
            Transform[] keep = donorPoints.Select(p => p.transform).Append(shield.transform).Append(weaponComponent.transform).ToArray();
            foreach (Transform child in body.Cast<Transform>().ToArray())
                if (!keep.Contains(child)) Object.DestroyImmediate(child.gameObject);
            body.localPosition = Vector3.zero;
            body.localRotation = Quaternion.identity;
            body.localScale = Vector3.one;

            var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL), body);
            Transform[] sockets = visual.GetComponentsInChildren<Transform>(true);
            MeshRenderer[] hull = HullRenderers(visual);
            Vector3[] points = Points(root.transform, hull);
            bounds = BoundsOf(points);
            var container = new GameObject("Hardpoints").transform;
            container.SetParent(body, false);

            var weapons = new List<WeaponHardPoint>();
            foreach ((string bone, WeaponType type) in WEAPONS)
            {
                Vector3 socket = Bone(sockets, bone).position;
                WeaponHardPoint point = Object.Instantiate(weaponTemplate, container);
                point.name = $"{type}_{bone}";
                Place(point.transform, socket, root.transform);
                ConfigurePoint(root.transform, point, points, weapons.Count, HardPointType.Weapon);
                var config = new SerializedObject(point);
                config.FindProperty("<WeaponType>k__BackingField").intValue = (int)type;
                // Every corvette gun fires in the full circle (user 2026-12-23).
                config.FindProperty("yAxisRange.<Min>k__BackingField").floatValue = -180f;
                config.FindProperty("yAxisRange.<Max>k__BackingField").floatValue = 180f;
                config.FindProperty("mainBattery").boolValue = false;
                Save(config);
                weapons.Add(point);
            }

            HardPoint engine = Object.Instantiate(engineTemplate, container);
            engine.name = "EnginesUnit";
            // The source particle bone floats behind the exhaust; keep the target point on the stern.
            Vector3 stern = root.transform.InverseTransformPoint(Bone(sockets, ENGINE_BONE).position);
            stern.z = Mathf.Max(stern.z, bounds.min.z + 0.3f);
            Place(engine.transform, root.transform.TransformPoint(stern), root.transform);
            ConfigurePoint(root.transform, engine, points, weapons.Count, HardPointType.Engines);

            // Dorsal emitter dome behind the gun deck: source hull vertices around (0, 9, 13).
            Vector3 deck = (Bone(sockets, "MuzzleA_06").position + Bone(sockets, "MuzzleA_11").position) * 0.5f;
            float unit = LENGTH / 173.05f;
            Vector3[] dome = points.Where(p => Mathf.Abs(p.x - deck.x) < 5f * unit && p.z < deck.z + 1f * unit && p.z > deck.z - 9f * unit
                                               && p.y > deck.y + 1f * unit).ToArray();
            if (dome.Length < 6) throw new InvalidOperationException("Crusader emitter dome not found.");
            Bounds domeBounds = BoundsOf(dome);
            HardPoint generator = Object.Instantiate(shieldTemplate, container);
            generator.name = "ShieldGenerator";
            Place(generator.transform, root.transform.TransformPoint(new Vector3(0f, domeBounds.max.y, domeBounds.center.z)), root.transform);
            ConfigurePoint(root.transform, generator, points, weapons.Count + 1, HardPointType.ShieldGenerator);
            foreach (HardPoint old in donorPoints) Object.DestroyImmediate(old.gameObject);

            HardPoint[] all = weapons.Cast<HardPoint>().Append(engine).Append(generator).ToArray();
            SetReferences(health, "<ShipUnits>k__BackingField", all);
            SetReferences(weaponComponent, "hardPoints", weapons.ToArray());
            MonoBehaviour bindings = Component(root, "EntityBindings");
            Object[] kept = Refs(bindings, "<Injectables>k__BackingField").Where(o => o != null && !(o is HardPoint)).ToArray();
            SetReferences(bindings, "<Injectables>k__BackingField", all.Cast<Object>().Concat(kept).ToArray());
            SetReferences(Component(root, "Ship"), "explosionHullRenderers", hull);
            ShieldHullBaker.Bake(root.transform, shield);
            MonoBehaviour renderState = Component(root, "UnitRenderStateComponent");
            SetReferences(renderState, "meshRenderers", hull.Append(shield.GetComponent<MeshRenderer>()).ToArray());
            SetReferences(renderState, "lightRenderers", new Object[0]);
            SetReferences(Component(root, "FogVisibilityComponent"), "renderers",
                root.GetComponentsInChildren<Renderer>(true).Where(r => !(r is SpriteRenderer) && !(r is TrailRenderer)).ToArray());

            var collider = root.GetComponent<BoxCollider>();
            collider.center = bounds.center;
            collider.size = bounds.size;
            // Selection ring: visible part spans the hull diameter x 1.15 after the 0.8 single-selection scale.
            var selection = Config(root, "SelectionComponent");
            float diameter = Mathf.Max(bounds.size.x, bounds.size.z);
            selection.FindProperty("ringSize").vector2Value = Vector2.one * (diameter * RING_MARGIN / RING_VISIBLE_FRACTION);
            ((Transform)selection.FindProperty("selectionRoot").objectReferenceValue).localPosition = new Vector3(0f, bounds.min.y - 1f, 0f);
            Save(selection);

            MeshFilter glow = visual.GetComponentsInChildren<MeshFilter>(true).Single(f => f.name == "Crusader_EngineGlow");
            Vector3[] exhaust = glow.sharedMesh.vertices.Select(v => root.transform.InverseTransformPoint(glow.transform.TransformPoint(v))).ToArray();
            float split = bounds.size.x * 0.15f;
            nozzles = new[] { exhaust.Where(p => p.x < -split), exhaust.Where(p => Mathf.Abs(p.x) <= split), exhaust.Where(p => p.x > split) }
                .Select(group => BoundsOf(group.ToArray())).Select(b => new Vector3(b.center.x, b.center.y, b.min.z)).ToArray();
            PrefabUtility.SaveAsPrefabAsset(root, VIEW);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
        ShipEnginePlumeSetup.Apply(VIEW, nozzles, new[] { NACELLE_PLUME_WIDTH, CENTER_PLUME_WIDTH, NACELLE_PLUME_WIDTH });
        ShipEngineGlowSetup.Apply(VIEW);
        SetDamageMarkScale(bounds);
        return bounds;
    }

    // Same formula as HullDamageMarkScaleTool (which rewrites every unit): 1.3 on the Victory, scaled by hull radius.
    private static void SetDamageMarkScale(Bounds bounds)
    {
        var victory = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Models/Ships/Empire/View/VictoryShipView.prefab");
        MeshRenderer[] hull = Refs(victory.GetComponentInChildren<UnitRenderStateComponent>(true), "meshRenderers").Cast<MeshRenderer>().ToArray();
        Bounds reference = BoundsOf(Points(victory.transform, hull));
        float radius = Vector3.Scale(reference.extents, victory.transform.localScale).magnitude;
        var material = AssetDatabase.LoadAssetAtPath<Material>(HULL_MATERIAL);
        material.SetFloat("_HullDamageMarkScale", 1.3f * bounds.extents.magnitude / radius);
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssets();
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

    /// <summary>
    /// The Tartan's ability (user 2026-12-22) and the alert lamps it needs. Also an entry point of its own, so it can be
    /// applied without rebuilding the ship.
    /// </summary>
    public static string SetWeaponPower()
    {
        RequireEditMode();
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
        SerializedProperty abilities = data.FindProperty("abilities");
        abilities.arraySize = 1;
        abilities.GetArrayElementAtIndex(0).intValue = (int)EmpireAtWar.Editor.EditorAbilityCatalog.Ability("BoostWeaponPower");
        Save(data);
        AssetDatabase.SaveAssets();
        return lamps;
    }

    // ---------- Data, wreck and placement preview ----------

    private static void BuildData()
    {
        var group = AddressableAssetSettingsDefaultObject.Settings.FindGroup("UnderworldUnitViews");
        UnitWreckVfx wreckView = ShipWreckBuilder.Build(VIEW); // registers the wreck in the generic View group
        AddressableAssetSettingsDefaultObject.Settings.CreateOrMoveEntry(
            AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(wreckView)), group);
        EnsureFolder(Path.GetDirectoryName(WRECK_DATA).Replace('\\', '/'));
        CopyIfMissing(DONOR_WRECK, WRECK_DATA);
        var wreck = Load(WRECK_DATA);
        wreck.targetObject.name = NAME + "WreckData";
        wreck.FindProperty("prefab.m_AssetGUID").stringValue = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(wreckView));
        Save(wreck);

        CopyIfMissing(DONOR_DATA, DATA);
        var view = AssetDatabase.LoadAssetAtPath<GameObject>(VIEW);
        var data = Load(DATA);
        data.targetObject.name = NAME + "ShipData";
        data.FindProperty("<ShipClass>k__BackingField").intValue = (int)ShipClass.Corvette;
        data.FindProperty("<Hull>k__BackingField").floatValue = HULL;
        data.FindProperty("<Shields>k__BackingField").floatValue = SHIELDS;
        // Underworld hardpoints split hull x 2.0 instead of x 1.35 (user 2026-12-23).
        data.FindProperty("<HardPointBudgetMultiplier>k__BackingField").floatValue = 1.5f;
        data.FindProperty("<Speed>k__BackingField").floatValue = SPEED;
        data.FindProperty("shieldRegenTiers").objectReferenceValue = AssetDatabase.LoadAssetAtPath<ScriptableObject>(REGEN_TIERS);
        data.FindProperty("<Wreck>k__BackingField").objectReferenceValue = wreck.targetObject;
        data.FindProperty("hangarBays").arraySize = 0;

        Vector2[] vision = ShipVisionHullBaker.MeasureHull(view);
        SerializedProperty outline = data.FindProperty("visionHull");
        outline.arraySize = vision.Length;
        for (int i = 0; i < vision.Length; i++) outline.GetArrayElementAtIndex(i).vector2Value = vision[i];
        // Same measurement as ShipHullHeightBaker (which rewrites every ship): the level hull and its full bank range.
        Vector3[] points = Points(view.transform, HullRenderers(view));
        int bank = Mathf.CeilToInt(data.FindProperty("<BodyRotationMaxAngle>k__BackingField").floatValue);
        float[] heights = Enumerable.Range(-bank, 2 * bank + 1).SelectMany(angle => points.Select(p => (Quaternion.Euler(0f, 0f, angle) * p).y)).ToArray();
        data.FindProperty("<HullBottom>k__BackingField").floatValue = heights.Min();
        data.FindProperty("<HullTop>k__BackingField").floatValue = heights.Max();
        data.FindProperty("<HullHalfLength>k__BackingField").floatValue = points.Max(p => Mathf.Abs(p.z));
        data.FindProperty("<HullHalfWidth>k__BackingField").floatValue = points.Max(p => Mathf.Abs(p.x));
        data.FindProperty("<NavigationRadius>k__BackingField").floatValue = vision.Max(p => p.magnitude) * NAVIGATION_MARGIN;

        SerializedProperty loadout = data.FindProperty("weaponLoadout");
        var rows = WEAPONS.GroupBy(w => w.Type).ToArray();
        loadout.arraySize = rows.Length;
        for (int i = 0; i < rows.Length; i++)
        {
            loadout.GetArrayElementAtIndex(i).FindPropertyRelative("weaponType").intValue = (int)rows[i].Key;
            loadout.GetArrayElementAtIndex(i).FindPropertyRelative("count").intValue = rows[i].Count();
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
            foreach (Transform child in root.transform.Cast<Transform>().ToArray())
                Object.DestroyImmediate(child.gameObject);
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL), root.transform);
            Object.DestroyImmediate(visual.GetComponentsInChildren<MeshRenderer>(true).Single(r => r.name == "Crusader_EngineGlow").gameObject);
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
        var audio = Load("Assets/Settings/Data/Models/Audio/ShipSfxData.asset");
        CloneRow(audio.FindProperty("ships.keyValue"), SOUND_DONOR, SHIP_TYPE);
        CloneRow(audio.FindProperty("shipVoices.keyValue"), SOUND_DONOR, SHIP_TYPE);
        Save(audio);

        var icon = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
        if (icon == null || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(icon, out string iconGuid, out long localId))
            throw new InvalidOperationException("Missing icon sprite " + ICON);
        string iconKey = iconGuid + ":" + localId;

        var settings = AddressableAssetSettingsDefaultObject.Settings;
        var mapping = Load("Assets/Settings/AssetMappingData.asset");
        foreach ((string path, string group, string address) in new[]
                 {
                     (VIEW, "UnderworldUnitViews", NAME + "ShipView"), (PREVIEW, "UnderworldUnitViews", NAME + "ReinforcementView"),
                     (ShipWreckBuilder.PREFAB_FOLDER + "/" + NAME + "WreckView.prefab", "UnderworldUnitViews", NAME + "WreckView"),
                     (DATA, "Data", NAME + "ShipData"), (ICON, "SharedIcons", ICON),
                 })
        {
            string guid = AssetDatabase.AssetPathToGUID(path);
            var owner = settings.FindGroup(group);
            settings.CreateOrMoveEntry(guid, owner).address = address;
            EditorUtility.SetDirty(owner);
            if (path == VIEW || path == DATA)
                Entry(mapping.FindProperty("assetMappings.keyValue"), address).FindPropertyRelative("m_AssetGUID").stringValue = guid;
        }
        EditorUtility.SetDirty(settings);
        Save(mapping);

        var ships = Load("Assets/Settings/Data/Ship/Shared/ShipsData.asset");
        Entry(ships.FindProperty("shipsData.keyValue"), SHIP_TYPE).FindPropertyRelative("m_AssetGUID").stringValue = AssetDatabase.AssetPathToGUID(DATA);
        Save(ships);
        var ui = Load("Assets/Settings/Data/Models/ShipUi/ShipUiData.asset");
        Entry(ui.FindProperty("shipIconWrapper.keyValue"), SHIP_TYPE).objectReferenceValue = icon;
        Save(ui);
        var reinforcement = Load("Assets/Settings/Data/Reinforcement/ReinforcementData.asset");
        Entry(reinforcement.FindProperty("spawnShipWrapper.keyValue"), SHIP_TYPE).FindPropertyRelative("m_AssetGUID").stringValue = AssetDatabase.AssetPathToGUID(PREVIEW);
        Save(reinforcement);

        var tooltip = Load("Assets/Settings/Data/Tooltip/TooltipIconData.asset");
        SerializedProperty icons = tooltip.FindProperty("icons");
        int index = Enumerable.Range(0, icons.arraySize)
            .Where(i => icons.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue == iconKey).DefaultIfEmpty(-1).First();
        if (index < 0) { index = icons.arraySize; icons.arraySize++; }
        icons.GetArrayElementAtIndex(index).FindPropertyRelative("key").stringValue = iconKey;
        icons.GetArrayElementAtIndex(index).FindPropertyRelative("sprite").objectReferenceValue = icon;
        Save(tooltip);

        var faction = Load("Assets/Settings/Data/Factions/Underworld/UnderworldFaction.asset");
        SerializedProperty unit = Entry(faction.FindProperty("ships.keyValue"), SHIP_TYPE);
        unit.FindPropertyRelative("displayName").stringValue = NAME;
        unit.FindPropertyRelative("<Name>k__BackingField").stringValue = "Crusader-class Corvette";
        unit.FindPropertyRelative("role").stringValue = "Screener / Anti-fighter escort";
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

        var jobs = Load("Assets/Settings/Data/AI/FleetJobs/UnderworldFleetJobs.asset");
        SerializedProperty entries = jobs.FindProperty("entries");
        if (!Enumerable.Range(0, entries.arraySize).Any(i => entries.GetArrayElementAtIndex(i).FindPropertyRelative("ship").intValue == SHIP_TYPE))
        {
            entries.arraySize++;
            SerializedProperty job = entries.GetArrayElementAtIndex(entries.arraySize - 1);
            job.FindPropertyRelative("job").intValue = (int)EmpireAtWar.Battle.EnemyAi.FleetJob.Screen;
            job.FindPropertyRelative("grade").intValue = (int)EmpireAtWar.Battle.EnemyAi.FleetJobGrade.Quality;
            job.FindPropertyRelative("ship").intValue = SHIP_TYPE;
            job.FindPropertyRelative("squadron").intValue = 0;
            Save(jobs);
        }
        AssetDatabase.SaveAssets();

        // Role flags follow the shared rules, so they are proposed after the roster row exists.
        List<ShipRoleEntry> roster = ShipRoleRoster.Load();
        var data = AssetDatabase.LoadAssetAtPath<ShipData>(DATA);
        ShipRoleEntry self = roster.Single(e => e.Ship == data);
        var weapons = AssetDatabase.LoadAssetAtPath<WeaponsData>("Assets/Settings/Data/Models/Weapon/WeaponsData.asset");
        UnitRole roles = ShipRoleRules.Propose(self, ShipRoleRoster.ClassMates(roster, self), weapons);
        var shipData = Load(DATA);
        shipData.FindProperty("roles").intValue = (int)roles;
        Save(shipData);
        AssetDatabase.SaveAssets();
        string synced = ShipReinforcementPreviewSync.Sync(KnownShips.CRUSADER, AssetDatabase.LoadAssetAtPath<GameObject>(VIEW));
        AssetDatabase.SaveAssets();
        return $"Registered; roles={roles}; damage/s={ShipRoleRules.TotalDamage(data, weapons):F1}; preview sync: {synced}";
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

    // Data assets keep their GUID across rebuilds so existing references stay valid.
    private static void CopyIfMissing(string source, string target)
    {
        EnsureFolder(Path.GetDirectoryName(target).Replace('\\', '/'));
        if (!File.Exists(target) && !AssetDatabase.CopyAsset(source, target))
            throw new InvalidOperationException($"CopyAsset failed: {source} -> {target}");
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
            var dictionary = field.FieldType.GetField("dictionary", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            object wrapper = field.GetValue(data.targetObject);
            if (dictionary != null && wrapper != null) dictionary.SetValue(wrapper, null);
        }
    }
}
