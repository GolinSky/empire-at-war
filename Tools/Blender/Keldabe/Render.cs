using System;
using System.IO;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Health;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Geometry-only previews of the Keldabe hull, wreck and placement hologram: --entry KeldabeRender.Main.</summary>
public static class KeldabeRender
{
    private const int WIDTH = 900, HEIGHT = 640;
    private const string VISUAL = "Assets/Prefabs/Models/Ships/Underworld/Models/Keldabe.prefab";
    private const string VIEW = "Assets/Prefabs/Models/Ships/Underworld/View/KeldabeShipView.prefab";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/KeldabeReinforcementView.prefab";
    private const string WRECK = "Assets/Prefabs/Models/Wrecks/KeldabeWreckView.prefab";
    private static readonly Color[] PALETTE =
    {
        new Color(.2f, .55f, 1f), new Color(1f, .25f, .2f), new Color(.3f, .9f, .4f), new Color(1f, .75f, .2f),
        new Color(.7f, .35f, 1f), new Color(.2f, .9f, .9f), new Color(1f, .45f, .75f), new Color(.9f, .9f, .9f),
    };

    public static string Main(string folder)
    {
        Directory.CreateDirectory(folder);
        var scene = EditorSceneManager.NewPreviewScene();
        Vector4[] palette = Shader.GetGlobalVectorArray("_TeamColors");
        var target = new RenderTexture(WIDTH, HEIGHT, 24, RenderTextureFormat.ARGB32);
        var texture = new Texture2D(WIDTH, HEIGHT, TextureFormat.RGB24, false);
        Material wreckMaterial = null;
        try
        {
            Camera camera = Add<Camera>("Camera", scene);
            camera.scene = scene;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.05f, .06f, .09f);
            camera.orthographic = true;
            camera.farClipPlane = 1000f;
            camera.targetTexture = target;
            Light key = Add<Light>("Key", scene);
            key.type = LightType.Directional;
            key.intensity = 1.6f;
            key.transform.rotation = Quaternion.Euler(40f, 150f, 0f);
            Light fill = Add<Light>("Fill", scene);
            fill.type = LightType.Directional;
            fill.intensity = .6f;
            fill.transform.rotation = Quaternion.Euler(-25f, -40f, 0f);
            Shader.SetGlobalVectorArray("_TeamColors", PALETTE.Select(c => (Vector4)c).ToArray());

            void Shot(string name, Vector3 from, float size)
            {
                camera.orthographicSize = size;
                camera.transform.position = from.normalized * 300f;
                camera.transform.rotation = Quaternion.LookRotation(-from, Mathf.Abs(from.normalized.y) > .99f ? Vector3.forward : Vector3.up);
                camera.Render();
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, WIDTH, HEIGHT), 0, 0);
                File.WriteAllBytes($"{folder}/{name}.png", texture.EncodeToPNG());
            }

            GameObject ship = Place(VISUAL, scene);
            Shot("Bow", new Vector3(-.8f, .6f, 1f), 68f);
            Shot("Stern", new Vector3(.6f, .35f, -1f), 68f);
            Shot("Top", Vector3.up, 92f);
            Shot("Below", new Vector3(.7f, -.7f, .8f), 68f);
            Shot("Side", Vector3.right, 68f);
            GameObject markers = MountMarkers(scene);
            Shot("MountsTop", Vector3.up, 92f);
            Shot("MountsSide", Vector3.right, 68f);
            Shot("MountsBow", new Vector3(-.8f, .6f, 1f), 66f);
            Shot("MountsBelow", new Vector3(.7f, -.7f, .8f), 66f);
            UnityEngine.Object.DestroyImmediate(markers);
            MeshRenderer hull = ship.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == "Keldabe_Hull");
            for (int team = 0; team < PALETTE.Length; team++)
            {
                hull.SetShaderUserValue((uint)(team + 1));
                Shot("Team" + team, new Vector3(-.8f, .6f, 1f), 68f);
            }
            ship.SetActive(false);
            GameObject preview = Place(PREVIEW, scene);
            Shot("Placement", new Vector3(-.8f, .6f, 1f), 68f);
            preview.SetActive(false);
            foreach (MeshRenderer renderer in Place(WRECK, scene).GetComponentsInChildren<MeshRenderer>())
            {
                // The wreck shader cuts and sinks the hull over time; freeze it whole to compare the materials.
                wreckMaterial = new Material(renderer.sharedMaterial);
                wreckMaterial.SetFloat("_WreckLifetime", 1000000f);
                foreach (string speed in new[] { "_WreckSeparationSpeed", "_WreckTiltSpeed", "_WreckSinkSpeed" })
                    wreckMaterial.SetFloat(speed, 0f);
                wreckMaterial.SetVector("_WreckCuts", Vector4.one * 1000000f);
                renderer.sharedMaterial = wreckMaterial;
                renderer.SetShaderUserValue(1u);
            }
            Shot("Wreck", new Vector3(-.8f, .6f, 1f), 68f);
            return folder;
        }
        finally
        {
            RenderTexture.active = null;
            EditorSceneManager.ClosePreviewScene(scene);
            UnityEngine.Object.DestroyImmediate(target);
            UnityEngine.Object.DestroyImmediate(texture);
            UnityEngine.Object.DestroyImmediate(wreckMaterial);
            if (palette != null && palette.Length > 0) Shader.SetGlobalVectorArray("_TeamColors", palette);
        }
    }

    /// <summary>
    /// A dot per weapon and hangar hardpoint: orange octuple, blue ion, white mass driver, red dual, green point defense,
    /// magenta hangar.
    /// </summary>
    private static GameObject MountMarkers(UnityEngine.SceneManagement.Scene scene)
    {
        var root = new GameObject("Markers");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
        foreach (HardPoint point in AssetDatabase.LoadAssetAtPath<GameObject>(VIEW).GetComponentsInChildren<HardPoint>(true)
                     .Where(p => p is WeaponHardPoint || p.HardPointType == HardPointType.Hangar))
        {
            GameObject dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dot.transform.SetParent(root.transform, false);
            dot.transform.position = point.transform.position;
            dot.transform.localScale = Vector3.one * 2.5f;
            dot.GetComponent<MeshRenderer>().sharedMaterial = new Material(unlit)
            {
                hideFlags = HideFlags.HideAndDontSave,
                color = (point as WeaponHardPoint)?.WeaponType switch
                {
                    null => Color.magenta,
                    var type when type == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyOctupleTurbolaser") => new Color(1f, .6f, 0f),
                    var type when type == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyDualIonCannon") => Color.blue,
                    var type when type == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("DualHeavyTurboLaser") => Color.red,
                    var type when type == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense") => Color.green,
                    _ => Color.white,
                },
            };
        }
        return root;
    }

    private static GameObject Place(string path, UnityEngine.SceneManagement.Scene scene) =>
        (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path), scene);

    private static T Add<T>(string name, UnityEngine.SceneManagement.Scene scene) where T : Component
    {
        var gameObject = new GameObject(name);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(gameObject, scene);
        return gameObject.AddComponent<T>();
    }
}
