using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using EmpireAtWar.Battle.Map;

public static class BuildNebula
{
    private const string CLOUD_PREFAB = "Assets/Prefabs/Vfx/Nebula/SkirmishVolumetricNebulaClouds.prefab";
    private const string MATERIAL_FOLDER = "Assets/Art/Materials/Vfx/Nebula/";
    private const string TEXTURE_FOLDER = "Assets/Art/Textures/Vfx/Nebula/";
    private const string BAKE_SHADER_PATH = "Assets/Art/Shaders/Vfx/NebulaFilamentBake.compute";
    private const int WIDTH = 512;
    private const int HEIGHT = 320;
    private const int DEPTH = 48;
    private const int ORIGINAL_VARIANT_COUNT = 6;
    private const string IMAGE_FIELD_PROPERTY = "_ImageField";
    private const string PICTURE_FOLDER = "Assets/Art/Textures/Vfx/Nebula/Pictures/";
    private const string PICTURE_PROPERTY = "_Picture";
    private const int PICTURE_MAX_SIZE = 2048;
    private const int REFERENCE_WIDTH = 384;
    private const int REFERENCE_HEIGHT = 272;
    private const int REFERENCE_DEPTH = 24;

    public static void Run()
    {
        string[] names = { "AzureRift", "VioletPillars", "EmberWings", "JadeHalo", "RoseHourglass", "FrostStreams" };
        var cool = new[] { new Color(0.30f,0.65f,0.88f), new Color(0.45f,0.40f,0.85f), new Color(0.62f,0.48f,0.92f),
            new Color(0.22f,0.78f,0.66f), new Color(0.85f,0.38f,0.62f), new Color(0.60f,0.75f,0.95f) };
        var warm = new[] { new Color(0.72f,0.40f,0.12f), new Color(0.80f,0.23f,0.28f), new Color(1f,0.50f,0.15f),
            new Color(0.95f,0.68f,0.22f), new Color(0.95f,0.75f,0.35f), new Color(0.75f,0.30f,0.60f) };
        var referenceMaterials = BakeReferenceMaterials();
        var materials = new Material[names.Length + referenceMaterials.Length];
        var bake = AssetDatabase.LoadAssetAtPath<ComputeShader>(BAKE_SHADER_PATH);
        var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Art/Shaders/Vfx/NebulaFilamentVolume.shader");
        for (int i = 0; i < names.Length; i++)
            materials[i] = BakeMaterial(bake, shader, i, names[i], cool[i], warm[i], 7f, 14f, WIDTH, HEIGHT, DEPTH);
        Array.Copy(referenceMaterials, 0, materials, names.Length, referenceMaterials.Length);
        BuildVolume(materials);
        BuildStars();
        AssetDatabase.SaveAssets();
        Debug.Log($"Built {materials.Length} match nebula volumes and star field.");
    }

