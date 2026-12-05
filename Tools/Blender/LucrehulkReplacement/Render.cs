using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>
/// Review renders of the replaced Lucrehulk in an isolated preview scene, into Temp/LucrehulkImport/Previews.
/// Stage "visual": geometry prefab only. Stage "all": also the gameplay view with hardpoint markers, placement,
/// wreck, two team palettes and the 512px ship icon (Assets/Art/Textures/Ui/Icons/ShipIcon/Separatist/LucrehulkIcon.png).
/// Run: unity command script run --file Tools/Blender/LucrehulkReplacement/Render.cs --entry RenderLucrehulk.Main --args '["visual"]'
/// </summary>
public static class RenderLucrehulk
{
    private const string VISUAL = "Assets/Prefabs/Models/Ships/Separatist/Models/Lucrehulk.prefab";
    private const string VIEW = "Assets/Prefabs/Models/Ships/Separatist/View/LucrehulkShipView.prefab";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/LucrehulkReinforcementView.prefab";
    private const string WRECK = "Assets/Prefabs/Models/Wrecks/LucrehulkWreckView.prefab";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/ShipIcon/Separatist/LucrehulkIcon.png";
    private const string PREVIEWS = "Temp/LucrehulkImport/Previews/";
    private const int LAYER = 30;
    private const int SIZE = 1024;

