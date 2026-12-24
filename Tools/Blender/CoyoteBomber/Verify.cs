using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Read-only readback of the saved Coyote assets plus isolated preview renders (no open-scene changes).
// Run: unity command script run --file Tools/Blender/CoyoteBomber/Verify.cs --entry CoyoteVerify.Run --json
public static class CoyoteVerify
{
    private const string OUTPUT = "Temp/SquadronImport/CoyoteBomber/Previews/";
    private const string VIEW = "Assets/Prefabs/Models/Squadrons/CoyoteBomberSquadronView.prefab";
    private const string MODEL = "Assets/Prefabs/Models/Squadrons/CoyoteBomber.prefab";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/CoyoteBomberReinforcementView.prefab";
    private const string DATA = "Assets/Settings/Data/Squadron/CoyoteBomberSquadronData.asset";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/SquadronIcon/Separatist/CoyoteBomberIcon.png";

    public static object Run()
    {
        Directory.CreateDirectory(OUTPUT);
        var weapons = AssetDatabase.LoadAssetAtPath<WeaponsData>("Assets/Settings/Data/Models/Weapon/WeaponsData.asset");
        var data = AssetDatabase.LoadAssetAtPath<SquadronData>(DATA);
        var view = AssetDatabase.LoadAssetAtPath<GameObject>(VIEW);
        var bindings = view.GetComponent<EntityBindings>();
        var fighters = view.GetComponentsInChildren<FighterHardPoint>(true);
        var mounts = view.GetComponentsInChildren<WeaponHardPoint>(true);
        var problems = new List<string>();

        // Mirrors SquadronPrefabVisualsTests and SquadronIconPrefabTests contracts.
        if (view.GetComponentsInChildren<Collider>(true).Length > 0) problems.Add("collider");
        if (view.GetComponentsInChildren<TrailRenderer>(true).Length > 0) problems.Add("trail");
        if (bindings.Selection.Length > 0) problems.Add("selection");
        foreach (var fighter in fighters)
        {
            var own = fighter.GetComponentsInChildren<WeaponHardPoint>(true);
            var guns = own.Where(m => weapons.GetProfile(m.WeaponType).Family is var family && (family == EmpireAtWar.Editor.EditorWeaponCatalog.Family("FighterLaser") || family == EmpireAtWar.Editor.EditorWeaponCatalog.Family("InterceptorLaser") || family == EmpireAtWar.Editor.EditorWeaponCatalog.Family("HeroLaser"))).ToArray();
            if (guns.Length != 1 || guns[0] != fighter.Gun) problems.Add(fighter.name + ": gun");
            if (own.Select(m => m.WeaponType).Distinct().Count() != own.Length) problems.Add(fighter.name + ": duplicate channel");
            var extra = new SerializedObject(fighter).FindProperty("additionalGuns");
            var listed = Enumerable.Range(0, extra.arraySize).Select(i => extra.GetArrayElementAtIndex(i).objectReferenceValue).ToHashSet();
            if (!listed.SetEquals(own.Where(m => m != fighter.Gun))) problems.Add(fighter.name + ": additionalGuns");
            foreach (var torpedo in own.OfType<FighterTorpedoHardPoint>())
                if (new SerializedObject(torpedo).FindProperty("fighterIndex").intValue != fighter.Id) problems.Add(fighter.name + ": fighterIndex");
        }
        var registered = view.GetComponentsInChildren<WeaponComponent>(true).SelectMany(c => List(c, "hardPoints")).ToArray();
        if (!registered.ToHashSet().SetEquals(mounts) || registered.Length != mounts.Length) problems.Add("weapon component hardPoints");
        if (bindings.Injectables.Any(i => i == null)) problems.Add("null injectable");
        if (mounts.Select(m => m.Id).Distinct().Count() != mounts.Length) problems.Add("duplicate mount ids");
        var loadout = data.WeaponLoadout.ToDictionary(w => w.WeaponType, w => w.Count);
        foreach (var group in mounts.GroupBy(m => m.WeaponType))
            if (!loadout.TryGetValue(group.Key, out int count) || count != group.Count()) problems.Add("loadout != mounts for " + group.Key);
        if (loadout.Sum(l => l.Value) != mounts.Length) problems.Add("loadout total != mounts");
        if (List(bindings.SquadronHealth, "fighters").Count() != data.MemberCount) problems.Add("health fighters != MemberCount");
        if (List(bindings.SquadronFlight, "fighters").Count() != data.MemberCount) problems.Add("flight fighters != MemberCount");
        var icon = new SerializedObject(bindings.SquadronIcon).FindProperty("iconImage").objectReferenceValue as UnityEngine.UI.Image;
        if (AssetDatabase.GetAssetPath(icon.sprite) != ICON) problems.Add("icon sprite");
        var renderers = view.GetComponentsInChildren<MeshRenderer>(true);
        var fog = List(bindings.FogVisibility.Single(), "renderers").ToArray();
        if (!fog.ToHashSet().SetEquals(renderers)) problems.Add("fog renderers");

