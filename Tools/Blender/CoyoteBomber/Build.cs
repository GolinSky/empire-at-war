using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// One-time A6 import construction for the FotR Coyote bomber. Writes only Coyote-owned assets.
// Registration (AssetMappingData, Addressables, FactionsData, WeaponsData, icons, SFX) is Phase B.
// Run: unity command script run --file Tools/Blender/CoyoteBomber/Build.cs --entry CoyoteBuild.Apply --json
public static class CoyoteBuild
{
    private const string STEM = "CoyoteBomber";
    private const string STAGING = "Temp/SquadronImport/CoyoteBomber/Output/";
    private const string MODEL_DIRECTORY = "Assets/Art/Models/SeparatistShips/CoyoteBomber/";
    private const string MATERIAL_DIRECTORY = "Assets/Art/Materials/Models/SeparatistShips/CoyoteBomber/";
    private const string TEXTURE_DIRECTORY = "Assets/Art/Textures/Models/SeparatistShips/CoyoteBomber/";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/SquadronIcon/Separatist/CoyoteBomberIcon.png";
    private const string PREFABS = "Assets/Prefabs/Models/Squadrons/";
    private const string MODEL_PREFAB = PREFABS + STEM + ".prefab";
    private const string VIEW_PREFAB = PREFABS + STEM + "SquadronView.prefab";
    private const string DONOR_VIEW = PREFABS + "HyenaBomberSquadronView.prefab";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/CoyoteBomberReinforcementView.prefab";
    private const string DONOR_PREVIEW = "Assets/Prefabs/Ui/Reinforcement/HyenaBomberReinforcementView.prefab";
    private const string DATA_DIRECTORY = "Assets/Settings/Data/Squadron/";
    private const string DATA = DATA_DIRECTORY + STEM + "SquadronData.asset";
    private const string FLIGHT_MESH = MODEL_DIRECTORY + STEM + "FlightMesh.asset";
    private const string HULL_MESH = "Coyote_LOD2";
    private const string LIGHTS_MESH = "Coyote_Lights";
    private const string LASER_MUZZLE = "MuzzleC_00";
    private const string TORPEDO_MUZZLE = "MuzzleA_00";
    // Provisional gameplay size: 4.5 units long (Hyena 5.0); light bomber, wide wings.
    private const float TARGET_LENGTH = 4.5f;
    private const int MEMBER_COUNT = 6;
    private const float FORMATION_SPACING = 6f;

    public static object Apply()
    {
        var art = Art();
        var model = Model();
        var view = View();
        var preview = Placement();
        var data = Data();
        AssetDatabase.SaveAssets();
        return new { art, model, view, preview, data };
    }

    public static object Art()
    {
        Directory.CreateDirectory(MODEL_DIRECTORY);
        Directory.CreateDirectory(MATERIAL_DIRECTORY);
        Directory.CreateDirectory(TEXTURE_DIRECTORY);
        File.Copy(STAGING + STEM + ".fbx", MODEL_DIRECTORY + STEM + ".fbx", true);
        File.Copy(STAGING + STEM + "Icon.png", ICON, true);
        foreach (string texture in Directory.GetFiles(STAGING + "Textures", "*.png"))
            File.Copy(texture, TEXTURE_DIRECTORY + Path.GetFileName(texture), true);
        AssetDatabase.Refresh();

        var importer = (ModelImporter)AssetImporter.GetAtPath(MODEL_DIRECTORY + STEM + ".fbx");
        importer.globalScale = 1f;
        importer.useFileScale = true;
        importer.importAnimation = false;
        importer.importCameras = false;
        importer.importLights = false;
        importer.importNormals = ModelImporterNormals.Import;
        importer.importTangents = ModelImporterTangents.CalculateMikk;
        importer.materialImportMode = ModelImporterMaterialImportMode.None;
        importer.SaveAndReimport();

