using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmpireAtWar.Battle.Players;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>Renders the IPV-1 icon with ShipIconGenerator's camera angle and lights, framed on the hull itself, plus check images, from geometry-only copies.</summary>
public static class RenderIPV1
{
    const string ICON = "Assets/Art/Textures/Ui/Icons/ShipIcon/Pirate/IPV1Icon.png";
    const string PREVIEWS = "Temp/BlenderConversion/IPV1/Previews/";
    const string VISUAL = "Assets/Prefabs/Models/Ships/Pirate/Models/IPV1.prefab";
    const string VIEW = "Assets/Prefabs/Models/Ships/Pirate/View/IPV1ShipView.prefab";
    const string WRECK = "Assets/Prefabs/Models/Wrecks/IPV1WreckView.prefab";
    const string PLACEMENT = "Assets/Prefabs/Ui/Reinforcement/IPV1ReinforcementView.prefab";
    const int SIZE = 512;
    const int LAYER = 30;
    const float MARGIN = .075f;

    public static string Main()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode required.");
        Directory.CreateDirectory(PREVIEWS); EnsureFolder(Path.GetDirectoryName(ICON).Replace('\\', '/'));
        var scene = EditorSceneManager.NewPreviewScene();
        var palette = Shader.GetGlobalVectorArray("_TeamColors");
        var ambient = RenderSettings.ambientLight; var mode = RenderSettings.ambientMode;
        var target = RenderTexture.GetTemporary(SIZE, SIZE, 24, RenderTextureFormat.ARGB32);
        var texture = new Texture2D(SIZE, SIZE, TextureFormat.RGBA32, false);
        var owned = new List<Material>();
        try
        {
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.48f, .50f, .55f);
            var owner = new GameObject("Camera"); SceneManager.MoveGameObjectToScene(owner, scene);
            var camera = owner.AddComponent<Camera>();
            camera.scene = scene; camera.enabled = false; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.clear;
            camera.cullingMask = 1 << LAYER; camera.fieldOfView = 60; camera.aspect = 1; camera.nearClipPlane = .1f; camera.farClipPlane = 2000; camera.targetTexture = target;
            AddLight(scene, 1.4f, new Color(1, .98f, .94f), Quaternion.Euler(45, 35, 0));
            AddLight(scene, .7f, new Color(.75f, .85f, 1), Quaternion.Euler(-15, -135, 0));
            var ship = Geometry(VISUAL, scene);
            void Shot(GameObject subject, Quaternion rotation, string path)
            {
                Frame(camera, subject, rotation); camera.Render(); RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, SIZE, SIZE), 0, 0); texture.Apply(); File.WriteAllBytes(path, texture.EncodeToPNG());
            }
            var iconView = Quaternion.Euler(40.76f, 125, 0);
            Shot(ship, iconView, ICON);
            Shot(ship, Quaternion.Euler(25, 35, 0), PREVIEWS + "Stern.png");
            Shot(ship, Quaternion.Euler(89.9f, 0, 0), PREVIEWS + "Top.png");
            Shot(ship, Quaternion.Euler(-35, 125, 0), PREVIEWS + "Below.png");
            var colors = AssetDatabase.LoadAssetAtPath<TeamColorPalette>("Assets/Settings/Data/Models/Players/TeamColorPalette.asset").CreateLinearColors();
            Shader.SetGlobalVectorArray("_TeamColors", colors);
            for (int i = 0; i < colors.Length; i++)
            {
                foreach (var renderer in ship.GetComponentsInChildren<MeshRenderer>()) renderer.SetShaderUserValue((uint)(i + 1));
                Shot(ship, iconView, PREVIEWS + "Team" + i + ".png");
            }
            ship.SetActive(false);
            var view = Geometry(VIEW, scene); Shot(view, iconView, PREVIEWS + "View.png"); view.SetActive(false);
            var placement = Geometry(PLACEMENT, scene); Shot(placement, iconView, PREVIEWS + "Placement.png"); placement.SetActive(false);
            var wreck = Geometry(WRECK, scene);
            foreach (var renderer in wreck.GetComponentsInChildren<MeshRenderer>())
                renderer.sharedMaterials = renderer.sharedMaterials.Select(source => {
                    var material = new Material(source); owned.Add(material);
                    material.SetVector("_WreckAxis", Vector3.forward); material.SetVector("_WreckCenter", Vector3.zero);
                    material.SetVector("_WreckCuts", new Vector4(-1.7f, 1.7f, 1000000, 1000000)); material.SetVector("_WreckAxisRange", new Vector4(-7, 7, 0, 0));
                    material.SetFloat("_WreckStartTime", 0); material.SetFloat("_WreckLifetime", 1000000000); material.SetFloat("_WreckGlowDuration", 1000000000);
                    foreach (var speed in new[] { "_WreckSeparationSpeed", "_WreckTiltSpeed", "_WreckSinkSpeed" }) material.SetFloat(speed, 0);
                    return material; }).ToArray();
            Shot(wreck, iconView, PREVIEWS + "Wreck.png");
            camera.targetTexture = null;
        }
        finally
        {
            RenderTexture.active = null; EditorSceneManager.ClosePreviewScene(scene); RenderTexture.ReleaseTemporary(target);
            UnityEngine.Object.DestroyImmediate(texture); foreach (var material in owned) UnityEngine.Object.DestroyImmediate(material);
            RenderSettings.ambientMode = mode; RenderSettings.ambientLight = ambient;
            Shader.SetGlobalVectorArray("_TeamColors", palette != null && palette.Length > 0 ? palette : new Vector4[8]);
        }
        AssetDatabase.ImportAsset(ICON);
        var importer = (TextureImporter)AssetImporter.GetAtPath(ICON);
        importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true; importer.mipmapEnabled = false; importer.filterMode = FilterMode.Bilinear;
        importer.SaveAndReimport();
        return "Icon " + AssetDatabase.LoadAssetAtPath<Sprite>(ICON).rect.size;
    }

    // Geometry only: gameplay, spawn and wreck lifecycle code must not run in a preview.
    static GameObject Geometry(string path, Scene scene)
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        var root = new GameObject(source.name); SceneManager.MoveGameObjectToScene(root, scene);
        foreach (var renderer in source.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled))
        {
            var part = new GameObject(renderer.name) { layer = LAYER }; part.transform.SetParent(root.transform, false);
            part.transform.SetPositionAndRotation(renderer.transform.position, renderer.transform.rotation); part.transform.localScale = renderer.transform.lossyScale;
            part.AddComponent<MeshFilter>().sharedMesh = renderer.GetComponent<MeshFilter>().sharedMesh;
            part.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
        }
        return root;
    }

    static void Frame(Camera camera, GameObject subject, Quaternion rotation)
    {
        var points = subject.GetComponentsInChildren<MeshFilter>().SelectMany(f => f.sharedMesh.vertices.Select(v => f.transform.TransformPoint(v))).ToArray();
        var bounds = new Bounds(points[0], Vector3.zero); foreach (var point in points) bounds.Encapsulate(point);
        camera.transform.rotation = rotation;
        float low = .1f, high = 1000;
        for (int i = 0; i < 30; i++)
        {
            float middle = (low + high) / 2; camera.transform.position = bounds.center - rotation * Vector3.forward * middle;
            bool fits = points.All(c => { var p = camera.WorldToViewportPoint(c); return p.z > .1f && Mathf.Min(p.x, p.y) >= MARGIN && Mathf.Max(p.x, p.y) <= 1 - MARGIN; });
            if (fits) high = middle; else low = middle;
        }
        camera.transform.position = bounds.center - rotation * Vector3.forward * high;
    }

    static void AddLight(Scene scene, float intensity, Color color, Quaternion rotation)
    {
        var owner = new GameObject("Light"); SceneManager.MoveGameObjectToScene(owner, scene);
        var light = owner.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = intensity; light.color = color; light.cullingMask = 1 << LAYER;
        owner.transform.rotation = rotation;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent); AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
