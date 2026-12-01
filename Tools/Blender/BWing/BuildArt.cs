using System.IO;
using System.Linq;
using EmpireAtWar.Editor.Balance;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// unity command script run --file Tools/Blender/BWing/BuildArt.cs --entry BWingArt.Apply --json
// Copies staged art from Temp/SquadronImport/BWing/Output and builds the geometry-only BWing.prefab.
// Re-runnable: overwrites the same files, materials and prefab.
public static class BWingArt
{
    private const string STEM = "BWing";
    private const string STAGING = "Temp/SquadronImport/BWing/Output/";
    private const string MODEL_DIRECTORY = "Assets/Art/Models/RebellionShips/BWing/";
    private const string MATERIAL_DIRECTORY = "Assets/Art/Materials/Models/RebellionShips/BWing/";
    private const string TEXTURE_DIRECTORY = "Assets/Art/Textures/Models/RebellionShips/BWing/";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/SquadronIcon/Rebellion/BWingIcon.png";
    private const string PREFAB = "Assets/Prefabs/Models/Squadrons/BWing.prefab";
    // The B-Wing's long axis is its vertical main foil (canon 16.9 m). Y-Wing bomber (16 m) is 4 units long,
    // so the foil spans 4.2 units. Bow-stern depth follows from the source proportions.
    private const float FOIL_HEIGHT = 4.2f;

    public static object Apply()
    {
        Directory.CreateDirectory(MODEL_DIRECTORY);
        Directory.CreateDirectory(MATERIAL_DIRECTORY);
        Directory.CreateDirectory(TEXTURE_DIRECTORY);
        File.Copy(STAGING + STEM + ".fbx", MODEL_DIRECTORY + STEM + ".fbx", true);
        File.Copy(STAGING + STEM + "Icon.png", ICON, true);
        foreach (string texture in Directory.GetFiles(STAGING + "Textures", "*.png").Where(t => !t.EndsWith("_TeamMask.png")))
            File.Copy(texture, TEXTURE_DIRECTORY + Path.GetFileName(texture), true);
        AssetDatabase.Refresh();

        var manifest = JArray.Parse(File.ReadAllText(STAGING + "UnityMaterials.json"));
        var importer = (ModelImporter)AssetImporter.GetAtPath(MODEL_DIRECTORY + STEM + ".fbx");
        importer.globalScale = 1f;
        importer.useFileScale = false;
        importer.importAnimation = false;
        importer.importCameras = false;
        importer.importLights = false;
        importer.importNormals = ModelImporterNormals.Import;
        foreach (var group in manifest.Where(row => !(bool)row["hidden"]).GroupBy(row => (string)row["signature"]))
        {
            var row = group.First();
            bool additive = (string)row["shader"] == "MeshAdditive.fx";
            string path = MATERIAL_DIRECTORY + STEM + "_" + (additive ? "EngineGlow" : "Hull") + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find(additive ? "Universal Render Pipeline/Unlit" : "EmpireAtWar/Ship Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            foreach (var texture in ((JObject)row["textures"]).Properties())
            {
                bool normal = texture.Name == "normal";
                var textureImporter = (TextureImporter)AssetImporter.GetAtPath((string)texture.Value);
                textureImporter.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                textureImporter.sRGBTexture = !normal;
                textureImporter.flipGreenChannel = normal;
                textureImporter.alphaIsTransparency = false;
                textureImporter.alphaSource = additive ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
                textureImporter.SaveAndReimport();
                material.SetTexture(normal ? "_BumpMap" : "_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>((string)texture.Value));
            }
            material.SetColor("_BaseColor", Color.white);
            if (additive)
            {
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_Blend", 2f);
                material.SetFloat("_SrcBlend", (float)BlendMode.One);
                material.SetFloat("_DstBlend", (float)BlendMode.One);
                material.SetFloat("_ZWrite", 0f);
                material.SetFloat("_Cull", (float)CullMode.Off);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.renderQueue = 3000;
                material.SetOverrideTag("RenderType", "Transparent");
            }
            else
            {
                // Diffuse alpha holds no team mask (coverage 0.0015%). Recolor the red roundels
                // (hue ~0, median saturation 0.68, ~1.0% texel coverage) through HSV livery.
                material.EnableKeyword("_NORMALMAP");
                material.SetFloat("_Metallic", 0.2f);
                material.SetFloat("_Smoothness", 0.3f);
                material.SetFloat("_TeamMaskStrength", 0f);
                material.SetFloat("_TeamLiveryHue", 0f);
                material.SetFloat("_TeamLiveryHueRange", 0.07f);
                material.SetFloat("_TeamLiveryMinSaturation", 0.4f);
                material.SetFloat("_TeamLiveryStrength", 1f);
            }
            EditorUtility.SetDirty(material);
            foreach (var member in group)
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), (string)member["material"]), material);
        }
        importer.SaveAndReimport();
        var iconImporter = (TextureImporter)AssetImporter.GetAtPath(ICON);
        iconImporter.textureType = TextureImporterType.Sprite;
        iconImporter.spriteImportMode = SpriteImportMode.Single;
        iconImporter.alphaIsTransparency = true;
        iconImporter.mipmapEnabled = false;
        iconImporter.SaveAndReimport();

