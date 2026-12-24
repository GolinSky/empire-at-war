using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Health;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>
/// Replaces the Separatist Lucrehulk's 256px OBJ artwork with the AotR Consortium_Lucrehulk hull (2048px CIS livery)
/// and its 34 attached turrets. Ship identity, data, weapons and registrations stay; only art-dependent values change.
/// Run after Prepare.py, Convert.py and Stage.py:
///   unity command script run --file Tools/Blender/LucrehulkReplacement/BuildLucrehulk.cs --entry LucrehulkBuilder.Art --json
/// </summary>
public static class LucrehulkBuilder
{
    private const string TOOLS = "Tools/Blender/LucrehulkReplacement/";
    private const string MODELS = "Assets/Art/Models/SeparatistShips/Lucrehulk/";
    private const string TEXTURES = "Assets/Art/Textures/Models/SeparatistShips/Lucrehulk";
    private const string MATERIALS = "Assets/Art/Materials/Models/SeparatistShips/Lucrehulk";
    private const string VISUAL = "Assets/Prefabs/Models/Ships/Separatist/Models/Lucrehulk.prefab";
    private const string SHIP_LIT = "EmpireAtWar/Ship Lit";
    private const string PARTICLES_UNLIT = "Universal Render Pipeline/Particles/Unlit";
    private static readonly string[] VARIANTS = { "Lucrehulk", "LucrehulkQuadTurret", "LucrehulkVenatorTurret" };

    // Current visible hull length (old OBJ hull, view space); the replacement keeps the ship's footprint.
    private const float LENGTH = 332.84f;
    private static readonly string[] ENGINE_BONES = { "HP_E_BONE", "HP_E_BONE01", "HP_E_BONE02" };

    // CIS blue paint on the Consortium albedos: hue 0.615-0.623 at saturation >= 0.4 (Large_Hull_Parts 19.5 %, Core_Ship 4.5 %).
    private const float LIVERY_HUE = 0.619f;
    private const float LIVERY_HUE_RANGE = 0.05f;
    private const float LIVERY_MIN_SATURATION = 0.4f;
    private static readonly string[] LIVERY_ALBEDOS =
        { "Lucrehulk_Consortium_Lucrehulk_Large_Hull_Parts", "Lucrehulk_Consortium_Lucrehulk_Core_Ship" };

    // Source Model_To_Attach mounts (Hardpoints_BlackSun_Space.xml, T_Lucrehulk_Battleship).
    private static readonly int[] QUAD_BONES = { 5, 6, 9, 10, 19, 20, 23, 24, 33, 34, 25, 26, 29, 30, 11, 12, 15, 16 };
    private static readonly int[] VENATOR_BONES = { 21, 22, 27, 28, 31, 32, 3, 4, 1, 2, 7, 8, 13, 14, 17, 18 };

