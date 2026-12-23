using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>Geometry-only renders of the level prefabs, the placement preview and the level 5 wreck. Args: output folder.</summary>
public static class UnderworldStationRender
{
    private const string LEVEL = "Assets/Prefabs/Models/Stations/Underworld/UnderworldSpaceStationLevel";
    private const int SIZE = 800;

    public static string Main(string folder)
    {
        Directory.CreateDirectory(folder);
        for (int level = 1; level <= 5; level++)
        {
            Shot(LEVEL + level + ".prefab", $"{folder}/Level{level}.png", 0, new Vector3(20f, 215f, 0f), 200f);
            Shot(LEVEL + level + ".prefab", $"{folder}/Level{level}Back.png", 0, new Vector3(35f, 40f, 0f), 200f);
            Shot(LEVEL + level + ".prefab", $"{folder}/Level{level}Blue.png", 1, new Vector3(20f, 215f, 0f), 200f);
        }
        Shot(LEVEL + "5.prefab", folder + "/Level5Green.png", 2, new Vector3(10f, 300f, 0f), 200f);
        Shot("Assets/Prefabs/Ui/Reinforcement/UnderworldSecondStationReinforcementView.prefab", folder + "/Preview.png", 0, new Vector3(20f, 215f, 0f), 200f);
        return folder;
    }

    private static void Shot(string path, string file, int owner, Vector3 euler, float halfSize)
    {
        var scene = EditorSceneManager.NewPreviewScene();
        var ambient = RenderSettings.ambientLight;
        var mode = RenderSettings.ambientMode;
        Vector4[] palette = Shader.GetGlobalVectorArray("_TeamColors");
        var target = new RenderTexture(SIZE, SIZE, 24, RenderTextureFormat.ARGB32);
        var texture = new Texture2D(SIZE, SIZE, TextureFormat.RGB24, false);
        try
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.45f, .47f, .52f);
            var colors = new Vector4[8];
            colors[0] = new Color(.2f, .55f, 1f);
            colors[1] = new Color(.3f, .9f, .4f);
            Shader.SetGlobalVectorArray("_TeamColors", colors);
            // The saved assets are read only: nothing but transforms and mesh renderers is copied into the scene.
            foreach (MeshRenderer source in AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled))
            {
                var copy = Add(source.name, scene);
                copy.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
                copy.transform.localScale = source.transform.lossyScale;
                copy.AddComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
                var renderer = copy.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = source.sharedMaterials;
                if (renderer.sharedMaterial.shader.name == "EmpireAtWar/Ship Lit") renderer.SetShaderUserValue((uint)owner);
            }
            var camera = Add("Camera", scene).AddComponent<Camera>();
            camera.scene = scene;
            camera.orthographic = true;
            camera.orthographicSize = halfSize;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.03f, .04f, .07f);
            camera.transform.rotation = Quaternion.Euler(euler);
            camera.transform.position = new Vector3(15f, -20f, -15f) - camera.transform.forward * 800f;
            camera.farClipPlane = 1600f;
            var light = Add("Light", scene).AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.6f;
            light.transform.rotation = Quaternion.Euler(40f, euler.y + 35f, 0f);
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            texture.ReadPixels(new Rect(0, 0, SIZE, SIZE), 0, 0);
            File.WriteAllBytes(file, texture.EncodeToPNG());
            camera.targetTexture = null;
        }
        finally
        {
            RenderTexture.active = null;
            EditorSceneManager.ClosePreviewScene(scene);
            Object.DestroyImmediate(target);
            Object.DestroyImmediate(texture);
            RenderSettings.ambientLight = ambient;
            RenderSettings.ambientMode = mode;
            Shader.SetGlobalVectorArray("_TeamColors", palette == null || palette.Length == 0 ? new Vector4[8] : palette);
        }
    }

    private static GameObject Add(string name, Scene scene)
    {
        var gameObject = new GameObject(name);
        SceneManager.MoveGameObjectToScene(gameObject, scene);
        return gameObject;
    }
}
