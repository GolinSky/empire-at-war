using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using EmpireAtWar.Editor.Rendering;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Bakes the AO map of one ship hull without ShipAoUv2LayoutBuilder.Build, which unwraps the Rebel station and Endurance
/// mesh assets again and breaks their maps (vault AssetPipeline/Guides/SHIP_AO_BAKE).
/// Entry: ShipAoBake.Run, argument = path of the hull material. Creates the AO texture beside the hull textures, adds only
/// this ship's meshes to the UV2 layout (existing entries stay as they are), imports the listed models and bakes. Can run again.
/// </summary>
public static class ShipAoBake
{
    private const string MATERIALS = "Assets/Art/Materials/Models/";
    private const string TEXTURES = "Assets/Art/Textures/Models/";
    private const string WRECKS = "Assets/Art/Materials/Wrecks";
    private const float STRENGTH = 0.65f;
    private const int MAX_SIZE = 256;

    public static string Run(string materialPath)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Requires Edit Mode.");
        var hull = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        string aoPath = materialPath.Replace(MATERIALS, TEXTURES).Replace(".mat", "_AO.png");
        // Wrecks reuse the live meshes, so they sample the same map on UV2.
        Material[] materials = AssetDatabase.FindAssets(hull.name + "_Wreck t:Material", new[] { WRECKS })
            .Select(guid => AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid)))
            .Where(material => material.name == hull.name + "_Wreck").Prepend(hull).ToArray();
        if (materials.Length != 2) throw new InvalidOperationException($"Expected one wreck material for {hull.name}, found {materials.Length - 1}.");

        CreateTexture(aoPath);
        var map = AssetDatabase.LoadAssetAtPath<Texture2D>(aoPath);
        foreach (Material material in materials)
        {
            material.SetTexture(ShipAoScope.OCCLUSION_MAP_ID, map);
            material.SetFloat(ShipAoScope.OCCLUSION_UV_ID, 1f);
            material.SetFloat("_OcclusionStrength", STRENGTH);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
        }

        string layout = AddLayout(hull);
        string baked = ShipAoBaker.Bake(hull.name);
        return $"{hull.name}: {layout}; {baked} -> {aoPath}";
    }

    private static void CreateTexture(string path)
    {
        if (!File.Exists(path))
        {
            var placeholder = new Texture2D(4, 4);
            File.WriteAllBytes(path, placeholder.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(placeholder);
            AssetDatabase.ImportAsset(path);
        }
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Default;
        importer.sRGBTexture = false;
        importer.alphaSource = TextureImporterAlphaSource.None;
        importer.filterMode = FilterMode.Trilinear;
        importer.maxTextureSize = MAX_SIZE;
        importer.SaveAndReimport();
    }

    /// <summary>The stock packing, for the meshes this material draws; refuses to touch a mesh that is already listed for another unit.</summary>
    private static string AddLayout(Material hull)
    {
        List<ShipAoScope.Instance> instances = ShipAoScope.Find().Instances.Where(instance => instance.Material == hull).ToList();
        string[] models = instances.Select(instance => AssetDatabase.GetAssetPath(instance.Mesh)).Distinct().ToArray();
        if (models.Length != 1 || !(AssetImporter.GetAtPath(models[0]) is ModelImporter))
            throw new InvalidOperationException($"{hull.name} must be drawn by one model: {string.Join(", ", models)}");

        Dictionary<Mesh, float> areas = instances.GroupBy(instance => instance.Mesh)
            .ToDictionary(meshes => meshes.Key, meshes => (float)Stock("WorldArea", meshes.First()));
        ShipAoUv2Layout layout = ShipAoUv2Layout.Load();
        string before = JsonUtility.ToJson(layout, true);
        if (before != File.ReadAllText(ShipAoUv2Layout.PATH).Replace("\r\n", "\n").TrimEnd('\n'))
            throw new InvalidOperationException("Saving the UV2 layout would reformat existing entries.");
        ShipAoUv2Layout.Model old = layout.Find(models[0]);
        int index = old == null ? layout.models.Count : layout.models.IndexOf(old);
        layout.models.Remove(old);
        foreach (object packed in (IEnumerable)Stock("Pack", areas))
        {
            var (mesh, rect) = ((Mesh, Rect))packed;
            Stock("AddPlacement", layout, mesh, rect);
        }
        // Keep an existing entry at its place, so a second run leaves the file unchanged.
        ShipAoUv2Layout.Model added = layout.Find(models[0]);
        layout.models.Remove(added);
        layout.models.Insert(index, added);
        if (JsonUtility.ToJson(layout, true) == before) return $"layout unchanged ({added.meshes.Count} meshes)";
        layout.Save();
        AssetDatabase.ImportAsset(ShipAoUv2Layout.PATH, ImportAssetOptions.ForceUpdate);
        return $"layout + {string.Join(", ", added.meshes.Select(mesh => mesh.mesh))}, {ImportListedModels()} models imported";
    }

    /// <summary>
    /// Every listed model depends on the layout file. Once it changes, Unity may reuse a cached import from before the model
    /// was listed, which has no UV2, so all of them are imported again (same UV2 as before). Mesh assets are left alone.
    /// </summary>
    public static int ImportListedModels()
    {
        string[] paths = ShipAoUv2Layout.Load().models.Select(model => model.path)
            .Where(path => AssetImporter.GetAtPath(path) is ModelImporter).ToArray();
        AssetDatabase.StartAssetEditing();
        try
        {
            foreach (string path in paths) AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
        }
        return paths.Length;
    }

    private static object Stock(string method, params object[] arguments) =>
        typeof(ShipAoUv2LayoutBuilder).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, arguments);
}
