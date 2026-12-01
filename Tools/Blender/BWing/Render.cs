using System.IO;
using System.Linq;
using EmpireAtWar.Editor.Balance;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Read-only previews (isolated preview scene, no open-scene or palette changes):
// unity command script run --file Tools/Blender/BWing/Render.cs --entry BWingRender.All --json
// Writes Temp/SquadronImport/BWing/Previews/Team0..8.png (0 = unowned) and Placement.png.
public static class BWingRender
{
    private const string OUTPUT = "Temp/SquadronImport/BWing/Previews/";
    private const int RENDER_LAYER = 31;

    public static object All()
    {
        for (int team = 0; team <= 8; team++)
            Render("Assets/Prefabs/Models/Squadrons/BWing.prefab", OUTPUT + "Team" + team + ".png", team);
        Render("Assets/Prefabs/Ui/Reinforcement/BWingReinforcementView.prefab", OUTPUT + "Placement.png", 0);
        return Path.GetFullPath(OUTPUT);
    }

    private static void Render(string prefab, string path, int team)
    {
        var scene = EditorSceneManager.NewPreviewScene();
        var root = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(prefab), scene);
        var renderers = BalancePrefabBindings.Components(root).OfType<MeshRenderer>().Where(r => r.enabled).ToArray();
        var bounds = renderers[0].bounds;
        foreach (var r in renderers.Skip(1)) bounds.Encapsulate(r.bounds);
        var cameraObject = new GameObject("BWing Preview Camera");
        SceneManager.MoveGameObjectToScene(cameraObject, scene);
        var camera = cameraObject.AddComponent<Camera>();
        camera.scene = scene;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.15f, 0.15f, 0.18f, 1f);
        camera.cullingMask = 1 << RENDER_LAYER;
        camera.orthographic = true;
        camera.orthographicSize = bounds.extents.magnitude * 1.05f;
        camera.nearClipPlane = 0.01f;
        camera.farClipPlane = 500f;
        camera.transform.position = bounds.center + new Vector3(-6f, 3f, 7f).normalized * bounds.extents.magnitude * 4f;
        camera.transform.LookAt(bounds.center);
        var previous = RenderTexture.active;
        var target = new RenderTexture(512, 512, 24, RenderTextureFormat.ARGB32);
        var image = new Texture2D(512, 512, TextureFormat.RGBA32, false);
        try
        {
            foreach (var t in BalancePrefabBindings.Components(root).OfType<Transform>()) t.gameObject.layer = RENDER_LAYER;
            foreach (var r in renderers) r.SetShaderUserValue((uint)team);
            foreach (var rotation in new[] { new Vector3(45, -35, 0), new Vector3(25, 145, 0) })
            {
                var lightObject = new GameObject("BWing Preview Light");
                SceneManager.MoveGameObjectToScene(lightObject, scene);
                var light = lightObject.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = rotation.y < 0 ? 2f : 0.7f;
                light.cullingMask = 1 << RENDER_LAYER;
                light.transform.rotation = Quaternion.Euler(rotation);
            }
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, 512, 512), 0, 0);
            image.Apply();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, image.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture = null;
            RenderTexture.active = previous;
            Object.DestroyImmediate(image);
            Object.DestroyImmediate(target);
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }
}