    public static void BuildReferenceVariants()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CLOUD_PREFAB);
        using var serialized = new SerializedObject(prefab.GetComponent<MatchNebula>());
        var variants = serialized.FindProperty("variants");
        if (variants.arraySize < ORIGINAL_VARIANT_COUNT)
            throw new InvalidOperationException("The six original nebula variants must be present before baking the new variants.");

        var references = BakeReferenceMaterials();
        var materials = new Material[ORIGINAL_VARIANT_COUNT + references.Length];
        for (int i = 0; i < ORIGINAL_VARIANT_COUNT; i++)
            materials[i] = (Material)variants.GetArrayElementAtIndex(i).objectReferenceValue;
        Array.Copy(references, 0, materials, ORIGINAL_VARIANT_COUNT, references.Length);
        BuildVolume(materials);
    }

    private static Material[] BakeReferenceMaterials()
    {
        // Colour and silhouette come from the prepared pictures (prepare_references.py).
        var looks = new (string Name, float Emission, float Extinction)[]
        {
            ("VioletConfluence", 4.5f, 4f),
            ("GildedButterfly", 4.5f, 4f),
            ("AmethystCradle", 4.5f, 4f),
            ("GildedCaverns", 4.5f, 4f),
            ("BacklitVeil", 4.5f, 4f),
            ("EmeraldDawn", 4.5f, 4f),
            ("JadeAbyss", 4.5f, 4f),
            ("CrimsonTides", 4.5f, 4f),
            ("VerdigrisCrown", 4.5f, 4f),
            ("RubyMaelstrom", 4.5f, 4f),
        };
        AssetDatabase.ImportAsset(BAKE_SHADER_PATH, ImportAssetOptions.ForceSynchronousImport);
        var bake = AssetDatabase.LoadAssetAtPath<ComputeShader>(BAKE_SHADER_PATH);
        var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Art/Shaders/Vfx/NebulaFilamentVolume.shader");
        var materials = new Material[looks.Length];
        for (int i = 0; i < looks.Length; i++)
        {
            var look = looks[i];
            var picture = ImportPicture(PICTURE_FOLDER + look.Name + ".png");
            var texture = Bake(bake, ORIGINAL_VARIANT_COUNT + i, look.Name, REFERENCE_WIDTH, REFERENCE_HEIGHT, REFERENCE_DEPTH, picture);
            materials[i] = SaveMaterial(shader, texture, look.Name, Color.white, Color.white, look.Emission, look.Extinction, picture);
        }

        return materials;
    }

    // Shaders read the stored sRGB values and apply their own curve, so the import stays linear.
    private static Texture2D ImportPicture(string path)
    {
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Default;
        importer.sRGBTexture = false;
        importer.alphaSource = TextureImporterAlphaSource.FromInput;
        importer.alphaIsTransparency = false;
        importer.mipmapEnabled = true;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Trilinear;
        importer.maxTextureSize = PICTURE_MAX_SIZE;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    private static Material BakeMaterial(ComputeShader bake, Shader shader, int variant, string name, Color cool,
        Color warm, float emission, float extinction, int width, int height, int depth)
    {
        var texture = Bake(bake, variant, name, width, height, depth, null);
        return SaveMaterial(shader, texture, name, cool, warm, emission, extinction, null);
    }

    private static Material SaveMaterial(Shader shader, Texture3D texture, string name, Color cool, Color warm,
        float emission, float extinction, Texture2D picture)
    {
        string path = MATERIAL_FOLDER + name + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }

        material.SetTexture("_CloudField", texture);
        material.SetTexture("_DetailTex", AssetDatabase.LoadAssetAtPath<Texture3D>("Assets/Art/Textures/Particles/NebulaVolumeNoise3D.asset"));
        material.SetColor("_CoolColor", cool);
        material.SetColor("_WarmColor", warm);
        material.SetFloat(IMAGE_FIELD_PROPERTY, picture != null ? 1 : 0);
        material.SetTexture(PICTURE_PROPERTY, picture);
        material.SetColor("_DustColor", new Color(0.004f, 0.005f, 0.009f));
        material.SetFloat("_Emission", emission);
        material.SetFloat("_Extinction", extinction);
        material.SetFloat("_Samples", 128);
        material.SetFloat("_Flow", 0.002f);
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssetIfDirty(texture);
        AssetDatabase.SaveAssetIfDirty(material);
        return material;
    }

    private static Texture3D Bake(ComputeShader shader, int variant, string name, int width, int height, int depth, Texture2D picture)
    {
        int count = width * height * depth;
        using var buffer = new ComputeBuffer(count, sizeof(uint));
        shader.SetInts("_Resolution", width, height, depth);
        shader.SetInt("_Variant", variant);
        int kernel = shader.FindKernel(picture == null ? "Bake" : "BakeImage");
        if (picture != null) shader.SetTexture(kernel, "_Reference", picture);
        shader.SetBuffer(kernel, "_Voxels", buffer);
        shader.Dispatch(kernel, width / 4, height / 4, depth / 4);
        var pixels = new uint[count];
        buffer.GetData(pixels);
        var generated = new Texture3D(width, height, depth, TextureFormat.RGBA32, false)
        {
            name = name + "Field", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
        };
        generated.SetPixelData(pixels,0);
        generated.Apply(false,true);
        string path = TEXTURE_FOLDER + name + "Field.asset";
        var existing = AssetDatabase.LoadAssetAtPath<Texture3D>(path);
        if (existing == null) AssetDatabase.CreateAsset(generated,path);
        else
        {
            EditorUtility.CopySerialized(generated,existing);
            UnityEngine.Object.DestroyImmediate(generated);
            generated = existing;
            EditorUtility.SetDirty(generated);
        }
        return generated;
    }

    private static void BuildVolume(Material[] materials)
    {
        var root = PrefabUtility.LoadPrefabContents(CLOUD_PREFAB);
        try
        {
            var existing = root.GetComponent<MatchNebula>();
            if (existing != null)
            {
                SetVariants(existing, materials);
                PrefabUtility.SaveAsPrefabAsset(root, CLOUD_PREFAB);
                return;
            }

            foreach (var component in root.GetComponents<Component>())
                if (!(component is Transform)) UnityEngine.Object.DestroyImmediate(component);
            while (root.transform.childCount > 0)
                UnityEngine.Object.DestroyImmediate(root.transform.GetChild(0).gameObject);
            root.layer = 11;
            var volume = new GameObject("Nebula Volume");
            volume.layer = 11;
            volume.transform.SetParent(root.transform,false);
            volume.transform.localPosition = new Vector3(0,-69000,48000);
            volume.transform.localRotation = Quaternion.Euler(55,0,0);
            volume.transform.localScale = new Vector3(85000,60000,22000);
            var mesh = volume.AddComponent<MeshFilter>();
            mesh.sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var renderer = volume.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = materials[0];
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            var selector = root.AddComponent<MatchNebula>();
            using (var serialized = new SerializedObject(selector))
            {
                serialized.FindProperty("volumeRenderer").objectReferenceValue = renderer;
                serialized.FindProperty("impostorShader").objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<Shader>("Assets/Art/Shaders/Vfx/NebulaImpostor.shader");
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            SetVariants(selector, materials);
            PrefabUtility.SaveAsPrefabAsset(root, CLOUD_PREFAB);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void SetVariants(MatchNebula selector, Material[] materials)
    {
        using var serialized = new SerializedObject(selector);
        var variants = serialized.FindProperty("variants");
        variants.arraySize = materials.Length;
        for (int i = 0; i < materials.Length; i++)
            variants.GetArrayElementAtIndex(i).objectReferenceValue = materials[i];
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void BuildStars()
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(MATERIAL_FOLDER + "StarMaterial.mat");
        material.shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Art/Shaders/Vfx/NebulaStars.shader");
        material.renderQueue = 2550;
        EditorUtility.SetDirty(material);
        // Baked full-sky star mesh; replaces the old particle slab below the map.
        EmpireAtWar.Editor.Rendering.StarSphereMeshBuilder.Rebuild();
    }
}