    public static string Main(string stage)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Lucrehulk rendering requires Edit Mode.");
        var scene = EditorSceneManager.NewPreviewScene();
        Vector4[] previousPalette = Shader.GetGlobalVectorArray("_TeamColors");
        Color previousAmbient = RenderSettings.ambientLight;
        AmbientMode previousMode = RenderSettings.ambientMode;
        RenderTexture oldActive = RenderTexture.active;
        var cameraObject = new GameObject("LucrehulkPreviewCamera");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(cameraObject, scene);
        var camera = cameraObject.AddComponent<Camera>();
        camera.scene = scene; camera.enabled = false;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(0.08f, 0.1f, 0.14f, 1f);
        camera.cullingMask = 1 << LAYER; camera.orthographic = true; camera.orthographicSize = 190f;
        camera.nearClipPlane = 0.1f; camera.farClipPlane = 3000f;
        AddLight(scene, Quaternion.Euler(35, 30, 0), 1.6f);
        AddLight(scene, Quaternion.Euler(-20, -130, 0), 0.7f);
        var target = RenderTexture.GetTemporary(SIZE, SIZE, 24, RenderTextureFormat.ARGB32);
        camera.targetTexture = target;
        var texture = new Texture2D(SIZE, SIZE, TextureFormat.RGBA32, false);
        var temporary = new List<Material>();
        var written = new List<string>();
        try
        {
            Directory.CreateDirectory(PREVIEWS);
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.4f, 0.42f, 0.47f);
            GameObject visual = Spawn(VISUAL, scene);
            Orbit(camera, new Vector3(300, 330, 390)); written.Add(Render(camera, target, texture, "Visual_Perspective"));
            Look(camera, Vector3.up, Vector3.forward); written.Add(Render(camera, target, texture, "Visual_Top"));
            Look(camera, Vector3.down, Vector3.forward); written.Add(Render(camera, target, texture, "Visual_Bottom"));
            Look(camera, Vector3.right, Vector3.up); written.Add(Render(camera, target, texture, "Visual_Side"));
            Look(camera, Vector3.back, Vector3.up); written.Add(Render(camera, target, texture, "Visual_Stern"));
            Look(camera, Vector3.forward, Vector3.up); written.Add(Render(camera, target, texture, "Visual_Bow"));
            float size = camera.orthographicSize;
            foreach (string bone in new[] { "QTL_05", "QTL_21", "QTL_01", "QTL_33" })
            {
                Transform turret = visual.GetComponentsInChildren<Transform>(true).Single(t => t.name == bone + "_Turret");
                camera.orthographicSize = 14f;
                Vector3 side = turret.position.x >= 0f ? Vector3.right : Vector3.left;
                Vector3 up = turret.position.y >= 0f ? Vector3.up : Vector3.down;
                camera.transform.position = turret.position + side * 60f + up * 60f + Vector3.forward * 30f;
                camera.transform.LookAt(turret.position);
                written.Add(Render(camera, target, texture, "Close_" + bone));
            }
            camera.orthographicSize = size;
            visual.SetActive(false);
            if (stage == "all")
            {
                GameObject view = Spawn(VIEW, scene);
                var markers = new List<GameObject>();
                Material marker = new Material(Shader.Find(PARTICLES_UNLIT_COLOR)); temporary.Add(marker);
                marker.SetColor("_BaseColor", Color.magenta);
                foreach (var point in view.GetComponentsInChildren<EmpireAtWar.Battle.Health.HardPoint>(true))
                {
                    var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    Object.DestroyImmediate(sphere.GetComponent<Collider>());
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(sphere, scene);
                    sphere.layer = LAYER; sphere.transform.position = point.transform.position; sphere.transform.localScale = Vector3.one * 6f;
                    sphere.GetComponent<MeshRenderer>().sharedMaterial = marker; markers.Add(sphere);
                }
                Orbit(camera, new Vector3(300, 330, 390)); written.Add(Render(camera, target, texture, "View_Hardpoints"));
                Look(camera, Vector3.up, Vector3.forward); written.Add(Render(camera, target, texture, "View_Hardpoints_Top"));
                Look(camera, Vector3.right, Vector3.up); written.Add(Render(camera, target, texture, "View_Hardpoints_Side"));
                foreach (GameObject sphere in markers) Object.DestroyImmediate(sphere);
                Orbit(camera, new Vector3(300, 330, 390));
                Color[] colors = { new Color(.2f, .55f, 1), new Color(1, .25f, .2f), new Color(.3f, .9f, .4f), new Color(1, .75f, .2f), new Color(.7f, .35f, 1), new Color(.2f, .9f, .9f), new Color(1, .45f, .75f), new Color(.9f, .9f, .9f) };
                Shader.SetGlobalVectorArray("_TeamColors", colors.Select(c => (Vector4)c).ToArray());
                MeshRenderer[] renderers = view.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled).ToArray();
                foreach (int team in new[] { 1, 2 })
                {
                    foreach (MeshRenderer renderer in renderers) renderer.SetShaderUserValue((uint)team);
                    written.Add(Render(camera, target, texture, "View_Team" + team));
                }
                view.SetActive(false);
                GameObject placement = Spawn(PREVIEW, scene);
                written.Add(Render(camera, target, texture, "Placement"));
                placement.SetActive(false);
                GameObject wreck = Spawn(WRECK, scene);
                foreach (MeshRenderer renderer in wreck.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled))
                {
                    renderer.sharedMaterials = renderer.sharedMaterials.Select(source =>
                    {
                        var material = new Material(source); temporary.Add(material);
                        material.SetFloat("_WreckLifetime", 1000000); material.SetFloat("_WreckSeparationSpeed", 0);
                        material.SetFloat("_WreckTiltSpeed", 0); material.SetFloat("_WreckSinkSpeed", 0);
                        material.SetVector("_WreckCuts", Vector4.one * 1000000);
                        return material;
                    }).ToArray();
                    renderer.SetShaderUserValue(2);
                }
                written.Add(Render(camera, target, texture, "Wreck"));
                wreck.SetActive(false);
                RenderIcon(scene, camera, texture);
                written.Add(ICON);
            }
        }
        finally
        {
            RenderTexture.active = oldActive; camera.targetTexture = null; RenderTexture.ReleaseTemporary(target);
            Object.DestroyImmediate(texture); EditorSceneManager.ClosePreviewScene(scene);
            foreach (Material material in temporary) Object.DestroyImmediate(material);
            RenderSettings.ambientMode = previousMode; RenderSettings.ambientLight = previousAmbient;
            Shader.SetGlobalVectorArray("_TeamColors", previousPalette.Length > 0 ? previousPalette : new Vector4[8]);
        }
        return string.Join("\n", written);
    }

    private const string PARTICLES_UNLIT_COLOR = "Universal Render Pipeline/Unlit";

    // Same framing as BuildResurgent.RenderIcon: transparent 512px, perspective 35°, light (45, 140), camera (40.76, 125).
    private static void RenderIcon(UnityEngine.SceneManagement.Scene scene, Camera previewCamera, Texture2D unused)
    {
        GameObject clone = Spawn(VISUAL, scene);
        var cameraObject = new GameObject("LucrehulkIconCamera");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(cameraObject, scene);
        var camera = cameraObject.AddComponent<Camera>();
        camera.scene = scene; camera.enabled = false;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(0, 0, 0, 0);
        camera.cullingMask = 1 << LAYER; camera.fieldOfView = 35f;
        GameObject light = AddLight(scene, Quaternion.Euler(45f, 140f, 0f), 1.6f);
        previewCamera.gameObject.SetActive(false);
        var target = new RenderTexture(512, 512, 24, RenderTextureFormat.ARGB32);
        var icon = new Texture2D(512, 512, TextureFormat.RGBA32, false);
        try
        {
            foreach (Light other in Object.FindObjectsByType<Light>().Where(l => l.gameObject.scene == scene && l.gameObject != light))
                other.enabled = false;
            MeshRenderer[] renderers = clone.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled).ToArray();
            var bounds = new Bounds(renderers[0].bounds.center, Vector3.zero);
            foreach (MeshRenderer r in renderers) bounds.Encapsulate(r.bounds);
            float maxExtent = Mathf.Max(bounds.extents.x, bounds.extents.y, bounds.extents.z);
            camera.nearClipPlane = Mathf.Max(0.1f, maxExtent * 0.01f);
            camera.farClipPlane = maxExtent * 20f;
            camera.transform.rotation = Quaternion.Euler(40.76f, 125.00f, 0.00f);
            float distance = maxExtent / Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.45f;
            camera.transform.position = bounds.center - camera.transform.forward * distance;
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            icon.ReadPixels(new Rect(0, 0, 512, 512), 0, 0);
            icon.Apply();
            File.WriteAllBytes(ICON, icon.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture = null;
            Object.DestroyImmediate(target); Object.DestroyImmediate(icon);
        }
        AssetDatabase.ImportAsset(ICON, ImportAssetOptions.ForceUpdate);
    }

    private static GameObject AddLight(UnityEngine.SceneManagement.Scene scene, Quaternion rotation, float intensity)
    {
        var lightObject = new GameObject("LucrehulkPreviewLight");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(lightObject, scene);
        var light = lightObject.AddComponent<Light>();
        light.type = LightType.Directional; light.intensity = intensity; light.cullingMask = 1 << LAYER;
        light.transform.rotation = rotation;
        return lightObject;
    }

    private static GameObject Spawn(string path, UnityEngine.SceneManagement.Scene scene)
    {
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path), scene);
        instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        foreach (Transform transform in instance.GetComponentsInChildren<Transform>(true)) transform.gameObject.layer = LAYER;
        return instance;
    }

    private static void Orbit(Camera camera, Vector3 position)
    {
        camera.transform.position = position;
        camera.transform.LookAt(Vector3.zero);
    }

    private static void Look(Camera camera, Vector3 from, Vector3 up)
    {
        camera.transform.position = from * 800f;
        camera.transform.LookAt(Vector3.zero, up);
    }

    private static string Render(Camera camera, RenderTexture target, Texture2D texture, string name)
    {
        camera.Render(); RenderTexture.active = target;
        texture.ReadPixels(new Rect(0, 0, SIZE, SIZE), 0, 0); texture.Apply();
        string path = PREVIEWS + name + ".png";
        File.WriteAllBytes(path, texture.EncodeToPNG());
        return path;
    }
}
