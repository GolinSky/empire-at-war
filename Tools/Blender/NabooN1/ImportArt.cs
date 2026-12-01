using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>Imports N-1 art: texture/FBX importer settings, hull + helper materials, FBX remap.
/// Run: unity command script run --file Tools/Blender/NabooN1/ImportArt.cs --entry NabooN1ImportArt.Main</summary>
public static class NabooN1ImportArt
{
    private const string FBX = "Assets/Art/Models/RepublicShips/NabooN1/NabooN1.fbx";
    private const string ALBEDO = "Assets/Art/Textures/Models/RepublicShips/NabooN1/NabooN1_Hull_Albedo.png";
    private const string MATERIALS = "Assets/Art/Materials/Models/RepublicShips/NabooN1/";

    public static string Main()
    {
        AssetDatabase.ImportAsset(ALBEDO, ImportAssetOptions.ForceSynchronousImport);
        var texture = (TextureImporter)AssetImporter.GetAtPath(ALBEDO);
        // Matches ARC170_Hull_Albedo: squadrons render tiny on screen.
        texture.textureType = TextureImporterType.Default;
        texture.sRGBTexture = true;
        texture.alphaSource = TextureImporterAlphaSource.FromInput;
        texture.maxTextureSize = 256;
        texture.textureCompression = TextureImporterCompression.CompressedLQ;
        texture.mipmapEnabled = true;
        texture.SaveAndReimport();

        // Same squadron hull shader as ARC170_Hull / V19Torrent_Hull (URP Unlit).
        var hull = CopyMaterial("Assets/Art/Materials/Models/RepublicShips/ARC170/ARC170_Hull.mat", "NabooN1_Hull");
        hull.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(ALBEDO));
        hull.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(ALBEDO));
        EditorUtility.SetDirty(hull);
        var collision = CopyMaterial("Assets/Art/Materials/Models/RepublicShips/ARC170/ARC170_Collision.mat", "NabooN1_Collision");

        AssetDatabase.ImportAsset(FBX, ImportAssetOptions.ForceSynchronousImport);
        var model = (ModelImporter)AssetImporter.GetAtPath(FBX);
        model.globalScale = 0.02f;
        model.useFileScale = true;
        model.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        model.importAnimation = false;
        model.animationType = ModelImporterAnimationType.None;
        model.isReadable = false;
        model.importNormals = ModelImporterNormals.Import;
        model.meshCompression = ModelImporterMeshCompression.High;
        model.SaveAndReimport();

        var report = new StringBuilder();
        var sources = AssetDatabase.LoadAllAssetRepresentationsAtPath(FBX).OfType<Material>().ToArray();
        foreach (var source in AssetDatabase.LoadAllAssetsAtPath(FBX).OfType<Renderer>())
        {
            foreach (var material in source.sharedMaterials)
            {
                var target = source.name == "collision" ? collision : hull;
                model.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), material.name), target);
                report.AppendLine($"remap {source.name}: {material.name} -> {target.name}");
            }
        }
        model.SaveAndReimport();
        AssetDatabase.SaveAssets();

        var root = AssetDatabase.LoadAssetAtPath<GameObject>(FBX);
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
        {
            var r = t.GetComponent<Renderer>();
            report.AppendLine($"{t.name} p={t.localPosition:F4} r={t.localEulerAngles:F2} s={t.localScale:F4}"
                + (r != null ? $" mats={string.Join("|", r.sharedMaterials.Select(m => m.name))} b={r.bounds.size:F4} c={r.bounds.center:F4}" : ""));
        }
        return report.ToString();
    }

    private static Material CopyMaterial(string source, string name)
    {
        string path = MATERIALS + name + ".mat";
        if (AssetDatabase.LoadAssetAtPath<Material>(path) == null)
        {
            AssetDatabase.CopyAsset(source, path);
        }

        return AssetDatabase.LoadAssetAtPath<Material>(path);
    }
}
