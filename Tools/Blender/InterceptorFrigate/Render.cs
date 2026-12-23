using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Renders the InterceptorFrigate icon with the ISD I camera/lights, plus review previews (top, stern, side, underside,
/// placement and eight live/wreck team palettes) into Temp/BlenderConversion/InterceptorFrigate/Previews.
/// Run: unity command script run --file Tools/Blender/InterceptorFrigate/Render.cs --entry RenderInterceptorFrigate.Main
/// </summary>
public static class RenderInterceptorFrigate
{
    private const string ICON = "Assets/Art/Textures/Ui/Icons/ShipIcon/Pirate/InterceptorFrigateIcon.png";
    private const string PREVIEWS = "Temp/BlenderConversion/InterceptorFrigate/Previews/";

    public static string Main()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("InterceptorFrigate rendering requires Edit Mode.");
        var scene = EditorSceneManager.NewPreviewScene();
        var previousPalette = Shader.GetGlobalVectorArray("_TeamColors");
        var previousAmbient = RenderSettings.ambientLight;
        var previousMode = RenderSettings.ambientMode;
        var oldActive = RenderTexture.active;
        var root = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Models/Ships/Pirate/Models/InterceptorFrigate.prefab"), scene);
        foreach (var transform in root.GetComponentsInChildren<Transform>(true)) transform.gameObject.layer = 30;
        var cameraObject = new GameObject("InterceptorFrigatePreviewCamera"); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(cameraObject, scene);
        var camera = cameraObject.AddComponent<Camera>(); camera.scene = scene; camera.enabled = false;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.clear;
        camera.cullingMask = 1 << 30; camera.orthographic = true;
        // ISD I icon framing (size 100 for 168 units) scaled to the 58-unit hull, 15% closer.
        camera.orthographicSize = 85f * 58f / 168f;
        camera.nearClipPlane = 0.01f; camera.farClipPlane = 1000;
        var lightObject = new GameObject("InterceptorFrigatePreviewLight"); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(lightObject, scene);
        var light = lightObject.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 1.6f; light.cullingMask = 1 << 30;
        light.transform.rotation = Quaternion.Euler(35, 30, 0);
        var fillObject = new GameObject("InterceptorFrigateFillLight"); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(fillObject, scene);
        var fill = fillObject.AddComponent<Light>(); fill.type = LightType.Directional; fill.intensity = 0.7f; fill.cullingMask = 1 << 30;
        fill.transform.rotation = Quaternion.Euler(-20, -130, 0);
        var target = RenderTexture.GetTemporary(512, 512, 24, RenderTextureFormat.ARGB32); camera.targetTexture = target;
        var texture = new Texture2D(512, 512, TextureFormat.RGBA32, false);
        var wreckMaterials = new System.Collections.Generic.List<Material>();
        try
        {
            Directory.CreateDirectory(PREVIEWS); Directory.CreateDirectory(Path.GetDirectoryName(ICON));
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.4f, 0.42f, 0.47f);
            var renderers = root.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled).ToArray();
            // The flat ambient light reaches the first render one frame late: render once and discard it.
            View(camera, new Vector3(240, 280, 330)); Render(camera, target, texture, PREVIEWS + "Discard.png");
            Render(camera, target, texture, ICON);
            camera.transform.position = new Vector3(0, 500, 0); camera.transform.rotation = Quaternion.Euler(90, 0, 0);
            Render(camera, target, texture, PREVIEWS + "Top.png");
            camera.transform.position = new Vector3(0, -500, 0); camera.transform.rotation = Quaternion.Euler(-90, 0, 0);
            Render(camera, target, texture, PREVIEWS + "Bottom.png");
            View(camera, new Vector3(500, 0, 0)); Render(camera, target, texture, PREVIEWS + "Side.png");
            View(camera, new Vector3(240, -200, 330)); Render(camera, target, texture, PREVIEWS + "Below.png");
            View(camera, new Vector3(240, 280, -330)); Render(camera, target, texture, PREVIEWS + "Stern.png");
            View(camera, new Vector3(240, 280, 330));
            Color[] colors = { new Color(.2f, .55f, 1), new Color(1, .25f, .2f), new Color(.3f, .9f, .4f), new Color(1, .75f, .2f), new Color(.7f, .35f, 1), new Color(.2f, .9f, .9f), new Color(1, .45f, .75f), new Color(.9f, .9f, .9f) };
            Shader.SetGlobalVectorArray("_TeamColors", colors.Select(c => (Vector4)c).ToArray());
            for (int i = 0; i < 8; i++)
            {
                // The window overlay reads the user value as its blink, so only the hull gets the owner.
                foreach (var renderer in renderers.Where(r => r.sharedMaterial.shader.name == "EmpireAtWar/Ship Lit")) renderer.SetShaderUserValue((uint)(i + 1));
                Render(camera, target, texture, PREVIEWS + "Team" + i + ".png");
            }
            if (!File.Exists("Assets/Prefabs/Models/Wrecks/InterceptorFrigateWreckView.prefab")) return "Rendered the model only.";
            root.SetActive(false);
            // Geometry-only copy of the gameplay view (glow discs, lamps); the prefab itself must not run uninjected.
            var viewAsset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Models/Ships/Pirate/View/InterceptorFrigateShipView.prefab");
            var copy = new GameObject("ViewCopy"); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(copy, scene);
            foreach (var source in viewAsset.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled && r.name != "ShieldSurface"))
            {
                var part = new GameObject(source.name) { layer = 30 }; part.transform.SetParent(copy.transform, false);
                part.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
                part.transform.localScale = source.transform.lossyScale;
                part.AddComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
                part.AddComponent<MeshRenderer>().sharedMaterials = source.sharedMaterials;
            }
            View(camera, new Vector3(240, 200, -330)); Render(camera, target, texture, PREVIEWS + "ViewStern.png");
            View(camera, new Vector3(0, 60, -500)); Render(camera, target, texture, PREVIEWS + "ViewRear.png");
            View(camera, new Vector3(240, 280, 330)); Render(camera, target, texture, PREVIEWS + "View.png");
            copy.SetActive(false);
            var placement = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Ui/Reinforcement/InterceptorFrigateReinforcementView.prefab"), scene);
            foreach (var transform in placement.GetComponentsInChildren<Transform>(true)) transform.gameObject.layer = 30;
            Render(camera, target, texture, PREVIEWS + "Placement.png");
            placement.SetActive(false);
            var wreck = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Models/Wrecks/InterceptorFrigateWreckView.prefab"), scene);
            foreach (var transform in wreck.GetComponentsInChildren<Transform>(true)) transform.gameObject.layer = 30;
            renderers = wreck.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled).ToArray();
            foreach (var renderer in renderers)
            {
                renderer.sharedMaterials = renderer.sharedMaterials.Select(source =>
                {
                    var material = new Material(source); wreckMaterials.Add(material);
                    material.SetFloat("_WreckLifetime", 1000000); material.SetFloat("_WreckSeparationSpeed", 0);
                    material.SetFloat("_WreckTiltSpeed", 0); material.SetFloat("_WreckSinkSpeed", 0);
                    material.SetVector("_WreckCuts", Vector4.one * 1000000);
                    return material;
                }).ToArray();
            }
            for (int i = 0; i < 8; i++)
            {
                foreach (var renderer in renderers) renderer.SetShaderUserValue((uint)(i + 1));
                Render(camera, target, texture, PREVIEWS + "WreckTeam" + i + ".png");
            }
        }
        finally
        {
            RenderTexture.active = oldActive; camera.targetTexture = null; RenderTexture.ReleaseTemporary(target);
            UnityEngine.Object.DestroyImmediate(texture); EditorSceneManager.ClosePreviewScene(scene);
            foreach (var material in wreckMaterials) UnityEngine.Object.DestroyImmediate(material);
            RenderSettings.ambientMode = previousMode; RenderSettings.ambientLight = previousAmbient;
            Shader.SetGlobalVectorArray("_TeamColors", previousPalette.Length > 0 ? previousPalette : new Vector4[8]);
        }
        AssetDatabase.Refresh();
        var importer = (TextureImporter)AssetImporter.GetAtPath(ICON);
        importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true; importer.mipmapEnabled = false; importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
        AssetDatabase.SaveAssets();
        return "Rendered InterceptorFrigate icon and previews to " + PREVIEWS;
    }

    /// <summary>Marks every weapon mount on the saved view (point defense green, other guns red) in four previews; writes no asset.</summary>
    public static string Mounts()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("InterceptorFrigate rendering requires Edit Mode.");
        var scene = EditorSceneManager.NewPreviewScene();
        var oldActive = RenderTexture.active;
        var target = RenderTexture.GetTemporary(512, 512, 24, RenderTextureFormat.ARGB32);
        var texture = new Texture2D(512, 512, TextureFormat.RGBA32, false);
        var red = new Material(Shader.Find("Universal Render Pipeline/Unlit")); red.SetColor("_BaseColor", Color.red);
        var green = new Material(red); green.SetColor("_BaseColor", Color.green);
        try
        {
            Directory.CreateDirectory(PREVIEWS);
            GameObject Add(string name)
            {
                var added = new GameObject(name) { layer = 30 }; UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(added, scene);
                return added;
            }
            void Mesh(MeshFilter source, Material[] materials, Matrix4x4 matrix)
            {
                GameObject part = Add(source.name);
                part.transform.SetPositionAndRotation(matrix.GetPosition(), matrix.rotation); part.transform.localScale = matrix.lossyScale;
                part.AddComponent<MeshFilter>().sharedMesh = source.sharedMesh; part.AddComponent<MeshRenderer>().sharedMaterials = materials;
            }
            var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Models/Ships/Pirate/Models/InterceptorFrigate.prefab");
            foreach (var source in model.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled))
                Mesh(source.GetComponent<MeshFilter>(), source.sharedMaterials, source.transform.localToWorldMatrix);
            var view = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Models/Ships/Pirate/View/InterceptorFrigateShipView.prefab");
            var sphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            foreach (var mount in view.GetComponentsInChildren<EmpireAtWar.Battle.Combat.WeaponHardPoint>(true))
            {
                GameObject marker = Add(mount.name); marker.transform.position = mount.transform.position; marker.transform.localScale = Vector3.one * 1.2f;
                marker.AddComponent<MeshFilter>().sharedMesh = sphere;
                marker.AddComponent<MeshRenderer>().sharedMaterial = mount.name.StartsWith("PointDefense") ? green : red;
            }
            var light = Add("Light").AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 2.5f; light.cullingMask = 1 << 30;
            light.transform.rotation = Quaternion.Euler(35, 200, 0);
            var camera = Add("Camera").AddComponent<Camera>(); camera.scene = scene; camera.enabled = false; camera.targetTexture = target;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(0.25f, 0.27f, 0.3f);
            camera.cullingMask = 1 << 30; camera.orthographic = true; camera.orthographicSize = 85f * 58f / 168f;
            camera.nearClipPlane = 0.01f; camera.farClipPlane = 1000;
            camera.transform.position = new Vector3(0, 500, 0); camera.transform.rotation = Quaternion.Euler(90, 0, 0);
            Render(camera, target, texture, PREVIEWS + "MountsTop.png");
            View(camera, new Vector3(500, 0, 0)); Render(camera, target, texture, PREVIEWS + "MountsSide.png");
            View(camera, new Vector3(0, 0, -500)); Render(camera, target, texture, PREVIEWS + "MountsRear.png");
            View(camera, new Vector3(240, 200, -330)); Render(camera, target, texture, PREVIEWS + "MountsStern.png");
            return "Rendered mount previews to " + PREVIEWS;
        }
        finally
        {
            RenderTexture.active = oldActive; EditorSceneManager.ClosePreviewScene(scene); RenderTexture.ReleaseTemporary(target);
            UnityEngine.Object.DestroyImmediate(texture); UnityEngine.Object.DestroyImmediate(red); UnityEngine.Object.DestroyImmediate(green);
        }
    }

    private static void View(Camera camera, Vector3 position)
    {
        camera.transform.position = position;
        camera.transform.LookAt(Vector3.zero);
    }

    private static void Render(Camera camera, RenderTexture target, Texture2D texture, string path)
    {
        camera.Render(); RenderTexture.active = target; texture.ReadPixels(new Rect(0, 0, 512, 512), 0, 0); texture.Apply();
        File.WriteAllBytes(path, texture.EncodeToPNG());
    }
}