        var dependencies = new[] { VIEW, MODEL, PREVIEW, DATA }.SelectMany(p => AssetDatabase.GetDependencies(p, true)).Distinct().ToArray();
        var donor = dependencies.Where(d => d.Contains("HyenaBomber") || d.Contains("DroidBomber")).ToArray();
        int missingScripts = new[] { VIEW, MODEL, PREVIEW }.Sum(p => AssetDatabase.LoadAssetAtPath<GameObject>(p).GetComponentsInChildren<Transform>(true)
            .Sum(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject)));
        var flash = new[] { VIEW, MODEL, PREVIEW }.SelectMany(p => AssetDatabase.LoadAssetAtPath<GameObject>(p).GetComponentsInChildren<Transform>(true))
            .Where(t => t.name.IndexOf("Flash", StringComparison.OrdinalIgnoreCase) >= 0).Select(t => t.name).ToArray();
        var spawn = AssetDatabase.LoadAssetAtPath<GameObject>(PREVIEW).GetComponents<MonoBehaviour>().Single(c => c.GetType().Name == "UnitSpawnView");
        var hologram = new SerializedObject(spawn).FindProperty("hologramMaterial").objectReferenceValue;
        var spawnRenderers = List(spawn, "meshRenderers").Cast<MeshRenderer>().ToArray();
        if (spawnRenderers.Any(r => r.sharedMaterials.Any(m => m != hologram))) problems.Add("placement renderer without hologram");
        var mesh = AssetDatabase.LoadAssetAtPath<GameObject>(MODEL).GetComponentInChildren<MeshFilter>().sharedMesh;

        Render(AssetDatabase.LoadAssetAtPath<GameObject>(MODEL), "Model", new Vector3(1, 1.2f, 1.4f), 1.4f);
        Render(AssetDatabase.LoadAssetAtPath<GameObject>(MODEL), "ModelTop", new Vector3(0, 1, 0.001f), 1.4f);
        Render(view, "Formation", new Vector3(1, 1.2f, 1.4f), 1.2f);
        Render(AssetDatabase.LoadAssetAtPath<GameObject>(PREVIEW), "Placement", new Vector3(1, 1.2f, 1.4f), 1.2f);
        RenderCompare();