        var scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
        var root = new GameObject(STEM);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
        try
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(MODEL_DIRECTORY + STEM + ".fbx"), root.transform);
            PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            // Helpers (Col_Wing_01/02, COL, Shield) stay in the FBX/blend; game prefabs drop them (guide §7a).
            var hiddenNames = manifest.Where(row => (bool)row["hidden"]).Select(row => (string)row["mesh"]).ToHashSet();
            var stripped = BalancePrefabBindings.Components(model).OfType<MeshRenderer>().Where(r => hiddenNames.Contains(r.name)).ToArray();
            var strippedNames = stripped.Select(r => r.name).ToArray();
            foreach (var renderer in stripped) Object.DestroyImmediate(renderer.gameObject);
            var renderers = BalancePrefabBindings.Components(model).OfType<MeshRenderer>().ToArray();
            var hull = renderers.Where(r => !r.name.StartsWith("Engine_")).ToArray();
            var visibleBounds = Bounds(hull.Select(r => r.GetComponent<MeshFilter>()));
            float scale = FOIL_HEIGHT / visibleBounds.size.y;
            model.transform.localScale *= scale;
            model.transform.localPosition = -visibleBounds.center * scale;
            foreach (var renderer in renderers)
            {
                renderer.enabled = true;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            var finalBounds = Bounds(hull.Select(r => r.GetComponent<MeshFilter>()));
            var transforms = BalancePrefabBindings.Components(model).OfType<Transform>().ToArray();
            var muzzle = transforms.Single(t => t.name == "MuzzleA_00").position;
            var cockpit = transforms.First(t => t.name == "Cockpit").position;
            var engine = transforms.First(t => t.name == "Engine_00").position;
            PrefabUtility.SaveAsPrefabAsset(root, PREFAB);
            AssetDatabase.SaveAssets();
            return new
            {
                sourceBounds = visibleBounds.ToString("F4"), scale, finalSize = finalBounds.size.ToString("F4"), finalCenter = finalBounds.center.ToString("F4"),
                muzzleA00 = muzzle.ToString("F3"), cockpit = cockpit.ToString("F3"), engine00 = engine.ToString("F3"),
                renderers = renderers.Select(r => r.name).ToArray(), stripped = strippedNames, prefab = PREFAB
            };
        }
        finally
        {
            UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    private static Bounds Bounds(System.Collections.Generic.IEnumerable<MeshFilter> filters)
    {
        var points = filters.SelectMany(filter =>
        {
            var bounds = filter.sharedMesh.bounds;
            return new[] { -1f, 1f }.SelectMany(x => new[] { -1f, 1f }.SelectMany(y => new[] { -1f, 1f }.Select(z =>
                filter.transform.TransformPoint(bounds.center + Vector3.Scale(bounds.extents, new Vector3(x, y, z))))));
        }).ToArray();
        var result = new Bounds(points[0], Vector3.zero);
        foreach (var point in points.Skip(1)) result.Encapsulate(point);
        return result;
    }
}
