using System.IO;
using System.Linq;
using EmpireAtWar.Editor.Balance;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// unity command script run --file Tools/Blender/SkiprayBlastboat/BuildArt.cs --entry SkiprayArt.Apply --json
// Copies staged art from Temp/SquadronImport/SkiprayBlastboat/Output and builds the geometry-only SkiprayBlastboat.prefab.
// Re-runnable: overwrites the same files, material and prefab.
public static class SkiprayArt
{
    private const string STEM = "SkiprayBlastboat";
    private const string STAGING = "Temp/SquadronImport/" + STEM + "/Output/";
    private const string MODEL_DIRECTORY = "Assets/Art/Models/UnderworldShips/" + STEM + "/";
    private const string MATERIAL_DIRECTORY = "Assets/Art/Materials/Models/UnderworldShips/" + STEM + "/";
    private const string TEXTURE_DIRECTORY = "Assets/Art/Textures/Models/UnderworldShips/" + STEM + "/";
    private const string ICON_DIRECTORY = "Assets/Art/Textures/Ui/Icons/SquadronIcon/Underworld/";
    private const string PREFAB = "Assets/Prefabs/Models/Squadrons/" + STEM + ".prefab";
    // Base length = the ARC-170 reference (12.71 m = 4.02 units). The squadron view's body scale adds the lore size.
    private const float BASE_LENGTH = 4.02f;

    public static object Apply()
    {
        foreach (string directory in new[] { MODEL_DIRECTORY, MATERIAL_DIRECTORY, TEXTURE_DIRECTORY, ICON_DIRECTORY })
            Directory.CreateDirectory(directory);
        string icon = ICON_DIRECTORY + STEM + "Icon.png";
        File.Copy(STAGING + STEM + ".fbx", MODEL_DIRECTORY + STEM + ".fbx", true);
        File.Copy(STAGING + STEM + "Icon.png", icon, true);
        foreach (string texture in Directory.GetFiles(STAGING + "Textures", "*.png"))
            File.Copy(texture, TEXTURE_DIRECTORY + Path.GetFileName(texture), true);
        AssetDatabase.Refresh();

        string materialPath = MATERIAL_DIRECTORY + STEM + "_Hull.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (material == null)
        {
            material = new Material(Shader.Find("EmpireAtWar/Ship Lit"));
            AssetDatabase.CreateAsset(material, materialPath);
        }
        foreach (var (suffix, property) in new[] { ("Albedo", "_BaseMap"), ("Normal", "_BumpMap"), ("TeamMask", "_TeamMaskMap") })
        {
            string path = TEXTURE_DIRECTORY + STEM + "_" + suffix + ".png";
            var textureImporter = (TextureImporter)AssetImporter.GetAtPath(path);
            textureImporter.textureType = suffix == "Normal" ? TextureImporterType.NormalMap : TextureImporterType.Default;
            textureImporter.sRGBTexture = suffix == "Albedo";
            textureImporter.flipGreenChannel = suffix == "Normal";
            textureImporter.alphaSource = TextureImporterAlphaSource.None;
            textureImporter.SaveAndReimport();
            material.SetTexture(property, AssetDatabase.LoadAssetAtPath<Texture2D>(path));
        }
        material.SetColor("_BaseColor", Color.white);
        material.SetFloat("_Metallic", 0.2f);
        material.SetFloat("_Smoothness", 0.3f);
        // The source diffuse alpha is an authored mask (15.4% coverage), so no hue livery is needed.
        material.SetFloat("_TeamMaskStrength", 1f);
        material.SetFloat("_TeamLiveryStrength", 0f);
        EditorUtility.SetDirty(material);

        var manifest = JArray.Parse(File.ReadAllText(STAGING + "UnityMaterials.json"));
        var importer = (ModelImporter)AssetImporter.GetAtPath(MODEL_DIRECTORY + STEM + ".fbx");
        importer.globalScale = 1f;
        importer.useFileScale = false;
        importer.importAnimation = false;
        importer.importCameras = false;
        importer.importLights = false;
        importer.importNormals = ModelImporterNormals.Import;
        foreach (var row in manifest.Where(row => !(bool)row["hidden"]))
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), (string)row["material"]), material);
        importer.SaveAndReimport();
        var iconImporter = (TextureImporter)AssetImporter.GetAtPath(icon);
        iconImporter.textureType = TextureImporterType.Sprite;
        iconImporter.spriteImportMode = SpriteImportMode.Single;
        iconImporter.alphaIsTransparency = true;
        iconImporter.mipmapEnabled = false;
        iconImporter.SaveAndReimport();

        var scene = EditorSceneManager.NewPreviewScene();
        var root = new GameObject(STEM);
        SceneManager.MoveGameObjectToScene(root, scene);
        try
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(MODEL_DIRECTORY + STEM + ".fbx"), root.transform);
            PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            // LOD0, shadow, collision and muzzle flash cards stay in the FBX; game prefabs drop them.
            var hiddenNames = manifest.Where(row => (bool)row["hidden"]).Select(row => (string)row["mesh"]).ToHashSet();
            foreach (var renderer in BalancePrefabBindings.Components(model).OfType<MeshRenderer>().Where(r => hiddenNames.Contains(r.name)).ToArray())
                Object.DestroyImmediate(renderer.gameObject);
            // Unity builds an LODGroup from the _LOD0/_LOD1 mesh names; without LOD0 it would cull the hull.
            foreach (var lodGroup in BalancePrefabBindings.Components(model).OfType<LODGroup>().ToArray()) Object.DestroyImmediate(lodGroup);
            var hull = BalancePrefabBindings.Components(model).OfType<MeshRenderer>().Single();
            hull.enabled = true;
            hull.shadowCastingMode = ShadowCastingMode.Off;
            var source = hull.bounds;
            float scale = BASE_LENGTH / source.size.z;
            model.transform.localScale *= scale;
            model.transform.localPosition = -source.center * scale;
            var points = BalancePrefabBindings.Components(model).OfType<Transform>()
                .Where(t => t.name.StartsWith("Muzzle") || t.name.StartsWith("p_")).Select(t => t.name + t.position.ToString("F3")).ToArray();
            PrefabUtility.SaveAsPrefabAsset(root, PREFAB);
            AssetDatabase.SaveAssets();
            return new { source = source.ToString("F3"), scale, final = hull.bounds.ToString("F3"), hull = hull.name,
                material = hull.sharedMaterial.name, triangles = BalancePrefabBindings.Components(model).OfType<MeshFilter>().Single().sharedMesh.triangles.Length / 3, points };
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }
}
