using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmpireAtWar.Models.Players;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// unity command script run --file Tools/Blender/UWing/RenderPalettes.cs --entry UWingPalettes.Run --json
// Renders four owned U-Wings (palettes 0-3) beside an X-Wing for scale into Tools/Blender/UWing/Evidence/.
// Uses cloned materials in a preview scene; never changes the global _TeamColors palette or saved assets.
public static class UWingPalettes
{
    private const string OUTPUT = "Tools/Blender/UWing/Evidence/OwnedPalettes.png";

    public static object Run()
    {
        var palette = AssetDatabase.LoadAssetAtPath<TeamColorPalette>("Assets/Settings/Data/Models/Players/TeamColorPalette.asset").CreateLinearColors();
        var scene = EditorSceneManager.NewPreviewScene();
        var clones = new List<Material>();
        try
        {
            for (int team = 0; team < 4; team++)
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Models/Squadrons/UWing.prefab"), scene);
                model.transform.position = new Vector3(team * 4f - 6f, 0f, 0f);
                foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>())
                {
                    renderer.sharedMaterials = renderer.sharedMaterials.Select(source =>
                    {
                        var clone = new Material(source); clone.SetVectorArray("_TeamColors", palette); clones.Add(clone); return clone;
                    }).ToArray();
                    renderer.SetShaderUserValue((uint)(team + 1));
                }
            }
            var xwing = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Models/Squadrons/XWing.prefab"), scene);
            xwing.transform.position = new Vector3(10f, 0f, 0f);
            var lightGo = new GameObject("Light"); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(lightGo, scene);
            var light = lightGo.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 1.5f;
            lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            var camGo = new GameObject("Camera"); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(camGo, scene);
            var cam = camGo.AddComponent<Camera>(); cam.scene = scene; cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.1f, 0.1f, 0.12f, 1f); cam.orthographic = true; cam.orthographicSize = 5f;
            camGo.transform.position = new Vector3(2f, 20f, -10f); camGo.transform.LookAt(new Vector3(2f, 0f, 0f));
            var rt = new RenderTexture(1280, 640, 24); cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt; var tex = new Texture2D(1280, 640, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 640), 0, 0); tex.Apply(); RenderTexture.active = null;
            cam.targetTexture = null;
            File.WriteAllBytes(OUTPUT, tex.EncodeToPNG());
            Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt);
            return OUTPUT;
        }
        finally
        {
            foreach (var clone in clones) Object.DestroyImmediate(clone);
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }
}