        string albedo = TEXTURE_DIRECTORY + STEM + "_CIS_CoyoteBomber.png";
        string normal = TEXTURE_DIRECTORY + STEM + "_CIS_CoyoteBomber_normal.png";
        string lights = TEXTURE_DIRECTORY + STEM + "_CIS_CoyoteBomber_lights.png";
        string mask = TEXTURE_DIRECTORY + STEM + "_Hull_TeamMask.png";
        ConfigureTexture(albedo, TextureImporterType.Default, true, false);
        ConfigureTexture(normal, TextureImporterType.NormalMap, false, true);
        ConfigureTexture(lights, TextureImporterType.Default, true, false);
        ConfigureTexture(mask, TextureImporterType.Default, false, false);

        var hull = LoadOrCreateMaterial(MATERIAL_DIRECTORY + STEM + "_Hull.mat", Shader.Find("EmpireAtWar/Ship Lit"));
        hull.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(albedo));
        hull.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normal));
        hull.SetTexture("_TeamMaskMap", AssetDatabase.LoadAssetAtPath<Texture2D>(mask));
        hull.SetColor("_BaseColor", Color.white);
        hull.SetFloat("_Metallic", 0.15f);
        hull.SetFloat("_Smoothness", 0.35f);
        hull.SetFloat("_TeamMaskStrength", 1f);
        hull.SetFloat("_TeamLiveryStrength", 0f);
        EditorUtility.SetDirty(hull);

        var glow = LoadOrCreateMaterial(MATERIAL_DIRECTORY + STEM + "_Lights.mat", Shader.Find("Universal Render Pipeline/Unlit"));
        glow.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(lights));
        glow.SetColor("_BaseColor", Color.white);
        glow.SetFloat("_Surface", 1f);
        glow.SetFloat("_Blend", 2f);
        glow.SetFloat("_SrcBlend", (float)BlendMode.One);
        glow.SetFloat("_DstBlend", (float)BlendMode.One);
        glow.SetFloat("_ZWrite", 0f);
        glow.SetFloat("_Cull", (float)CullMode.Off);
        glow.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        glow.renderQueue = 3000;
        glow.SetOverrideTag("RenderType", "Transparent");
        EditorUtility.SetDirty(glow);

        var iconImporter = (TextureImporter)AssetImporter.GetAtPath(ICON);
        iconImporter.textureType = TextureImporterType.Sprite;
        iconImporter.spriteImportMode = SpriteImportMode.Single;
        iconImporter.alphaIsTransparency = true;
        iconImporter.mipmapEnabled = false;
        iconImporter.SaveAndReimport();
        AssetDatabase.SaveAssets();
        return new { hull = hull.shader.name, glow = glow.shader.name };
    }

    // Visual prefab: one merged flight mesh (hull LOD2 + additive lights) plus source muzzle empties,
    // centered on the visible bounds, bow +Z, up +Y, length TARGET_LENGTH.
    public static object Model()
    {
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(MODEL_DIRECTORY + STEM + ".fbx");
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var source = (GameObject)Object.Instantiate(fbx);
            SceneManager.MoveGameObjectToScene(source, scene);
            var transforms = source.GetComponentsInChildren<Transform>(true);
            var hullRenderer = transforms.Single(t => t.name == HULL_MESH).GetComponent<MeshRenderer>();
            var lightRenderer = transforms.Single(t => t.name == LIGHTS_MESH).GetComponent<MeshRenderer>();
            var muzzles = transforms.Where(t => t.name.StartsWith("Muzzle", StringComparison.Ordinal)).OrderBy(t => t.name).ToArray();
            if (muzzles.Length != 9) throw new InvalidOperationException("Coyote source has 9 muzzle bones; found " + muzzles.Length);

            // Bow from the twin nose cannons; source up (ALO +Z) arrives as Unity +Y.
            Bounds world = hullRenderer.bounds;
            world.Encapsulate(lightRenderer.bounds);
            Vector3 nose = (Find(transforms, "MuzzleC_00").position + Find(transforms, "MuzzleC_01").position) / 2f;
            Vector3 forward = Vector3.ProjectOnPlane(nose - world.center, Vector3.up).normalized;
            Quaternion rotation = Quaternion.FromToRotation(forward, Vector3.forward);
            // Measure length along the bow after rotation.
            var corners = Vertices(hullRenderer).Concat(Vertices(lightRenderer)).Select(p => rotation * p).ToArray();
            var rotated = new Bounds(corners[0], Vector3.zero);
            foreach (var p in corners.Skip(1)) rotated.Encapsulate(p);
            float scale = TARGET_LENGTH / rotated.size.z;
            Matrix4x4 bake = Matrix4x4.Scale(Vector3.one * scale) * Matrix4x4.Translate(-rotated.center) * Matrix4x4.Rotate(rotation);

            var mesh = new Mesh { name = STEM + "FlightMesh" };
            mesh.CombineMeshes(new[]
            {
                new CombineInstance { mesh = hullRenderer.GetComponent<MeshFilter>().sharedMesh, transform = bake * hullRenderer.transform.localToWorldMatrix },
                new CombineInstance { mesh = lightRenderer.GetComponent<MeshFilter>().sharedMesh, transform = bake * lightRenderer.transform.localToWorldMatrix },
            }, false, true);
            mesh.RecalculateBounds();
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(FLIGHT_MESH);
            if (existing == null) AssetDatabase.CreateAsset(mesh, FLIGHT_MESH);
            else { EditorUtility.CopySerialized(mesh, existing); mesh = existing; EditorUtility.SetDirty(existing); }

            var root = new GameObject(STEM);
            SceneManager.MoveGameObjectToScene(root, scene);
            var flight = new GameObject("FlightMesh", typeof(MeshFilter), typeof(MeshRenderer));
            flight.transform.SetParent(root.transform, false);
            flight.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = flight.GetComponent<MeshRenderer>();
            renderer.sharedMaterials = new[]
            {
                AssetDatabase.LoadAssetAtPath<Material>(MATERIAL_DIRECTORY + STEM + "_Hull.mat"),
                AssetDatabase.LoadAssetAtPath<Material>(MATERIAL_DIRECTORY + STEM + "_Lights.mat"),
            };
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            foreach (var muzzle in muzzles)
            {
                var empty = new GameObject(muzzle.name);
                empty.transform.SetParent(root.transform, false);
                empty.transform.localPosition = bake.MultiplyPoint3x4(muzzle.position);
            }
            PrefabUtility.SaveAsPrefabAsset(root, MODEL_PREFAB);
            AssetDatabase.SaveAssets();
            return new
            {
                scale, sourceSize = rotated.size.ToString("F4"), size = mesh.bounds.size.ToString("F4"), center = mesh.bounds.center.ToString("F4"),
                triangles = mesh.triangles.Length / 3, subMeshes = mesh.subMeshCount,
                laser = bake.MultiplyPoint3x4(Find(transforms, LASER_MUZZLE).position).ToString("F3"),
                torpedo = bake.MultiplyPoint3x4(Find(transforms, TORPEDO_MUZZLE).position).ToString("F3"),
            };
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    public static object View()
    {
        var root = PrefabUtility.LoadPrefabContents(DONOR_VIEW);
        try
        {
            root.name = STEM + "SquadronView";
            var bindings = root.GetComponent<EntityBindings>();
            var fighters = References(bindings.SquadronHealth, "fighters").Cast<FighterHardPoint>().ToList();
            foreach (var extra in fighters.Skip(MEMBER_COUNT).ToArray()) Object.DestroyImmediate(extra.gameObject);
            fighters = fighters.Take(MEMBER_COUNT).ToList();
            var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(MODEL_PREFAB);
            var guns = new List<WeaponHardPoint>();
            for (int i = 0; i < fighters.Count; i++)
            {
                var fighter = fighters[i];
                fighter.name = "Coyote" + i;
                var body = fighter.Body;
                var laser = body.Cast<Transform>().Single(t => t.name == "LaserPort").GetComponent<WeaponHardPoint>();
                var torpedo = body.Cast<Transform>().Single(t => t.name == "ProtonTorpedoLauncher").GetComponent<FighterTorpedoHardPoint>();
                foreach (var child in body.Cast<Transform>().Where(t => t.name == "LaserStarboard" || t.name == "HyenaBomber").ToArray())
                    Object.DestroyImmediate(child.gameObject);
                var model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, body);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                foreach (var t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = body.gameObject.layer;
                laser.name = "LaserNose";
                laser.transform.localPosition = model.transform.Find(LASER_MUZZLE).localPosition;
                laser.transform.localRotation = Quaternion.identity;
                torpedo.name = "ProtonTorpedoLauncher";
                torpedo.transform.localPosition = model.transform.Find(TORPEDO_MUZZLE).localPosition;
                torpedo.transform.localRotation = Quaternion.identity;
                Set(laser, so => { so.FindProperty("<Id>k__BackingField").intValue = i * 2; so.FindProperty("<WeaponType>k__BackingField").intValue = (int)EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("CoyoteLaser"); });
                Set(torpedo, so => { so.FindProperty("<Id>k__BackingField").intValue = i * 2 + 1; so.FindProperty("<WeaponType>k__BackingField").intValue = (int)EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("CoyoteTorpedo"); so.FindProperty("fighterIndex").intValue = i; });
                Set(fighter, so =>
                {
                    so.FindProperty("id").intValue = i;
                    so.FindProperty("gun").objectReferenceValue = laser;
                    var additional = so.FindProperty("additionalGuns");
                    additional.arraySize = 1;
                    additional.GetArrayElementAtIndex(0).objectReferenceValue = torpedo;
                });
                var slot = SquadronFormation.GetSlot(i, FORMATION_SPACING);
                fighter.transform.localPosition = new Vector3(slot.X, slot.Y, slot.Z);
                guns.Add(laser);
                guns.Add(torpedo);
            }
            SetList(bindings.SquadronHealth, "fighters", fighters.Cast<Object>().ToArray());
            SetList(bindings.SquadronFlight, "fighters", fighters.Cast<Object>().ToArray());
            SetList(bindings.Weapons.Single(), "hardPoints", guns.Cast<Object>().ToArray());
            SetList(bindings, "<Injectables>k__BackingField", fighters.SelectMany(f => new Object[] { f, guns[f.Id * 2], guns[f.Id * 2 + 1] }).ToArray());
            SetList(bindings.FogVisibility.Single(), "renderers", root.GetComponentsInChildren<MeshRenderer>(true).Cast<Object>().ToArray());
            var icon = new SerializedObject(bindings.SquadronIcon);
            var image = (UnityEngine.UI.Image)icon.FindProperty("iconImage").objectReferenceValue;
            image.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
            EditorUtility.SetDirty(image);
            PrefabUtility.SaveAsPrefabAsset(root, VIEW_PREFAB);
            return new { fighters = fighters.Count, mounts = guns.Count, renderers = root.GetComponentsInChildren<MeshRenderer>(true).Length };
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    public static object Placement()
    {
        var root = PrefabUtility.LoadPrefabContents(DONOR_PREVIEW);
        try
        {
            root.name = STEM + "ReinforcementView";
            foreach (Transform child in root.transform.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
            var spawn = root.GetComponents<MonoBehaviour>().Single(c => c.GetType().Name == "UnitSpawnView");
            var hologram = (Material)new SerializedObject(spawn).FindProperty("hologramMaterial").objectReferenceValue;
            var renderers = new List<MeshRenderer>();
            for (int i = 0; i < MEMBER_COUNT; i++)
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(MODEL_PREFAB), root.transform);
                var slot = SquadronFormation.GetSlot(i, FORMATION_SPACING);
                model.transform.localPosition = new Vector3(slot.X, slot.Y, slot.Z);
                foreach (var r in model.GetComponentsInChildren<MeshRenderer>(true))
                {
                    r.sharedMaterials = Enumerable.Repeat(hologram, r.sharedMaterials.Length).ToArray();
                    renderers.Add(r);
                }
            }
            SetList(spawn, "meshRenderers", renderers.Cast<Object>().ToArray());
            Bounds bounds = renderers[0].bounds;
            foreach (var r in renderers.Skip(1)) bounds.Encapsulate(r.bounds);
            var collider = root.GetComponent<BoxCollider>();
            collider.center = bounds.center;
            collider.size = bounds.size;
            PrefabUtility.SaveAsPrefabAsset(root, PREVIEW);
            return new { renderers = renderers.Count, bounds = bounds.ToString("F3") };
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    public static object Data()
    {
        if (AssetDatabase.LoadAssetAtPath<Object>(DATA) == null)
            AssetDatabase.CopyAsset(DATA_DIRECTORY + "HyenaBomberSquadronData.asset", DATA);
        var data = new SerializedObject(AssetDatabase.LoadAssetAtPath<SquadronData>(DATA));
        // Provisional A6 targets (main plan): 6 craft, 1,400 hull, 0 shields, cruise ~40 / combat ~46.
        foreach (var row in new[] { ("MemberHull", 233f), ("MemberShields", 0f), ("CruiseSpeed", 40f), ("CombatSpeed", 46f),
            ("FormationSpacing", FORMATION_SPACING), ("NavigationRadius", NavigationRadius()) })
            data.FindProperty("<" + row.Item1 + ">k__BackingField").floatValue = row.Item2;
        data.FindProperty("<MemberCount>k__BackingField").intValue = MEMBER_COUNT;
        var loadout = data.FindProperty("weaponLoadout");
        loadout.arraySize = 2;
        loadout.GetArrayElementAtIndex(0).FindPropertyRelative("weaponType").intValue = (int)EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("CoyoteLaser");
        loadout.GetArrayElementAtIndex(0).FindPropertyRelative("count").intValue = MEMBER_COUNT;
        loadout.GetArrayElementAtIndex(1).FindPropertyRelative("weaponType").intValue = (int)EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("CoyoteTorpedo");
        loadout.GetArrayElementAtIndex(1).FindPropertyRelative("count").intValue = MEMBER_COUNT;
        data.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(data.targetObject);
        AssetDatabase.SaveAssets();
        var asset = (SquadronData)data.targetObject;
        return new { asset.name, asset.MemberCount, asset.TotalHull, asset.CruiseSpeed, asset.CombatSpeed, asset.NavigationRadius };
    }

    // Formation radius about the slot centroid plus half the craft span, rounded up.
    private static float NavigationRadius()
    {
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(FLIGHT_MESH);
        float member = Mathf.Max(mesh.bounds.extents.x, mesh.bounds.extents.z);
        var slots = Enumerable.Range(0, MEMBER_COUNT).Select(i => { var s = SquadronFormation.GetSlot(i, FORMATION_SPACING); return new Vector2(s.X, s.Z); }).ToArray();
        var centroid = slots.Aggregate(Vector2.zero, (a, b) => a + b) / slots.Length;
        return Mathf.Ceil(slots.Max(s => (s - centroid).magnitude) + member);
    }

    private static Transform Find(IEnumerable<Transform> transforms, string name) => transforms.Single(t => t.name == name);

    private static IEnumerable<Vector3> Vertices(Renderer renderer) =>
        renderer.GetComponent<MeshFilter>().sharedMesh.vertices.Select(renderer.transform.TransformPoint);

    private static void ConfigureTexture(string path, TextureImporterType type, bool srgb, bool flipGreen)
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = type;
        importer.sRGBTexture = srgb;
        importer.flipGreenChannel = flipGreen;
        importer.alphaIsTransparency = false;
        importer.SaveAndReimport();
    }

    private static Material LoadOrCreateMaterial(string path, Shader shader)
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) { material.shader = shader; return material; }
        material = new Material(shader);
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    private static IEnumerable<Object> References(Object target, string field)
    {
        var p = new SerializedObject(target).FindProperty(field);
        return Enumerable.Range(0, p.arraySize).Select(i => p.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
    }

    private static void Set(Object target, Action<SerializedObject> edit)
    {
        var so = new SerializedObject(target);
        edit(so);
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetList(Object target, string field, Object[] values) => Set(target, so =>
    {
        var p = so.FindProperty(field);
        p.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
    });
}
