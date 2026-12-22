using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Stages the converted IPV-1 art, sets import settings, creates the material and the visual prefab.</summary>
public static class BuildIPV1Art
{
    const string WORK = "Temp/BlenderConversion/IPV1/";
    const string MODEL = "Assets/Art/Models/PirateShips/IPV1/IPV1.fbx";
    const string ALBEDO = "Assets/Art/Textures/Models/PirateShips/IPV1/IPV1_Hull_Albedo.png";
    const string MATERIAL = "Assets/Art/Materials/Models/PirateShips/IPV1/IPV1_Hull.mat";
    const string VISUAL = "Assets/Prefabs/Models/Ships/Pirate/Models/IPV1.prefab";
    // Vanilla: IPV-1 141.0 and Corellian Corvette 160.2 model units at the same Scale_Factor 0.5; the project Corvette is 15.8 long.
    const float LENGTH = 13.9f;

    public static string Main()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode required.");
        foreach (var path in new[] { MODEL, ALBEDO, MATERIAL, VISUAL }) EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
        File.Copy(WORK + "IPV1.fbx", MODEL, true);
        File.Copy(WORK + "IPV1_Hull_Albedo.png", ALBEDO, true);
        AssetDatabase.ImportAsset(MODEL); AssetDatabase.ImportAsset(ALBEDO);

        var texture = (TextureImporter)AssetImporter.GetAtPath(ALBEDO);
        texture.textureType = TextureImporterType.Default; texture.sRGBTexture = true; texture.alphaIsTransparency = false;
        texture.textureCompression = TextureImporterCompression.CompressedHQ;
        texture.SaveAndReimport();

        var material = AssetDatabase.LoadAssetAtPath<Material>(MATERIAL);
        if (material == null)
        {
            material = new Material(Shader.Find("EmpireAtWar/Ship Lit"));
            AssetDatabase.CreateAsset(material, MATERIAL);
        }
        material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(ALBEDO));
        material.SetColor("_BaseColor", Color.white);
        material.SetFloat("_Metallic", .1f); material.SetFloat("_Smoothness", .3f);
        // Grey albedo (mean saturation 0.06), source alpha is the gloss map: there is no paint to recolor.
        material.SetFloat("_TeamMaskStrength", 0); material.SetFloat("_TeamLiveryStrength", 0);
        EditorUtility.SetDirty(material);

        var model = (ModelImporter)AssetImporter.GetAtPath(MODEL);
        model.globalScale = .02f; model.preserveHierarchy = true; model.importAnimation = false; model.animationType = ModelImporterAnimationType.None;
        model.isReadable = true; model.meshCompression = ModelImporterMeshCompression.Off;
        model.importNormals = ModelImporterNormals.Import;
        foreach (var mesh in new[] { "Hull", "Shadow", "Collision", "Shield", "EnginesCollision" })
            model.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "IPV1_" + mesh), material);
        model.SaveAndReimport();

        var scene = EditorSceneManager.NewPreviewScene();
        var root = new GameObject("IPV1");
        SceneManager.MoveGameObjectToScene(root, scene);
        try
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(MODEL), root.transform);
            instance.name = "IPV1Model";
            foreach (var renderer in instance.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name != "Hull"))
                renderer.enabled = false;
            var hull = instance.GetComponentsInChildren<MeshRenderer>(true).Single(r => r.enabled);
            var bounds = BoundsOf(root.transform, hull);
            float scale = LENGTH / bounds.size.z;
            instance.transform.localScale *= scale;
            instance.transform.localPosition = -bounds.center * scale;
            bounds = BoundsOf(root.transform, hull);
            PrefabUtility.SaveAsPrefabAsset(root, VISUAL);
            AssetDatabase.SaveAssets();
            var bones = instance.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Bone_"))
                .ToDictionary(t => t.name, t => root.transform.InverseTransformPoint(t.position));
            var report = JObject.Parse(File.ReadAllText(WORK + "Report.json"));
            float perUnit = LENGTH / ((float)report["meshes"]["Hull"]["max"][1] - (float)report["meshes"]["Hull"]["min"][1]);
            // Blender (x, y, z) with the bow at -Y -> Unity (-x, z, -y).
            float boneError = bones.Max(b => {
                var s = report["bones"][b.Key]; var o = report["bones"]["Bone_00_Root"];
                return (b.Value - bones["Bone_00_Root"] - new Vector3(-((float)s[0] - (float)o[0]), (float)s[2] - (float)o[2], -((float)s[1] - (float)o[1])) * perUnit).magnitude; });
            var filter = hull.GetComponent<MeshFilter>().sharedMesh;
            return $"triangles {filter.triangles.Length / 3}, vertices {filter.vertexCount}, size {bounds.size.ToString("F3")}, center {bounds.center.ToString("F4")}, scale x{scale:F4}, bone error {boneError:F6}\n" +
                string.Join("\n", bones.Select(b => b.Key + " " + b.Value.ToString("F3")));
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    static Bounds BoundsOf(Transform root, MeshRenderer renderer)
    {
        var points = renderer.GetComponent<MeshFilter>().sharedMesh.vertices.Select(v => root.InverseTransformPoint(renderer.transform.TransformPoint(v))).ToArray();
        var bounds = new Bounds(points[0], Vector3.zero);
        foreach (var point in points) bounds.Encapsulate(point);
        return bounds;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
