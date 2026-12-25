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
using EmpireAtWar.Game.Content;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Builds and registers the Merciless (ShipType 405), Tyber Zann's hero version of the Aggressor: the saved Aggressor
/// prefabs and data, scaled up, with the hero's hull paint, a cloak and its own stats. Rerun after an Aggressor change.
/// Run in order: unity command script run --file Tools/Blender/Merciless/BuildMerciless.cs --entry MercilessBuilder.Art,
/// then .Build, then Render.cs, then .Register and .Roles. Every step rewrites its own assets and can run again.
/// </summary>
public static class MercilessBuilder
{
    private const string NAME = "Merciless";
    private const int SHIP_TYPE = 405;
    private const string TEXTURES = "Assets/Art/Textures/Models/UnderworldShips/Merciless/";
    private const string MATERIALS = "Assets/Art/Materials/Models/UnderworldShips/Merciless/";
    private const string SHIPS = "Assets/Prefabs/Models/Ships/Underworld/";
    public const string VISUAL = SHIPS + "Models/Merciless.prefab";
    public const string VIEW = SHIPS + "View/MercilessShipView.prefab";
    public const string DATA = "Assets/Settings/Data/Ship/Underworld/MercilessShipData.asset";
    public const string WRECK_DATA = "Assets/Settings/Data/Models/Wrecks/Underworld/MercilessWreckData.asset";
    public const string WRECK = "Assets/Prefabs/Models/Wrecks/MercilessWreckView.prefab";
    public const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/MercilessReinforcementView.prefab";
    public const string ICON = "Assets/Art/Textures/Ui/Icons/ShipIcon/Underworld/MercilessIcon.png";
    private const string FACTION_ASSET = "Assets/Settings/Data/Factions/Underworld/UnderworldFaction.asset";

    private const string DONOR = "Aggressor";
    private const string DONOR_MATERIALS = "Assets/Art/Materials/Models/UnderworldShips/Aggressor/Aggressor_";
    private const string DONOR_VISUAL = SHIPS + "Models/Aggressor.prefab";
    private const string DONOR_VIEW = SHIPS + "View/AggressorShipView.prefab";
    private const string DONOR_DATA = "Assets/Settings/Data/Ship/Underworld/AggressorShipData.asset";
    private const string DONOR_WRECK = "Assets/Settings/Data/Models/Wrecks/Underworld/AggressorWreckData.asset";
    private const string DONOR_PREVIEW = "Assets/Prefabs/Ui/Reinforcement/AggressorReinforcementView.prefab";
    private const int DONOR_SHIP_TYPE = 403;
    // The cloak material comes from the faction's other cloaked ship.
    private const string CLOAK_VIEW = SHIPS + "View/VengeanceShipView.prefab";

    // 1.2 x the Aggressor (175), the source's Scale_Factor.
    public const float LENGTH = 210f;
    private const string SHIP_LIT = "EmpireAtWar/Ship Lit";
    private const float RING_VISIBLE_FRACTION = 1038f / 1254f;
    private const float RING_MARGIN = 1.15f;

    private const float HULL = 45000f, SHIELDS = 18000f, DAMAGE_MULTIPLIER = 1.3f;
    private const int PRICE = 11000, BUILD_TIME = 63, CAPACITY = 10, LEVEL = 3; // level: user 2026-12-23, was 4

    // ---------- Art ----------

    /// <summary>Hero materials and the scaled geometry prefab. Mesh, normal map, AO map and light texture are the Aggressor's.</summary>
    public static string Art()
    {
        RequireEditMode();
        AssetDatabase.Refresh();
        EnsureFolder(MATERIALS.TrimEnd('/'));
        foreach (string texture in new[] { "Merciless_Hull", "Merciless_Hull_TeamMask" })
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(TEXTURES + texture + ".png");
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = texture == "Merciless_Hull";
            importer.alphaSource = TextureImporterAlphaSource.None;
            importer.mipmapEnabled = true;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }

        Material hull = CopyMaterial("Hull");
        hull.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(TEXTURES + "Merciless_Hull.png"));
        hull.SetTexture("_TeamMaskMap", AssetDatabase.LoadAssetAtPath<Texture2D>(TEXTURES + "Merciless_Hull_TeamMask.png"));
        Material lights = CopyMaterial("Lights");

        GameObject root = PrefabUtility.LoadPrefabContents(DONOR_VISUAL);
        try
        {
            root.name = NAME;
            float scale = LENGTH / BoundsOf(Points(root.transform, HullRenderers(root))).size.z;
            foreach (Transform part in root.transform)
            {
                part.localPosition *= scale;
                part.localScale *= scale;
            }
            foreach (MeshRenderer renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                renderer.sharedMaterials = renderer.sharedMaterials.Select(m =>
                    m.name == DONOR + "_Hull" ? hull : m.name == DONOR + "_Lights" ? lights : m).ToArray();
            lights.SetFloat("_SurfaceOffset", lights.GetFloat("_SurfaceOffset") * scale);
            EditorUtility.SetDirty(hull);
            EditorUtility.SetDirty(lights);
            PrefabUtility.SaveAsPrefabAsset(root, VISUAL);
            AssetDatabase.SaveAssets();
            Bounds bounds = BoundsOf(Points(root.transform, HullRenderers(root)));
            return $"Merciless visual: scale {scale:F4}, size {bounds.size}, center {bounds.center}";
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // ---------- Gameplay view, data, wreck, placement preview ----------

    public static string Build()
    {
        RequireEditMode();
        Fit fit = BuildView();
        ShipEnginePlumeSetup.Apply(VIEW, fit.Nozzles, fit.PlumeWidths);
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
        public Vector3[] Nozzles;
        public float[] PlumeWidths;
        public string Lights;
    }

    private static Fit BuildView()
    {
        // The donor is edited in memory and saved at the Merciless path, so a rerun keeps this prefab's GUID.
        GameObject root = PrefabUtility.LoadPrefabContents(DONOR_VIEW);
        try
        {
            root.name = NAME + "ShipView";
            var body = (Transform)Config(root, "ShipMoveComponent").FindProperty("bodyTransform").objectReferenceValue;
            GameObject donorVisual = body.Find(DONOR).gameObject;
            float scale = LENGTH / BoundsOf(Points(root.transform, HullRenderers(donorVisual))).size.z;
            TrailRenderer[] plumes = root.GetComponentsInChildren<TrailRenderer>(true);
            Vector3[] nozzles = plumes.Select(p => root.transform.InverseTransformPoint(p.transform.position) * scale).ToArray();
            float[] widths = plumes.Select(p => p.widthMultiplier * scale).ToArray();
            Object.DestroyImmediate(donorVisual);
            // Hardpoints and their wreck-fire anchors: every parent has scale 1, so scaling positions moves them with the hull.
            foreach (Transform part in body.GetComponentsInChildren<Transform>(true))
                if (part != body) part.localPosition *= scale;

            var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL), body);
            MeshRenderer[] hull = HullRenderers(visual);
            Vector3[] points = Points(root.transform, hull);
            Bounds bounds = BoundsOf(points);

            SetReferences(Component(root, "Ship"), "explosionHullRenderers", hull);
            var shield = (Shield)Config(root, "HealthComponent").FindProperty("shieldView").objectReferenceValue;
            ShieldHullBaker.Bake(root.transform, shield);
            SetReferences(Component(root, "UnitRenderStateComponent"), "meshRenderers",
                visual.GetComponentsInChildren<MeshRenderer>(true).Append(shield.GetComponent<MeshRenderer>()));
            var problems = new StringBuilder();
            string lights = UnitLightsSetup.AssignLightRenderers(root, problems);
            if (problems.Length > 0) throw new InvalidOperationException(problems.ToString());
            SetReferences(Component(root, "FogVisibilityComponent"), "renderers",
                root.GetComponentsInChildren<Renderer>(true).Where(r => !(r is SpriteRenderer) && !(r is TrailRenderer)));

            // Cloak: hull, lights and engine glows all turn to the cloak material for the owner.
            CloakComponent cloak = root.AddComponent<CloakComponent>();
            SetReferences(cloak, "hullRenderers", visual.GetComponentsInChildren<MeshRenderer>(true));
            var cloakConfig = new SerializedObject(cloak);
            cloakConfig.FindProperty("shieldRenderer").objectReferenceValue = shield.GetComponent<MeshRenderer>();
            cloakConfig.FindProperty("cloakMaterial").objectReferenceValue = Config(AssetDatabase.LoadAssetAtPath<GameObject>(CLOAK_VIEW),
                "CloakComponent").FindProperty("cloakMaterial").objectReferenceValue;
            Save(cloakConfig);
            SerializedObject bindings = Config(root, "EntityBindings");
            bindings.FindProperty("<Cloak>k__BackingField").objectReferenceValue = cloak;
            Save(bindings);

            float bank = AssetDatabase.LoadAssetAtPath<ShipData>(DONOR_DATA).BodyRotationMaxAngle;
            Bounds banked = BoundsOf(Enumerable.Range(-6, 13).SelectMany(step =>
                points.Select(p => Quaternion.Euler(0f, 0f, bank * step / 6f) * p)).ToArray());
            var collider = root.GetComponent<BoxCollider>();
            collider.center = bounds.center;
            collider.size = bounds.size;

            SerializedObject selection = Config(root, "SelectionComponent");
            selection.FindProperty("ringSize").vector2Value =
                Vector2.one * (Mathf.Max(bounds.size.x, bounds.size.z) * RING_MARGIN / RING_VISIBLE_FRACTION);
            Save(selection);
            var selectionRoot = (Transform)selection.FindProperty("selectionRoot").objectReferenceValue;
            selectionRoot.localPosition = new Vector3(0f, banked.min.y - 2f, 0f);
            Transform ring = ((SpriteRenderer)selection.FindProperty("selectedRenderer").objectReferenceValue).transform;
            ring.position = new Vector3(bounds.center.x, ring.position.y, bounds.center.z);

            PrefabUtility.SaveAsPrefabAsset(root, VIEW);
            return new Fit
            {
                Bounds = bounds, Bottom = banked.min.y, Top = banked.max.y, Lights = lights, Nozzles = nozzles, PlumeWidths = widths,
                Radius = Mathf.Ceil(points.Max(p => new Vector2(p.x, p.z).magnitude)) + 2f,
            };
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void BuildData(Fit fit)
    {
        // ShipWreckBuilder puts the wreck into the generic View group; Register moves it to the faction group.
        UnitWreckVfx wreckView = ShipWreckBuilder.Build(VIEW);
        var wreck = CopyData(DONOR_WRECK, WRECK_DATA);
        wreck.FindProperty("prefab.m_AssetGUID").stringValue = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(wreckView));
        Save(wreck);

        // Speed, turn rate, radar, regeneration, loadout and artillery standoff stay the Aggressor's.
        var data = CopyData(DONOR_DATA, DATA);
        Float(data, "Hull", HULL);
        Float(data, "Shields", SHIELDS);
        // Underworld hardpoints split hull x 2.0 instead of x 1.35 (user 2026-12-23).
        // Both mega cannons have double health: total weight 17 -> 19, so the other hardpoints keep theirs.
        Float(data, "HardPointBudgetMultiplier", 1.5f * 19f / 17f);
        Float(data, "WeaponDamageMultiplier", DAMAGE_MULTIPLIER);
        Float(data, "HullBottom", fit.Bottom);
        Float(data, "HullTop", fit.Top);
        Float(data, "HullHalfLength", fit.Bounds.extents.z);
        Float(data, "HullHalfWidth", fit.Bounds.extents.x);
        Float(data, "NavigationRadius", fit.Radius);
        data.FindProperty("<Wreck>k__BackingField").objectReferenceValue = wreck.targetObject;
        // Every hero shows its icon in battle (ShipBattleMarkerAssetTests).
        data.FindProperty("<ShowBattleMarker>k__BackingField").boolValue = true;
        // Full Salvo stays: every standoff ship needs it, and Power to Main Batteries has no main battery to act on here.
        ShipAbilityId[] ids = { EmpireAtWar.Editor.EditorAbilityCatalog.Ability("FullSalvo"), EmpireAtWar.Editor.EditorAbilityCatalog.Ability("Cloak") };
        SerializedProperty abilities = data.FindProperty("abilities");
        abilities.arraySize = ids.Length;
        for (int i = 0; i < ids.Length; i++) abilities.GetArrayElementAtIndex(i).intValue = (int)ids[i];
        Vector2[] outline = ShipVisionHullBaker.MeasureHull(AssetDatabase.LoadAssetAtPath<GameObject>(VIEW));
        SerializedProperty vision = data.FindProperty("visionHull");
        vision.arraySize = outline.Length;
        for (int i = 0; i < outline.Length; i++) vision.GetArrayElementAtIndex(i).vector2Value = outline[i];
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

        // Engine, explosion and alarm sounds of the Aggressor. The voices come from Tools/Audio/ApplyUnderworldVoices.cs.
        var audio = Load("Assets/Settings/Data/Models/Audio/ShipSfxData.asset");
        CloneRow(audio.FindProperty("ships.keyValue"), DONOR_SHIP_TYPE, SHIP_TYPE);
        Save(audio);

        var faction = Load(FACTION_ASSET);
        SerializedProperty unit = Entry(faction.FindProperty("ships.keyValue"), SHIP_TYPE);
        unit.FindPropertyRelative("displayName").stringValue = NAME;
        unit.FindPropertyRelative("<Name>k__BackingField").stringValue = NAME;
        unit.FindPropertyRelative("description").stringValue = string.Empty;
        unit.FindPropertyRelative("role").stringValue = "Hero capital ship / Long-range artillery";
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

        // Hero ships hold a job, so the AI's fleet plan buys them first. Same job as the Aggressor: artillery.
        var jobs = Load("Assets/Settings/Data/AI/FleetJobs/UnderworldFleetJobs.asset");
        SerializedProperty entries = jobs.FindProperty("entries");
        if (!Enumerable.Range(0, entries.arraySize).Select(entries.GetArrayElementAtIndex)
                .Any(row => row.FindPropertyRelative("ship").intValue == SHIP_TYPE))
        {
            SerializedProperty added = entries.GetArrayElementAtIndex(entries.arraySize++);
            added.FindPropertyRelative("job").intValue = (int)FleetJob.Artillery;
            added.FindPropertyRelative("grade").intValue = (int)FleetJobGrade.Quality;
            added.FindPropertyRelative("ship").intValue = SHIP_TYPE;
            added.FindPropertyRelative("squadron").intValue = 0;
        }
        Save(jobs);
        ShareCannons();
        AssetDatabase.SaveAssets();
        string sync = ShipReinforcementPreviewSync.Sync((ShipType)SHIP_TYPE, AssetDatabase.LoadAssetAtPath<GameObject>(VIEW));
        return "Registered Merciless 405. Preview " + sync;
    }

    /// <summary>Two Underworld ships mount the mega-cannons now: their scope goes from the Aggressor to the faction. Stats stay.</summary>
    private static void ShareCannons()
    {
        var weapons = Load("Assets/Settings/Data/Models/Weapon/WeaponsData.asset");
        SerializedProperty rows = weapons.FindProperty("weapons");
        foreach (WeaponType type in new[] { EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("AggressorIonMegaCannon"), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("AggressorPlasmaMegaCannon") })
        {
            SerializedProperty row = Enumerable.Range(0, rows.arraySize).Select(rows.GetArrayElementAtIndex)
                .Single(r => r.FindPropertyRelative("weaponType").intValue == (int)type);
            row.FindPropertyRelative("scope").intValue = (int)WeaponScope.Faction;
            row.FindPropertyRelative("faction").intValue = (int)KnownFactions.UNDERWORLD;
            row.FindPropertyRelative("unit").stringValue = string.Empty;
            SerializedProperty reason = row.FindPropertyRelative("reason");
            reason.stringValue = reason.stringValue.Replace("Aggressor superweapon:", "Superweapon of the Aggressor and the Merciless:");
        }
        Save(weapons);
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
            throw new InvalidOperationException("Build the Merciless in Edit Mode.");
    }

    /// <summary>The Aggressor's material settings under the hero's own material asset.</summary>
    private static Material CopyMaterial(string part)
    {
        var source = AssetDatabase.LoadAssetAtPath<Material>(DONOR_MATERIALS + part + ".mat");
        string path = $"{MATERIALS}Merciless_{part}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(source);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
        EditorUtility.CopySerialized(source, material);
        material.name = Path.GetFileNameWithoutExtension(path);
        return material;
    }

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