        return new
        {
            problems,
            data = new { data.MemberCount, data.TotalHull, data.TotalShields, data.CruiseSpeed, data.CombatSpeed, data.NavigationRadius, data.FormationSpacing, data.ShipClass },
            dps = data.WeaponLoadout.Sum(w => weapons.GetProfile(w.WeaponType).DamagePerSecond * w.Count),
            dpsByWeapon = data.WeaponLoadout.Select(w => new { type = w.WeaponType.ToString(), w.Count, perMount = weapons.GetProfile(w.WeaponType).DamagePerSecond, family = weapons.GetProfile(w.WeaponType).Family.ToString() }).ToArray(),
            fighters = fighters.Length, mounts = mounts.Length, renderers = renderers.Length,
            mesh = new { mesh.name, size = mesh.bounds.size.ToString("F3"), center = mesh.bounds.center.ToString("F3"), triangles = mesh.triangles.Length / 3, mesh.subMeshCount },
            donorDependencies = donor, missingScripts, flash, placementRenderers = spawnRenderers.Length,
            output = Path.GetFullPath(OUTPUT),
        };
    }

    private static IEnumerable<Object> List(Object target, string field)
    {
        var p = new SerializedObject(target).FindProperty(field);
        return Enumerable.Range(0, p.arraySize).Select(i => p.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
    }

    // Side-by-side Coyote (left) and Hyena (right) flight models at saved scale.
    private static void RenderCompare()
    {
        var stage = EditorSceneManager.NewPreviewScene();
        var root = new GameObject("Compare");
        SceneManager.MoveGameObjectToScene(root, stage);
        try
        {
            var coyote = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(MODEL), root.transform);
            coyote.transform.localPosition = new Vector3(-3.5f, 0, 0);
            var hyena = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Models/Squadrons/HyenaBomber.prefab"), root.transform);
            hyena.transform.localPosition = new Vector3(3.5f, 0, 0);
            Render(root, "CompareHyena", new Vector3(0, 1, 0.001f), 1.2f);
        }
        finally { EditorSceneManager.ClosePreviewScene(stage); }
    }

    private static void Render(GameObject source, string name, Vector3 direction, float margin)
    {
        var scene = EditorSceneManager.NewPreviewScene();
        var oldAmbient = RenderSettings.ambientLight; var oldMode = RenderSettings.ambientMode; var oldActive = RenderTexture.active;
        var root = new GameObject("Preview"); SceneManager.MoveGameObjectToScene(root, scene);
        var cameraObject = new GameObject("Camera"); SceneManager.MoveGameObjectToScene(cameraObject, scene);
        var camera = cameraObject.AddComponent<Camera>(); camera.scene = scene; camera.enabled = false; camera.orthographic = true;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.035f, .045f, .065f, 1); camera.nearClipPlane = .01f; camera.farClipPlane = 2000; camera.cullingMask = 1 << 30;
        var target = RenderTexture.GetTemporary(1200, 900, 24, RenderTextureFormat.ARGB32); camera.targetTexture = target;
        var texture = new Texture2D(1200, 900, TextureFormat.RGBA32, false);
        try
        {
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.4f, .42f, .47f);
            foreach (var euler in new[] { new Vector3(35, 30, 0), new Vector3(-20, -130, 0) })
            {
                var go = new GameObject("Light"); SceneManager.MoveGameObjectToScene(go, scene);
                var light = go.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = euler.x > 0 ? 1.4f : .7f; light.cullingMask = 1 << 30; go.transform.rotation = Quaternion.Euler(euler);
            }
            var renders = new List<MeshRenderer>();
            foreach (var original in source.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled))
            {
                var go = new GameObject(original.name); go.layer = 30; SceneManager.MoveGameObjectToScene(go, scene);
                go.transform.SetPositionAndRotation(original.transform.position, original.transform.rotation); go.transform.localScale = original.transform.lossyScale;
                go.AddComponent<MeshFilter>().sharedMesh = original.GetComponent<MeshFilter>().sharedMesh;
                var renderer = go.AddComponent<MeshRenderer>(); renderer.sharedMaterials = original.sharedMaterials; renders.Add(renderer);
            }
            var bounds = renders[0].bounds; foreach (var r in renders.Skip(1)) bounds.Encapsulate(r.bounds);
            camera.orthographicSize = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z)) * .5f * margin;
            camera.transform.position = bounds.center + direction.normalized * 100; camera.transform.LookAt(bounds.center, Vector3.forward == direction.normalized ? Vector3.up : (direction.y > .99f * direction.magnitude ? Vector3.forward : Vector3.up));
            camera.Render(); RenderTexture.active = target; texture.ReadPixels(new Rect(0, 0, 1200, 900), 0, 0); texture.Apply();
            File.WriteAllBytes(OUTPUT + name + ".png", texture.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = oldActive; camera.targetTexture = null; RenderTexture.ReleaseTemporary(target); Object.DestroyImmediate(texture);
            EditorSceneManager.ClosePreviewScene(scene); RenderSettings.ambientLight = oldAmbient; RenderSettings.ambientMode = oldMode;
        }
    }
}
