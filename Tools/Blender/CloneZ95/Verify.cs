using System.IO;
using System.Linq;
using EmpireAtWar.Editor.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// unity command script run --file Tools/Blender/CloneZ95/Verify.cs --entry CloneZ95Verify.Run --json
// Read-only checks of the Clone Z-95 assets plus geometry-only renders (model, 8 owned palettes, placement)
// into Temp/SquadronImport/CloneZ95/Previews. Restores the global palette afterwards.
public static class CloneZ95Verify
{
    private const string OUT = "Temp/SquadronImport/CloneZ95/Previews/";
    private static readonly string[] PREFABS =
    {
        "Assets/Prefabs/Models/Squadrons/CloneZ95.prefab",
        "Assets/Prefabs/Models/Squadrons/CloneZ95SquadronView.prefab",
        "Assets/Prefabs/Ui/Reinforcement/CloneZ95ReinforcementView.prefab",
    };

    public static object Run()
    {
        var helpers = UnitHelperMeshStripper.FindHelpers(PREFABS, new string[0]);
        var prefabChecks = PREFABS.Select(path =>
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var all = prefab.GetComponentsInChildren<Component>(true);
            var renderers = prefab.GetComponentsInChildren<MeshRenderer>(true);
            Bounds b = renderers[0].bounds;
            foreach (var r in renderers.Skip(1)) b.Encapsulate(r.bounds);
            return new
            {
                path, missingScripts = all.Count(c => c == null),
                renderers = renderers.Length, disabledRenderers = renderers.Count(r => !r.enabled),
                missingMaterials = renderers.Sum(r => r.sharedMaterials.Count(m => m == null)),
                rootScale = prefab.transform.localScale.ToString("F3"), bounds = b.size.ToString("F3"), center = b.center.ToString("F3")
            };
        }).ToArray();

        Directory.CreateDirectory(OUT);
        var scene = EditorSceneManager.NewPreviewScene();
        var previousPalette = Shader.GetGlobalVectorArray("_TeamColors");
        var previousAmbient = RenderSettings.ambientLight;
        var previousMode = RenderSettings.ambientMode;
        var oldActive = RenderTexture.active;
        var target = RenderTexture.GetTemporary(512, 512, 24, RenderTextureFormat.ARGB32);
        var texture = new Texture2D(512, 512, TextureFormat.RGBA32, false);
        try
        {
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PREFABS[0]), scene);
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 30;
            var camera = Add<Camera>(scene, "Camera");
            camera.scene = scene; camera.enabled = false; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.clear;
            camera.cullingMask = 1 << 30; camera.orthographic = true; camera.orthographicSize = 2.6f; camera.nearClipPlane = 0.01f; camera.farClipPlane = 1000f;
            camera.targetTexture = target;
            camera.transform.position = new Vector3(6, 7, 8); camera.transform.LookAt(Vector3.zero);
            var key = Add<Light>(scene, "Key"); key.type = LightType.Directional; key.intensity = 1.6f; key.cullingMask = 1 << 30; key.transform.rotation = Quaternion.Euler(35, 30, 0);
            var fill = Add<Light>(scene, "Fill"); fill.type = LightType.Directional; fill.intensity = 0.7f; fill.cullingMask = 1 << 30; fill.transform.rotation = Quaternion.Euler(-20, -130, 0);
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.4f, 0.42f, 0.47f);
            var renderers = model.GetComponentsInChildren<MeshRenderer>(true);
            Render(camera, target, texture, OUT + "Unowned.png");
            Color[] colors = { new Color(.2f, .55f, 1), new Color(1, .25f, .2f), new Color(.3f, .9f, .4f), new Color(1, .75f, .2f),
                new Color(.7f, .35f, 1), new Color(.2f, .9f, .9f), new Color(1, .45f, .75f), new Color(.9f, .9f, .9f) };
            Shader.SetGlobalVectorArray("_TeamColors", colors.Select(c => (Vector4)c).ToArray());
            for (int i = 0; i < 8; i++)
            {
                foreach (var r in renderers) r.SetShaderUserValue((uint)(i + 1));
                Render(camera, target, texture, OUT + "Team" + i + ".png");
            }
            camera.transform.position = new Vector3(0, 20, 0); camera.transform.rotation = Quaternion.Euler(90, 0, 0);
            Render(camera, target, texture, OUT + "TopTeam7.png");
            model.SetActive(false);
            var placement = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PREFABS[2]), scene);
            foreach (var t in placement.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 30;
            camera.orthographicSize = 18f; camera.transform.position = new Vector3(0, 60, -6); camera.transform.rotation = Quaternion.Euler(90, 0, 0);
            Render(camera, target, texture, OUT + "PlacementTop.png");
        }
        finally
        {
            RenderTexture.active = oldActive; RenderTexture.ReleaseTemporary(target); Object.DestroyImmediate(texture);
            EditorSceneManager.ClosePreviewScene(scene);
            RenderSettings.ambientMode = previousMode; RenderSettings.ambientLight = previousAmbient;
            if (previousPalette.Length > 0) Shader.SetGlobalVectorArray("_TeamColors", previousPalette);
        }
        return new { helpers = helpers.Select(h => h.OwnerPath + ":" + h.HierarchyPath).ToArray(), prefabChecks };
    }

    private static T Add<T>(UnityEngine.SceneManagement.Scene scene, string name) where T : Component
    {
        var go = new GameObject("CloneZ95Verify" + name);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, scene);
        return go.AddComponent<T>();
    }

    private static void Render(Camera camera, RenderTexture target, Texture2D texture, string path)
    {
        camera.Render(); RenderTexture.active = target; texture.ReadPixels(new Rect(0, 0, 512, 512), 0, 0); texture.Apply();
        File.WriteAllBytes(path, texture.EncodeToPNG());
    }
}
