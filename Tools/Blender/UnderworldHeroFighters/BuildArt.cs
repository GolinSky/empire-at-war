using System;
using System.IO;
using System.Linq;
using EmpireAtWar.Editor.Balance;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Imports the staged FBX, textures and icon of both Underworld hero fighters and builds their geometry-only prefabs.
// unity command script run --file Tools/Blender/UnderworldHeroFighters/BuildArt.cs --entry HeroFighterArt.Apply --json
public static class HeroFighterArt
{
    // Fighter sizes follow lore length against the ARC-170 (12.71 m = 4.02 units).
    private const float UNITS_PER_METER = 4.02f / 12.71f;
    // IG-2000 (Aggressor assault fighter): 20 m.
    private const float IG2000_LENGTH = 20f * UNITS_PER_METER;
    // Hound's Tooth (YV-666): 53.9 m = 17 units, longer than the Crusader corvette (15.75). Capped just above the
    // Millennium Falcon (10.98), the largest hero craft, so it still reads as a strikecraft.
    private const float HOUNDS_TOOTH_LENGTH = 12f;

    public static object Apply() => new[] { Build("BosskHoundsTooth", HOUNDS_TOOTH_LENGTH), Build("IG88IG2000", IG2000_LENGTH) };

    private static object Build(string stem, float targetLength)
    {
        string staging = "Temp/SquadronImport/" + stem + "/Output/";
        string modelDirectory = "Assets/Art/Models/UnderworldShips/" + stem + "/";
        string materialDirectory = "Assets/Art/Materials/Models/UnderworldShips/" + stem + "/";
        string textureDirectory = "Assets/Art/Textures/Models/UnderworldShips/" + stem + "/";
        string icon = "Assets/Art/Textures/Ui/Icons/SquadronIcon/Underworld/" + stem + "Icon.png";
        string prefab = "Assets/Prefabs/Models/Squadrons/" + stem + ".prefab";

        var manifest = JArray.Parse(File.ReadAllText(staging + "UnityMaterials.json"));
        JToken[] shown = manifest.Where(row => !(bool)row["hidden"]).ToArray();
        Directory.CreateDirectory(modelDirectory);
        Directory.CreateDirectory(materialDirectory);
        Directory.CreateDirectory(textureDirectory);
        File.Copy(staging + stem + ".fbx", modelDirectory + stem + ".fbx", true);
        File.Copy(staging + stem + "Icon.png", icon, true);
        // Only the hull textures: the muzzle flash planes are dropped, so their texture stays in staging.
        foreach (string texture in shown.SelectMany(row => ((JObject)row["textures"]).Properties().Select(p => (string)p.Value)).Distinct())
            File.Copy(staging + "Textures/" + Path.GetFileName(texture), texture, true);
        AssetDatabase.Refresh();

        var importer = (ModelImporter)AssetImporter.GetAtPath(modelDirectory + stem + ".fbx");
        importer.globalScale = 1f;
        importer.useFileScale = false;
        importer.importAnimation = false;
        importer.importCameras = false;
        importer.importLights = false;
        importer.importNormals = ModelImporterNormals.Import;
        foreach (var group in shown.GroupBy(row => (string)row["signature"]))
        {
            JToken row = group.First();
            string path = materialDirectory + stem + "_Hull.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("EmpireAtWar/Ship Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            foreach (JProperty texture in ((JObject)row["textures"]).Properties())
            {
                bool normal = texture.Name == "normal";
                var textureImporter = (TextureImporter)AssetImporter.GetAtPath((string)texture.Value);
                textureImporter.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                textureImporter.sRGBTexture = !normal;
                textureImporter.flipGreenChannel = normal;
                // The albedo alpha is the source paint mask, not opacity.
                textureImporter.alphaIsTransparency = false;
                textureImporter.SaveAndReimport();
                material.SetTexture(normal ? "_BumpMap" : "_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>((string)texture.Value));
            }
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Metallic", 0.15f);
            material.SetFloat("_Smoothness", 0.35f);
            EditorUtility.SetDirty(material);
            foreach (JToken member in group)
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), (string)member["material"]), material);
        }
        importer.SaveAndReimport();
        var iconImporter = (TextureImporter)AssetImporter.GetAtPath(icon);
        iconImporter.textureType = TextureImporterType.Sprite;
        iconImporter.spriteImportMode = SpriteImportMode.Single;
        iconImporter.alphaIsTransparency = true;
        iconImporter.mipmapEnabled = false;
        iconImporter.SaveAndReimport();

        var scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
        var root = new GameObject(stem);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
        try
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(modelDirectory + stem + ".fbx"), root.transform);
            PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            var hiddenNames = manifest.Where(row => (bool)row["hidden"]).Select(row => (string)row["mesh"]).ToHashSet();
            foreach (MeshRenderer renderer in BalancePrefabBindings.Components(model).OfType<MeshRenderer>().Where(renderer => hiddenNames.Contains(renderer.name)).ToArray())
                UnityEngine.Object.DestroyImmediate(renderer.gameObject);
            MeshRenderer[] renderers = BalancePrefabBindings.Components(model).OfType<MeshRenderer>().ToArray();
            if (renderers.Length != shown.Length) throw new InvalidOperationException(stem + ": expected " + shown.Length + " hull meshes, found " + renderers.Length);
            Vector3[] points = BalancePrefabBindings.Components(model).OfType<MeshFilter>().SelectMany(filter =>
            {
                Bounds bounds = filter.sharedMesh.bounds;
                return new[] { -1f, 1f }.SelectMany(x => new[] { -1f, 1f }.SelectMany(y => new[] { -1f, 1f }.Select(z =>
                    filter.transform.TransformPoint(bounds.center + Vector3.Scale(bounds.extents, new Vector3(x, y, z))))));
            }).ToArray();
            var visibleBounds = new Bounds(points[0], Vector3.zero);
            foreach (Vector3 point in points.Skip(1)) visibleBounds.Encapsulate(point);
            float scale = targetLength / visibleBounds.size.z;
            model.transform.localScale *= scale;
            model.transform.localPosition = -visibleBounds.center * scale;
            foreach (MeshRenderer renderer in renderers)
            {
                renderer.enabled = true;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            string[] muzzles = BalancePrefabBindings.Components(model).OfType<Transform>().Where(t => t.name.StartsWith("Muzzle"))
                .Select(t => t.name + root.transform.InverseTransformPoint(t.position).ToString("F2")).ToArray();
            PrefabUtility.SaveAsPrefabAsset(root, prefab);
            AssetDatabase.SaveAssets();
            return new { stem, targetLength, sourceBounds = visibleBounds.size.ToString("F2"), scale, size = (visibleBounds.size * scale).ToString("F2"), muzzles, prefab };
        }
        finally
        {
            UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
        }
    }
}
