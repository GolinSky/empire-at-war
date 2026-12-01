using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmpireAtWar.Editor.Balance;
using EmpireAtWar.Editor.Rendering;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.ViewComponents.Health;
using EmpireAtWar.ViewComponents.Squadrons;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Read back saved E-Wing assets and render a geometry-only formation preview (no gameplay prefab instantiation).
public static class EWingVerify
{
    private const string VIEW = "Assets/Prefabs/Models/Squadrons/EWingSquadronView.prefab";
    private const string VISUAL = "Assets/Prefabs/Models/Squadrons/EWing.prefab";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/EWingReinforcementView.prefab";
    private const string DATA = "Assets/Settings/Data/Squadron/EWingSquadronData.asset";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/SquadronIcon/Rebellion/EWingIcon.png";
    private const string XWING_VIEW = "Assets/Prefabs/Models/Squadrons/XWingSquadronView.prefab";

    public static object Run()
    {
        string donorGuid = AssetDatabase.AssetPathToGUID(XWING_VIEW);
        string xwingModelGuid = AssetDatabase.AssetPathToGUID("Assets/Art/Models/RebellionShips/XWing/XWing.fbx");
        var paths = new[] { VIEW, VISUAL, PREVIEW, DATA };
        var dependencies = paths.ToDictionary(p => p, p => AssetDatabase.GetDependencies(p, true).Where(d => d.Contains("XWing")).ToArray());

        var view = AssetDatabase.LoadAssetAtPath<GameObject>(VIEW);
        var bindings = BalancePrefabBindings.Components(view).OfType<EntityBindings>().Single();
        var health = BalancePrefabBindings.References(bindings.SquadronHealth, "fighters").Cast<FighterHardPoint>().ToArray();
        var flight = BalancePrefabBindings.References(bindings.SquadronFlight, "fighters").Cast<FighterHardPoint>().ToArray();
        var guns = BalancePrefabBindings.References(bindings.Weapons.Single(), "hardPoints").Cast<WeaponHardPoint>().ToArray();
        var injectables = new SerializedObject(bindings).FindProperty("<Injectables>k__BackingField");
        var missingScripts = BalancePrefabBindings.Components(view).OfType<Transform>().Sum(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject));
        var renderers = BalancePrefabBindings.Components(view).OfType<MeshRenderer>().ToArray();
        var missingMaterials = renderers.Sum(r => r.sharedMaterials.Count(m => m == null));

        var data = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(DATA));
        var loadout = data.FindProperty("weaponLoadout");
        var loadoutRows = Enumerable.Range(0, loadout.arraySize).Select(i => loadout.GetArrayElementAtIndex(i))
            .Select(r => new { type = r.FindPropertyRelative("weaponType").intValue, count = r.FindPropertyRelative("count").intValue }).ToArray();
        var mounts = guns.GroupBy(g => (int)g.WeaponType).ToDictionary(g => g.Key, g => g.Count());
        bool loadoutMatches = loadoutRows.Length == mounts.Count && loadoutRows.All(r => mounts.TryGetValue(r.type, out int n) && n == r.count);

        var visual = AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL);
        var visualRenderers = BalancePrefabBindings.Components(visual).OfType<MeshRenderer>().ToArray();
        var helpers = UnitHelperMeshStripper.FindHelpers(new[] { VIEW, VISUAL, PREVIEW }, new string[0]);

        string render = RenderFormation();
        return new
        {
            members = (int)data.FindProperty("<MemberCount>k__BackingField").intValue,
            healthFighters = health.Length, flightFighters = flight.Length,
            sameFighters = health.SequenceEqual(flight),
            guns = guns.Select(g => g.Id + ":" + g.WeaponType + ":" + g.GetType().Name).ToArray(),
            injectables = injectables.arraySize,
            loadout = loadoutRows, loadoutMatches,
            missingScripts, missingMaterials,
            visualRenderers = visualRenderers.Select(r => r.name + ":" + string.Join("|", r.sharedMaterials.Select(m => m.name + "/" + m.shader.name))).ToArray(),
            helperCandidates = helpers.Count,
            xwingDependencies = dependencies,
            iconSprite = ((UnityEngine.UI.Image)new SerializedObject(bindings.SquadronIcon).FindProperty("iconImage").objectReferenceValue).sprite.name,
            iconGuid = AssetDatabase.AssetPathToGUID(ICON),
            guids = paths.Concat(new[] { ICON }).ToDictionary(p => p, AssetDatabase.AssetPathToGUID),
            render
        };
    }

    private static string RenderFormation()
    {
        var scene = EditorSceneManager.NewPreviewScene();
        var output = "Temp/SquadronImport/EWing/Previews/";
        Directory.CreateDirectory(output);
        var objects = new List<GameObject>();
        try
        {
            for (int i = 0; i < 4; i++)
            {
                var slot = EmpireAtWar.Components.Squadrons.Flight.SquadronFormation.GetSlot(i, 5f);
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL), scene);
                model.transform.position = new Vector3(slot.X, slot.Y, slot.Z);
                objects.Add(model);
            }
            var xwing = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Models/Squadrons/XWing.prefab"), scene);
            xwing.transform.position = new Vector3(12f, 0f, 0f);
            var lightGo = new GameObject("Light"); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(lightGo, scene);
            var light = lightGo.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 1.5f;
            lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            var camGo = new GameObject("Camera"); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(camGo, scene);
            var cam = camGo.AddComponent<Camera>(); cam.scene = scene; cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.1f, 0.1f, 0.12f, 1f); cam.orthographic = true; cam.orthographicSize = 11f;
            camGo.transform.position = new Vector3(2f, 30f, -18f); camGo.transform.LookAt(new Vector3(2f, 0f, -3f));
            var rt = new RenderTexture(1024, 768, 24); cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt; var tex = new Texture2D(1024, 768, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1024, 768), 0, 0); tex.Apply(); RenderTexture.active = null;
            File.WriteAllBytes(output + "Formation.png", tex.EncodeToPNG());
            Object.DestroyImmediate(tex); cam.targetTexture = null; rt.Release(); Object.DestroyImmediate(rt);
            return output + "Formation.png";
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }
}