    public static string Art()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Build the Lucrehulk in Edit Mode.");
        AssetDatabase.Refresh();
        ConfigureTextures();
        foreach (string variant in VARIANTS) ConfigureModel(variant);
        string visual = BuildVisual();
        AssetDatabase.SaveAssets();
        return visual;
    }

    // ---------- Art ----------

    private static void ConfigureTextures()
    {
        var normals = new HashSet<string>(VARIANTS.SelectMany(Rows).Select(row => (string)row["normal"]).Where(stem => stem != null));
        var staged = new HashSet<string>(VARIANTS.SelectMany(Rows).SelectMany(row => new[] { (string)row["base"], (string)row["normal"] })
            .Where(stem => stem != null));
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { TEXTURES }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string stem = Path.GetFileNameWithoutExtension(path);
            bool additive = stem.EndsWith("_Additive", StringComparison.Ordinal);
            if (!staged.Contains(stem) && !additive) continue; // the old OBJ albedos keep their settings until removed
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            bool normal = normals.Contains(stem);
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = !normal;
            importer.alphaIsTransparency = additive;
            importer.flipGreenChannel = normal;
            importer.mipmapEnabled = true;
            importer.SaveAndReimport();
        }
    }

    private static void ConfigureModel(string variant)
    {
        var model = (ModelImporter)AssetImporter.GetAtPath(MODELS + variant + ".fbx");
        model.globalScale = 0.02f;
        model.preserveHierarchy = true;
        model.importAnimation = false;
        model.isReadable = true;
        model.weldVertices = false;
        model.meshCompression = ModelImporterMeshCompression.Off;
        model.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        foreach (JToken row in Rows(variant))
        {
            if ((bool)row["hidden"] || IsHelperShader((string)row["shader"])) continue;
            string name = (string)row["name"], shader = (string)row["shader"], baseStem = (string)row["base"];
            string normalStem = (string)row["normal"];
            bool effect = shader.Contains("Additive") || shader.Contains("Shield");
            string materialPath = $"{MATERIALS}/{name}.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            {
                material = new Material(Shader.Find(effect ? PARTICLES_UNLIT : SHIP_LIT));
                AssetDatabase.CreateAsset(material, materialPath);
            }
            if (effect)
            {
                material.shader = Shader.Find(PARTICLES_UNLIT);
                material.SetTexture("_BaseMap", Texture(baseStem + "_Additive"));
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_Blend", 2f);
                material.SetFloat("_SrcBlend", (float)BlendMode.One);
                material.SetFloat("_DstBlend", (float)BlendMode.One);
                material.SetFloat("_SrcBlendAlpha", 1f);
                material.SetFloat("_DstBlendAlpha", 10f);
                material.SetFloat("_ZWrite", 0f);
                material.SetFloat("_Cull", 0f);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.renderQueue = 3000;
            }
            else
            {
                material.shader = Shader.Find(SHIP_LIT);
                material.SetTexture("_BaseMap", Texture(baseStem));
                if (normalStem != null)
                {
                    material.SetTexture("_BumpMap", Texture(normalStem));
                    material.EnableKeyword("_NORMALMAP");
                }
                material.SetColor("_BaseColor", Color.white);
                bool livery = LIVERY_ALBEDOS.Contains(baseStem);
                material.SetTexture("_TeamMaskMap", null);
                material.SetFloat("_TeamMaskStrength", 0f);
                material.SetFloat("_TeamLiveryHue", LIVERY_HUE);
                material.SetFloat("_TeamLiveryHueRange", LIVERY_HUE_RANGE);
                material.SetFloat("_TeamLiveryMinSaturation", LIVERY_MIN_SATURATION);
                material.SetFloat("_TeamLiveryStrength", livery ? 1f : 0f);
                if (material.HasProperty("_TeamRimStrength")) material.SetFloat("_TeamRimStrength", 0f);
                material.SetFloat("_Smoothness", 0.25f);
                material.SetFloat("_Metallic", 0.1f);
            }
            EditorUtility.SetDirty(material);
            model.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name), material);
        }
        AssetDatabase.SaveAssets();
        model.SaveAndReimport();
    }

    private static string BuildVisual()
    {
        var root = new GameObject("Lucrehulk");
        try
        {
            var geometry = new GameObject("Geometry");
            geometry.transform.SetParent(root.transform, false);
            GameObject hull = AddFbx("Lucrehulk", geometry.transform);
            Transform[] bones = hull.GetComponentsInChildren<Transform>(true);
            // Source Model_To_Attach on the hardpoint bone, with the ISD I Remake attachment basis (both FBXs at 0.02).
            foreach (var (variant, numbers) in new[] { ("LucrehulkQuadTurret", QUAD_BONES), ("LucrehulkVenatorTurret", VENATOR_BONES) })
            {
                foreach (int number in numbers)
                {
                    string bone = $"QTL_{number:00}";
                    GameObject turret = AddFbx(variant, Bone(bones, bone));
                    turret.name = bone + "_Turret";
                    turret.transform.localPosition = Vector3.zero;
                    turret.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    turret.transform.localScale = Vector3.one * 0.01f;
                }
            }
            if (root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Any(r => r.enabled))
                throw new InvalidOperationException("Unexpected skinned renderer in the Lucrehulk visual.");

            // Bow must face +Z: source engines sit aft.
            Bounds bounds = HullBounds(root.transform);
            float EngineZ() => ENGINE_BONES.Average(name => root.transform.InverseTransformPoint(Bone(bones, name).position).z);
            if (EngineZ() > bounds.center.z) geometry.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            bounds = HullBounds(root.transform);
            if (EngineZ() > bounds.center.z) throw new InvalidOperationException("Lucrehulk engines still sit forward of the hull center.");
            float scale = LENGTH / bounds.size.z;
            geometry.transform.localScale = Vector3.one * scale;
            bounds = HullBounds(root.transform);
            geometry.transform.localPosition = -bounds.center;
            bounds = HullBounds(root.transform);
            PrefabUtility.SaveAsPrefabAsset(root, VISUAL);
            return $"visual: turrets={QUAD_BONES.Length + VENATOR_BONES.Length} scale={scale:F5} " +
                   $"flipped={geometry.transform.localRotation != Quaternion.identity} size={bounds.size} " +
                   $"renderers={root.GetComponentsInChildren<MeshRenderer>(true).Length}";
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static GameObject AddFbx(string variant, Transform parent)
    {
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(MODELS + variant + ".fbx"), parent);
        PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        instance.name = variant;
        // Shadow volumes and source-hidden meshes stay in the FBX but not in the unit prefab.
        var helpers = new HashSet<string>(Rows(variant)
            .Where(row => (bool)row["hidden"] || IsHelperShader((string)row["shader"]))
            .Select(row => (string)row["name"]));
        foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true).ToArray())
            if (renderer.sharedMaterials.Any(m => m == null || helpers.Contains(m.name)))
            {
                if (renderer.transform.childCount > 0) throw new InvalidOperationException("Helper mesh has children: " + renderer.name);
                Object.DestroyImmediate(renderer.gameObject);
            }
        foreach (LODGroup lod in instance.GetComponentsInChildren<LODGroup>(true)) Object.DestroyImmediate(lod);
        return instance;
    }

    // ---------- Gameplay view, data, wreck, pick hull, placement ----------

    /// <summary>
    /// Swaps the view's hull in place. Every hardpoint keeps its id, type, weapon, arcs and bindings; weapons move to the
    /// nearest free source weapon socket (turret mount or LC cannon bone), systems to their source bones.
    /// Ship balance, abilities, bays and registrations are untouched.
    /// </summary>
    public static string View()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Build the Lucrehulk in Edit Mode.");
        var report = new List<string>();
        Vector3[] nozzles;
        float plumeWidth;
        Bounds bounds, banked;
        float radius;
        GameObject root = PrefabUtility.LoadPrefabContents(VIEW);
        try
        {
            var move = new SerializedObject(Component(root, "ShipMoveComponent"));
            var oldBody = (Transform)move.FindProperty("bodyTransform").objectReferenceValue;
            if (oldBody.name != OLD_BODY) throw new InvalidOperationException("Expected the old OBJ body, found " + oldBody.name);
            int hullLayer = oldBody.GetComponentsInChildren<MeshRenderer>(true).Single(r => r.name == "default").gameObject.layer;
            plumeWidth = oldBody.GetComponentsInChildren<TrailRenderer>(true).Average(t => t.widthMultiplier);

            var body = new GameObject("Body").transform;
            body.gameObject.layer = oldBody.gameObject.layer;
            body.SetParent(root.transform, false);
            body.SetSiblingIndex(oldBody.GetSiblingIndex());
            // Shield and the engine glow discs are project parts of the old body; they move to the new body.
            Transform shield = oldBody.Find("ShieldSurface");
            Transform[] discs = oldBody.Cast<Transform>().Where(t => t.name.StartsWith("EngineGlowDisc_", StringComparison.Ordinal)).ToArray();
            shield.SetParent(body, true);
            foreach (Transform disc in discs) disc.SetParent(body, true);

            var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL), body);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = Vector3.one;
            foreach (Transform part in visual.GetComponentsInChildren<Transform>(true)) part.gameObject.layer = hullLayer;
            move.FindProperty("bodyTransform").objectReferenceValue = body;
            move.ApplyModifiedPropertiesWithoutUndo();
            Object.DestroyImmediate(oldBody.gameObject);

            Transform[] sockets = visual.GetComponentsInChildren<Transform>(true);
            Vector3 Local(Transform t) => root.transform.InverseTransformPoint(t.position);
            MeshRenderer[] hull = HullRenderers(visual.transform);
            Vector3[] points = Points(root.transform, hull);
            bounds = BoundsOf(points);

            // Weapons: unique nearest source weapon socket, so each gun stays on its side and sector (arcs unchanged).
            WeaponHardPoint[] weapons = root.GetComponentsInChildren<WeaponHardPoint>(true);
            var free = sockets.Where(t => t.name.EndsWith("_Turret", StringComparison.Ordinal) ||
                                          System.Text.RegularExpressions.Regex.IsMatch(t.name, "^LC_\\d\\d$")).ToList();
            var pairs = weapons.SelectMany(w => free.Select(s => (w, s, d: (Local(s) - root.transform.InverseTransformPoint(w.transform.position)).sqrMagnitude)))
                .OrderBy(p => p.d).ToList();
            var placed = new Dictionary<WeaponHardPoint, Transform>();
            foreach (var (weapon, socket, _) in pairs)
            {
                if (placed.ContainsKey(weapon) || placed.ContainsValue(socket)) continue;
                placed[weapon] = socket;
            }
            foreach (var (weapon, socket) in placed)
            {
                report.Add($"{weapon.name}->{socket.name} moved {Vector3.Distance(weapon.transform.position, socket.position):F1}");
                Seat(root.transform, weapon, socket.position, points);
            }

            // Systems: source shield generator, middle engine and the two hangar glow planes.
            HardPoint[] systems = root.GetComponentsInChildren<HardPoint>(true).Where(p => !(p is WeaponHardPoint)).ToArray();
            foreach (HardPoint system in systems)
            {
                Transform socket = system.name switch
                {
                    "ShieldGenerator" => Bone(sockets, "HP_S_BONE01"),
                    "Engines" => Bone(sockets, "HP_E_BONE02"),
                    "HangarUnit" => Plane(sockets, "Plane01"),
                    "HangarUnit_2" => Plane(sockets, "Plane02"),
                    _ => throw new InvalidOperationException("Unmapped system hardpoint " + system.name),
                };
                Vector3 target = socket.GetComponent<Renderer>() != null ? socket.GetComponent<Renderer>().bounds.center : socket.position;
                report.Add($"{system.name}->{socket.name} moved {Vector3.Distance(system.transform.position, target):F1}");
                Seat(root.transform, system, target, points);
            }

            // Squadrons leave from the ring opening between the two hangar planes, on the ring mid-plane.
            var hangar = new SerializedObject(Component(root, "HangarComponent"));
            var launch = (Transform)hangar.FindProperty("launchPoint").objectReferenceValue;
            Vector3 planes = (Plane(sockets, "Plane01").GetComponent<Renderer>().bounds.center + Plane(sockets, "Plane02").GetComponent<Renderer>().bounds.center) / 2f;
            launch.position = planes;

            // Engine glow discs and trails follow the three source nozzles: the lens flare planes on the exits, ordered by x.
            nozzles = sockets.Where(t => t.name.StartsWith("LensEffect_Big", StringComparison.Ordinal) && t.GetComponent<Renderer>() != null)
                .Select(t => root.transform.InverseTransformPoint(t.GetComponent<Renderer>().bounds.center))
                .GroupBy(c => Mathf.RoundToInt(c.x)).Select(g => g.First()).OrderBy(c => c.x).ToArray();
            if (nozzles.Length != ENGINE_BONES.Length) throw new InvalidOperationException("Expected three engine nozzles, found " + nozzles.Length);
            var discGroups = discs.GroupBy(d => d.name.Substring("EngineGlowDisc_".Length, 2)).OrderBy(g => g.Average(d => Local(d).x)).ToArray();
            if (discGroups.Length != nozzles.Length) throw new InvalidOperationException("Expected three engine glow disc groups.");
            for (int i = 0; i < discGroups.Length; i++)
            {
                Vector3 center = new Vector3(discGroups[i].Average(d => Local(d).x), discGroups[i].Average(d => Local(d).y), discGroups[i].Average(d => Local(d).z));
                foreach (Transform disc in discGroups[i]) disc.position = root.transform.TransformPoint(Local(disc) - center + nozzles[i]);
            }

            // Renderer bindings.
            MonoBehaviour ship = Component(root, "Ship");
            SetReferences(ship, "explosionHullRenderers", hull);
            MeshRenderer[] visible = visual.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled).ToArray();
            MonoBehaviour renderState = Component(root, "UnitRenderStateComponent");
            Object[] keptState = Refs(renderState, "meshRenderers").Where(o => o != null).ToArray();
            SetReferences(renderState, "meshRenderers", visible.Cast<Object>().Concat(keptState).ToArray());
            MonoBehaviour fog = Component(root, "FogVisibilityComponent");
            Object[] keptFog = Refs(fog, "renderers").Where(o => o != null).ToArray();
            SetReferences(fog, "renderers", keptFog.Concat(visible).ToArray());

            var shieldView = (Shield)new SerializedObject(Component(root, "HealthComponent")).FindProperty("shieldView").objectReferenceValue;
            EmpireAtWar.Editor.ShieldHullBaker.Bake(root.transform, shieldView);

            // 8 degrees = BodyRotationMaxAngle in the ship data; more reaches the Deep tier's hulls (Malevolence).
            banked = BoundsOf(new[] { -8f, 0f, 8f }.SelectMany(angle => points.Select(p => Quaternion.Euler(0, 0, angle) * p)).ToArray());
            radius = Mathf.Ceil(points.Max(p => new Vector2(p.x, p.z).magnitude)) + 2f;
            BoxCollider box = root.GetComponent<BoxCollider>();
            box.center = bounds.center;
            box.size = bounds.size;
            PrefabUtility.SaveAsPrefabAsset(root, VIEW);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
        EmpireAtWar.Editor.Ship.ShipEnginePlumeSetup.Apply(VIEW, nozzles, nozzles.Select(_ => plumeWidth).ToArray());

        // Ship data: only the art-derived extents. Balance, loadout, abilities and bays stay.
        var data = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(DATA));
        data.FindProperty("<HullBottom>k__BackingField").floatValue = banked.min.y;
        data.FindProperty("<HullTop>k__BackingField").floatValue = banked.max.y;
        data.FindProperty("<NavigationRadius>k__BackingField").floatValue = radius;
        data.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(data.targetObject);

        string wreckGuid = AssetDatabase.AssetPathToGUID(WRECK);
        EmpireAtWar.Editor.Rendering.ShipWreckBuilder.Build(VIEW);
        if (AssetDatabase.AssetPathToGUID(WRECK) != wreckGuid) throw new InvalidOperationException("Wreck prefab GUID changed.");
        var bake = typeof(EmpireAtWar.Editor.ShipPickHullBaker).GetMethod("Bake", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        var pick = (Mesh)bake.Invoke(null, new object[] { AssetDatabase.LoadAssetAtPath<ScriptableObject>(DATA), VIEW });
        BuildPreview(bounds);
        string fit = Fit();
        AssetDatabase.SaveAssets();
        return fit + $"\nview: size={bounds.size} bottom={banked.min.y:F2} top={banked.max.y:F2} radius={radius} " +
               $"nozzles={string.Join(" ", nozzles.Select(n => n.ToString("F1")))} pick={pick.vertexCount}@{AssetDatabase.GetAssetPath(pick)}\n" +
               string.Join("\n", report);
    }

    /// <summary>
    /// Selection ring centered on the hull (HealthOverlayAnchorTests: every enabled mesh except shield and engine glow
    /// discs) and the vision hull baked by the project's ShipVisionHullBaker. Rerunnable.
    /// </summary>
    public static string Fit()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(VIEW);
        Vector3 center;
        try
        {
            var glows = new HashSet<Object>();
            foreach (MonoBehaviour glow in root.GetComponentsInChildren<MonoBehaviour>(true).Where(c => c.GetType().Name == "ShipEngineGlowComponent"))
            {
                SerializedProperty list = new SerializedObject(glow).FindProperty("glows");
                for (int i = 0; i < list.arraySize; i++) glows.Add(list.GetArrayElementAtIndex(i).FindPropertyRelative("renderer").objectReferenceValue);
            }
            Bounds hull = root.GetComponentsInChildren<MeshRenderer>()
                .Where(r => r.enabled && r.GetComponent<Shield>() == null && !glows.Contains(r) && r.localBounds.extents != Vector3.zero)
                .Select(r => r.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; });
            var selection = new SerializedObject(Component(root, "SelectionComponent"));
            var ring = (SpriteRenderer)selection.FindProperty("selectedRenderer").objectReferenceValue;
            Vector3 offset = ring.transform.TransformPoint(ring.sprite.bounds.center) - ring.transform.position;
            ring.transform.position = new Vector3(hull.center.x - offset.x, ring.transform.position.y, hull.center.z - offset.z);
            center = ring.transform.TransformPoint(ring.sprite.bounds.center);
            PrefabUtility.SaveAsPrefabAsset(root, VIEW);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
        Vector2[] vision = EmpireAtWar.Editor.ShipVisionHullBaker.MeasureHull(AssetDatabase.LoadAssetAtPath<GameObject>(VIEW));
        var data = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(DATA));
        SerializedProperty hullPoints = data.FindProperty("visionHull");
        hullPoints.arraySize = vision.Length;
        for (int i = 0; i < vision.Length; i++) hullPoints.GetArrayElementAtIndex(i).vector2Value = vision[i];
        data.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(data.targetObject);
        AssetDatabase.SaveAssets();
        return $"fit: ring center {center:F2}, vision hull {vision.Length} points";
    }

    private const string VIEW = "Assets/Prefabs/Models/Ships/Separatist/View/LucrehulkShipView.prefab";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/LucrehulkReinforcementView.prefab";
    private const string WRECK = "Assets/Prefabs/Models/Wrecks/LucrehulkWreckView.prefab";
    private const string DATA = "Assets/Settings/Data/Ship/Separatist/LucrehulkShipData.asset";
    private const string OLD_BODY = "cis_cap_fedcoreship";

    // Hangar glow plane mesh (a bone shares the name).
    private static Transform Plane(Transform[] sockets, string name) =>
        sockets.Single(t => t.name.Equals(name, StringComparison.OrdinalIgnoreCase) && t.GetComponent<Renderer>() != null);

    // Hardpoint on its socket; the destroyed-effect anchor on the nearest hull vertex. Rotation, scale and config stay.
    private static void Seat(Transform root, HardPoint point, Vector3 worldPosition, Vector3[] hull)
    {
        point.transform.position = worldPosition;
        var config = new SerializedObject(point);
        var anchor = (Transform)config.FindProperty("destroyedVfxAnchor").objectReferenceValue;
        if (anchor == null) return;
        Vector3 origin = root.InverseTransformPoint(worldPosition);
        anchor.position = root.TransformPoint(hull.OrderBy(v => (v - origin).sqrMagnitude).First());
    }

    private static void BuildPreview(Bounds bounds)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(PREVIEW);
        try
        {
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            root.transform.localScale = Vector3.one;
            foreach (Transform child in root.transform.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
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
            config.ApplyModifiedPropertiesWithoutUndo();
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

    // ---------- Helpers ----------

    private static MonoBehaviour Component(GameObject root, string typeName) =>
        root.GetComponentsInChildren<MonoBehaviour>(true).Single(c => c != null && c.GetType().Name == typeName);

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
        config.ApplyModifiedPropertiesWithoutUndo();
    }

    private static Vector3[] Points(Transform space, MeshRenderer[] renderers) => renderers
        .SelectMany(r => r.GetComponent<MeshFilter>().sharedMesh.vertices
            .Select(vertex => space.InverseTransformPoint(r.transform.TransformPoint(vertex)))).ToArray();

    private static Bounds BoundsOf(Vector3[] points)
    {
        var bounds = new Bounds(points[0], Vector3.zero);
        foreach (Vector3 point in points) bounds.Encapsulate(point);
        return bounds;
    }


    private static JArray Rows(string variant) => JArray.Parse(File.ReadAllText(TOOLS + variant + "Materials.json"));

    private static bool IsHelperShader(string shader) => shader == "MeshShadowVolume.fx" || shader == "MeshCollision.fx";

    private static Texture2D Texture(string stem)
    {
        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TEXTURES}/{stem}.png");
        if (texture == null) throw new InvalidOperationException($"Missing staged texture {TEXTURES}/{stem}.png");
        return texture;
    }

    private static Transform Bone(Transform[] bones, string name) =>
        bones.Single(t => t.name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static MeshRenderer[] HullRenderers(Transform root) => root.GetComponentsInChildren<MeshRenderer>(true)
        .Where(r => r.enabled && r.sharedMaterials.All(m => m != null && m.shader.name == SHIP_LIT)).ToArray();

    private static Bounds HullBounds(Transform root)
    {
        Vector3[] points = HullRenderers(root).SelectMany(r => r.GetComponent<MeshFilter>().sharedMesh.vertices
            .Select(v => root.InverseTransformPoint(r.transform.TransformPoint(v)))).ToArray();
        var bounds = new Bounds(points[0], Vector3.zero);
        foreach (Vector3 point in points) bounds.Encapsulate(point);
        return bounds;
    }
}
