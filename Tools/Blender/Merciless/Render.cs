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
/// Geometry-only renders in a preview scene. Review: --entry RenderMerciless.Review --args '["work folder"]' writes hull,
/// bow, stern, team color, placement and wreck images. Icon: --entry RenderMerciless.Icon writes the 512 px ship icon.
/// </summary>
public static class RenderMerciless
{
    private const string VISUAL = "Assets/Prefabs/Models/Ships/Underworld/Models/Merciless.prefab";
    private const string VIEW = "Assets/Prefabs/Models/Ships/Underworld/View/MercilessShipView.prefab";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/MercilessReinforcementView.prefab";
    private const string WRECK = "Assets/Prefabs/Models/Wrecks/MercilessWreckView.prefab";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/ShipIcon/Underworld/MercilessIcon.png";
    private const int LAYER = 30;
    private const float SCALE = 1.2f;

    public static string Icon()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ICON));
        using (var stage = new Stage(512))
        {
            stage.Add(VISUAL);
            // The Aggressor icon angle and framing.
            stage.Shoot(ICON, new Vector3(240, 280, 330), Vector3.zero, 71f);
        }
        AssetDatabase.Refresh();
        var importer = (TextureImporter)AssetImporter.GetAtPath(ICON);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
        return "Rendered " + ICON;
    }

    public static string Review(string folder)
    {
        Directory.CreateDirectory(folder);
        using (var stage = new Stage(900))
        {
            GameObject ship = stage.Add(VISUAL);
            stage.Shoot(folder + "/Hero.png", new Vector3(240, 200, 330), Vector3.zero, 85f);
            stage.Shoot(folder + "/Below.png", new Vector3(240, -200, 330), Vector3.zero, 85f);
            stage.Shoot(folder + "/Top.png", new Vector3(0, 400, 0.01f), Vector3.zero, 92f);
            stage.Shoot(folder + "/Side.png", new Vector3(400, 0, 0), Vector3.zero, 92f);
            stage.Shoot(folder + "/Stern.png", new Vector3(0, 0, -400), Vector3.zero, 40f);
            stage.Shoot(folder + "/SternAngle.png", new Vector3(120, 90, -300), new Vector3(0, 0, -59), 43f);
            // New mounts: red spheres mark launchers, cyan spheres point defense.
            stage.Mark(VIEW);
            stage.Shoot(folder + "/MountsTop.png", new Vector3(0, 400, 0.01f), Vector3.zero, 92f);
            stage.Shoot(folder + "/MountsSide.png", new Vector3(400, 0, 0), Vector3.zero, 92f);
            stage.Shoot(folder + "/MountsClose.png", new Vector3(300, 60, 160), new Vector3(6, 0, 2), 30f);
            stage.Shoot(folder + "/MountsBelow.png", new Vector3(260, -160, 160), new Vector3(6, -4, -10), 40f);
            stage.Shoot(folder + "/MountsAft.png", new Vector3(160, -220, -260), new Vector3(0, -14, -52), 40f);
            stage.ClearMarks();
            stage.Shoot(folder + "/Bow.png", new Vector3(120, 40, 300), new Vector3(0, -2, 73), 29f);
            stage.Shoot(folder + "/BowFront.png", new Vector3(0, 0, 400), Vector3.zero, 40f);
            for (int i = 0; i < 2; i++)
            {
                Own(ship, i);
                stage.Shoot($"{folder}/Team{i}.png", new Vector3(240, 280, 330), Vector3.zero, 92f);
                stage.Shoot($"{folder}/TeamBelow{i}.png", new Vector3(-240, -280, 330), Vector3.zero, 92f);
            }
            ship.SetActive(false);
            GameObject cloaked = stage.Add(VISUAL);
            Material cloak = CloakMaterial();
            foreach (MeshRenderer renderer in cloaked.GetComponentsInChildren<MeshRenderer>()) renderer.sharedMaterial = cloak;
            stage.Shoot(folder + "/Cloak.png", new Vector3(240, 280, 330), Vector3.zero, 92f);
            cloaked.SetActive(false);
            GameObject donor = stage.Add("Assets/Prefabs/Models/Ships/Underworld/Models/Aggressor.prefab");
            stage.Shoot(folder + "/AggressorSameScale.png", new Vector3(0, 400, 0.01f), Vector3.zero, 92f);
            donor.SetActive(false);
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PREVIEW) != null)
            {
                GameObject placement = stage.Add(PREVIEW);
                stage.Shoot(folder + "/Placement.png", new Vector3(240, 280, 330), Vector3.zero, 92f);
                placement.SetActive(false);
            }
            if (AssetDatabase.LoadAssetAtPath<GameObject>(WRECK) != null)
            {
                GameObject wreck = stage.Add(WRECK);
                stage.HoldWreckTogether(wreck);
                Own(wreck, 1);
                stage.Shoot(folder + "/Wreck.png", new Vector3(240, 280, 330), Vector3.zero, 92f);
            }
        }
        return "Rendered to " + folder;
    }

    private static Material CloakMaterial() => (Material)new SerializedObject(AssetDatabase.LoadAssetAtPath<GameObject>(VIEW)
        .GetComponent<EmpireAtWar.Battle.Entities.Ships.CloakComponent>()).FindProperty("cloakMaterial").objectReferenceValue;

    private static void Own(GameObject unit, int palette)
    {
        foreach (MeshRenderer renderer in unit.GetComponentsInChildren<MeshRenderer>())
            if (renderer.sharedMaterials.All(m => m.shader.name != "EmpireAtWar/Ship Light Overlay"))
                renderer.SetShaderUserValue((uint)(palette + 1));
    }

    private sealed class Stage : IDisposable
    {
        private readonly UnityEngine.SceneManagement.Scene _scene = EditorSceneManager.NewPreviewScene();
        private readonly Vector4[] _palette = Shader.GetGlobalVectorArray("_TeamColors");
        private readonly Color _ambient = RenderSettings.ambientLight;
        private readonly AmbientMode _mode = RenderSettings.ambientMode;
        private readonly List<Material> _materials = new List<Material>();
        private readonly List<GameObject> _marks = new List<GameObject>();
        private readonly Camera _camera;
        private readonly RenderTexture _target;
        private readonly Texture2D _image;

        public Stage(int size)
        {
            _camera = Place("Camera").AddComponent<Camera>();
            _camera.scene = _scene;
            _camera.enabled = false;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = Color.clear;
            _camera.cullingMask = 1 << LAYER;
            _camera.orthographic = true;
            _camera.nearClipPlane = 0.01f;
            _camera.farClipPlane = 1000f;
            AddLight("Key", Quaternion.Euler(35, 30, 0), 1.6f);
            AddLight("Fill", Quaternion.Euler(-20, -130, 0), 0.7f);
            _target = RenderTexture.GetTemporary(size, size, 24, RenderTextureFormat.ARGB32);
            _camera.targetTexture = _target;
            _image = new Texture2D(size, size, TextureFormat.RGBA32, false);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.4f, 0.42f, 0.47f);
            var colors = new Vector4[8];
            colors[0] = new Color(0.2f, 0.55f, 1f);
            colors[1] = new Color(1f, 0.25f, 0.2f);
            Shader.SetGlobalVectorArray("_TeamColors", colors);
        }

        public GameObject Add(string path)
        {
            var unit = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path), _scene);
            foreach (Transform part in unit.GetComponentsInChildren<Transform>(true)) part.gameObject.layer = LAYER;
            return unit;
        }

        public void Mark(string view)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(view);
            foreach (var point in prefab.GetComponentsInChildren<EmpireAtWar.Battle.Combat.WeaponHardPoint>(true))
            {
                bool launcher = point.name.StartsWith("MissileLauncher"), defense = point.name.StartsWith("PointDefense");
                if (!launcher && !defense) continue;
                var mark = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(mark, _scene);
                mark.layer = LAYER;
                mark.transform.position = point.transform.position;
                mark.transform.localScale = Vector3.one * 2f;
                var material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                material.SetColor("_BaseColor", launcher ? Color.red : Color.cyan);
                _materials.Add(material);
                mark.GetComponent<MeshRenderer>().sharedMaterial = material;
                _marks.Add(mark);
            }
        }

        public void ClearMarks()
        {
            foreach (GameObject mark in _marks) Object.DestroyImmediate(mark);
            _marks.Clear();
        }

        public void HoldWreckTogether(GameObject wreck)
        {
            foreach (MeshRenderer renderer in wreck.GetComponentsInChildren<MeshRenderer>())
                renderer.sharedMaterials = renderer.sharedMaterials.Select(source =>
                {
                    var material = new Material(source);
                    _materials.Add(material);
                    material.SetFloat("_WreckLifetime", 1000000);
                    material.SetFloat("_WreckSeparationSpeed", 0);
                    material.SetFloat("_WreckTiltSpeed", 0);
                    material.SetFloat("_WreckSinkSpeed", 0);
                    material.SetVector("_WreckCuts", Vector4.one * 1000000);
                    return material;
                }).ToArray();
        }

        public void Shoot(string path, Vector3 from, Vector3 at, float size)
        {
            // Angles and framing of the Aggressor renders, on a hull 1.2 times as long.
            _camera.transform.position = from * SCALE;
            _camera.transform.LookAt(at * SCALE);
            _camera.orthographicSize = size * SCALE;
            _camera.Render();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = _target;
            _image.ReadPixels(new Rect(0, 0, _target.width, _target.height), 0, 0);
            _image.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(path, _image.EncodeToPNG());
        }

        public void Dispose()
        {
            _camera.targetTexture = null;
            RenderTexture.ReleaseTemporary(_target);
            Object.DestroyImmediate(_image);
            EditorSceneManager.ClosePreviewScene(_scene);
            foreach (Material material in _materials) Object.DestroyImmediate(material);
            RenderSettings.ambientMode = _mode;
            RenderSettings.ambientLight = _ambient;
            Shader.SetGlobalVectorArray("_TeamColors", _palette != null && _palette.Length > 0 ? _palette : new Vector4[8]);
        }

        private GameObject Place(string name)
        {
            var item = new GameObject("Merciless" + name);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(item, _scene);
            return item;
        }

        private void AddLight(string name, Quaternion rotation, float intensity)
        {
            var light = Place(name).AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = intensity;
            light.cullingMask = 1 << LAYER;
            light.transform.rotation = rotation;
        }
    }
}
