using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Editor.Balance;
using EmpireAtWar.Editor.Rendering;
using EmpireAtWar.Platform.Audio;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

// Re-loads the saved StarViper assets, asserts bindings and registrations, and renders geometry-only previews.
// unity command script run --file Tools/Blender/StarViper/Verify.cs --entry StarViperVerify.Run --json
public static class StarViperVerify
{
    private const string PREFABS = "Assets/Prefabs/Models/Squadrons/";
    private const string VIEW = PREFABS + "StarViperSquadronView.prefab";
    private const string VISUAL = PREFABS + "StarViper.prefab";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/StarViperReinforcementView.prefab";
    private const string DATA = "Assets/Settings/Data/Squadron/StarViperSquadronData.asset";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/SquadronIcon/Underworld/StarViperIcon.png";
    private const string OUTPUT = "Temp/SquadronImport/StarViper/Previews/";
    private static readonly List<string> _passed = new List<string>();

    public static object Run()
    {
        _passed.Clear();
        var view = AssetDatabase.LoadAssetAtPath<GameObject>(VIEW);
        var parts = BalancePrefabBindings.Components(view).OfType<Component>().ToArray();
        var bindings = parts.OfType<EntityBindings>().Single();
        var fighters = BalancePrefabBindings.References(bindings.SquadronHealth, "fighters").Cast<FighterHardPoint>().ToArray();
        var hardPoints = parts.OfType<HardPoint>().ToArray();
        var guns = parts.OfType<WeaponHardPoint>().ToArray();
        Check("5 craft", fighters.Length == 5 && parts.OfType<FighterHardPoint>().Count() == 5);
        Check("health and flight share the craft", fighters.SequenceEqual(BalancePrefabBindings.References(bindings.SquadronFlight, "fighters").Cast<FighterHardPoint>()));
        Check("every hardpoint is injected", hardPoints.All(h => bindings.Injectables.Contains(h)));
        Check("every craft is injected", fighters.All(f => bindings.Injectables.Contains(f)));
        Check("injectables have no nulls", bindings.Injectables.All(i => i != null));
        Check("one StarViper laser per craft", guns.Length == 5 && guns.All(g => g.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StarViperLaser")) && fighters.All(f => guns.Contains(f.Gun)));
        Check("weapon component lists every gun", BalancePrefabBindings.References(bindings.Weapons.Single(), "hardPoints").Cast<Object>().OrderBy(o => o.GetHashCode()).SequenceEqual(guns.Cast<Object>().OrderBy(o => o.GetHashCode())));
        Check("no colliders, trails", !parts.OfType<Collider>().Any() && !parts.OfType<TrailRenderer>().Any());
        Check("no missing scripts", parts.OfType<Transform>().All(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) == 0));
        Check("no missing materials", parts.OfType<MeshRenderer>().All(r => r.sharedMaterials.All(m => m != null)));
        var fog = BalancePrefabBindings.References(bindings.FogVisibility.Single(), "renderers").ToArray();
        Check("fog hides every craft", parts.OfType<MeshRenderer>().All(r => fog.Contains(r)));
        var icon = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
        Check("marker icon", ((UnityEngine.UI.Image)new SerializedObject(bindings.SquadronIcon).FindProperty("iconImage").objectReferenceValue).sprite == icon);
        Check("no donor dependency", new[] { VIEW, VISUAL, PREVIEW, DATA }.SelectMany(p => AssetDatabase.GetDependencies(p, true)).All(d => !d.Contains("TWing") && !d.Contains("AWing")));
        Check("no helper meshes", UnitHelperMeshStripper.FindHelpers(new[] { VIEW, VISUAL, PREVIEW }, new string[0]).Count == 0);

        var data = AssetDatabase.LoadAssetAtPath<SquadronData>(DATA);
        Check("loadout matches mounts", data.WeaponLoadout.Single().WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StarViperLaser") && data.WeaponLoadout.Single().Count == guns.Length && data.MemberCount == fighters.Length);
        Check("no abilities", data.Abilities.Length == 0);
        var weapons = AssetDatabase.LoadAssetAtPath<WeaponsData>("Assets/Settings/Data/Models/Weapon/WeaponsData.asset");
        Check("one weapon definition", weapons.Weapons.Count(w => w.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StarViperLaser")) == 1);
        var profile = weapons.GetProfile(EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StarViperLaser"));
        Color bolt = weapons.GetFactionColor(KnownFactions.UNDERWORLD);
        Check("green bolts", bolt.g > bolt.r && bolt.g > bolt.b);

        var faction = AssetDatabase.LoadAssetAtPath<FactionDefinition>("Assets/Settings/Data/Factions/Underworld/UnderworldFaction.asset");
        var entry = faction.Squadrons[KnownSquadrons.STAR_VIPER];
        Check("roster icon", entry.Icon == icon);
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(icon, out string iconGuid, out long localId);
        Check("roster icon key", entry.IconKey == iconGuid + ":" + localId);
        Check("tooltip icon", Rows("Assets/Settings/Data/Tooltip/TooltipIconData.asset", "icons").Where(r => r.FindPropertyRelative("key").stringValue == entry.IconKey).Single().FindPropertyRelative("sprite").objectReferenceValue == icon);
        const int id = (int)KnownSquadrons.STAR_VIPER;
        Check("HUD icon", Rows("Assets/Settings/Data/Models/ShipUi/ShipUiData.asset", "squadronIconWrapper.keyValue").Where(r => r.FindPropertyRelative("key").intValue == id).Single().FindPropertyRelative("value").objectReferenceValue == icon);
        Check("placement preview", Rows("Assets/Settings/Data/Reinforcement/ReinforcementData.asset", "spawnSquadronWrapper.keyValue").Where(r => r.FindPropertyRelative("key").intValue == id).Single().FindPropertyRelative("value.m_AssetGUID").stringValue == AssetDatabase.AssetPathToGUID(PREVIEW));
        foreach (string path in new[] { VIEW, DATA })
            Check("mapping " + Path.GetFileNameWithoutExtension(path), Rows("Assets/Settings/AssetMappingData.asset", "assetMappings.keyValue").Where(r => r.FindPropertyRelative("key").stringValue == Path.GetFileNameWithoutExtension(path)).Single().FindPropertyRelative("value.m_AssetGUID").stringValue == AssetDatabase.AssetPathToGUID(path));
        Check("sound entry", Rows("Assets/Settings/Data/Models/Audio/ShipSfxData.asset", "squadrons.keyValue").Count(r => r.FindPropertyRelative("key").intValue == id) == 1);
        Check("AI fighter cover", Rows("Assets/Settings/Data/AI/FleetJobs/UnderworldFleetJobs.asset", "entries").Count(r => r.FindPropertyRelative("squadron").intValue == id && r.FindPropertyRelative("job").intValue == (int)EmpireAtWar.Battle.EnemyAi.FleetJob.FighterCover) == 1);
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        foreach (var (path, group, address) in new[] { (VIEW, "UnderworldUnitViews", "StarViperSquadronView"), (PREVIEW, "UnderworldUnitViews", "StarViperReinforcementView"), (DATA, "Data", "StarViperSquadronData"), (ICON, "SharedIcons", ICON) })
        {
            var asset = settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(path));
            Check("addressable " + address, asset.parentGroup.Name == group && asset.address == address);
        }
        var hologram = BalancePrefabBindings.Components(AssetDatabase.LoadAssetAtPath<GameObject>(PREVIEW)).OfType<MeshRenderer>().ToArray();
        Check("5 hologram craft", hologram.Length == 5 && hologram.All(r => r.sharedMaterials.All(m => m.name == "Hologram")));

        Bounds bounds = VisualBounds();
        Render("Peers.png", new[] { ("StarViper", 1f, -9f), ("TIEAvenger", 1.057f, -3f), ("EWing", .987f, 1f), ("ARC170", 1f, 8f) }, new Vector3(-14f, 12f, 26f), new Vector3(0f, 0f, 0f), 7f);
        Render("Formation.png", null, new Vector3(-14f, 24f, 26f), new Vector3(0f, 0f, -4f), 11f);
        return new
        {
            passed = _passed.ToArray(), size = bounds.size.ToString("F2"),
            totals = new { hull = data.MemberCount * data.MemberHull, shields = data.MemberCount * data.MemberShields, dps = profile.DamagePerSecond * 5, profile.Damage, profile.Range },
            data.ShipClass, data.CruiseSpeed, data.CombatSpeed, data.NavigationRadius, data.FormationSpacing,
            entry.Price, entry.BuildTime, entry.AvailableLevel, entry.MaxCount, entry.UnitCapacity,
        };
    }

    private static void Check(string name, bool ok)
    {
        if (!ok) throw new InvalidOperationException("FAILED: " + name);
        _passed.Add(name);
    }

    private static IEnumerable<SerializedProperty> Rows(string path, string list)
    {
        var rows = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(path)).FindProperty(list);
        return Enumerable.Range(0, rows.arraySize).Select(i => rows.GetArrayElementAtIndex(i)).ToArray();
    }

    private static Bounds VisualBounds()
    {
        var points = BalancePrefabBindings.Components(AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL)).OfType<MeshFilter>()
            .SelectMany(f => f.sharedMesh.vertices.Select(v => f.transform.TransformPoint(v))).ToArray();
        var bounds = new Bounds(points[0], Vector3.zero);
        foreach (var point in points) bounds.Encapsulate(point);
        return bounds;
    }

    private static void Render(string file, (string name, float scale, float x)[] peers, Vector3 eye, Vector3 target, float size)
    {
        Directory.CreateDirectory(OUTPUT);
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            peers ??= Enumerable.Range(0, 5).Select(_ => ("StarViper", 1f, 0f)).ToArray();
            for (int i = 0; i < peers.Length; i++)
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PREFABS + peers[i].name + ".prefab"), scene);
                var slot = SquadronFormation.GetSlot(i, 5.5f);
                model.transform.position = file == "Formation.png" ? new Vector3(slot.X, slot.Y, slot.Z) : new Vector3(peers[i].x, 0f, 0f);
                model.transform.localScale *= peers[i].scale;
            }
            var lightObject = new GameObject("Light");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(lightObject, scene);
            var light = lightObject.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 2f;
            lightObject.transform.rotation = Quaternion.Euler(40f, 170f, 0f);
            var cameraObject = new GameObject("Camera");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(cameraObject, scene);
            var camera = cameraObject.AddComponent<Camera>();
            camera.scene = scene; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.12f, .13f, .16f);
            camera.orthographic = true; camera.orthographicSize = size;
            cameraObject.transform.position = eye; cameraObject.transform.LookAt(target);
            var texture = new RenderTexture(1280, 720, 24); camera.targetTexture = texture; camera.Render();
            RenderTexture.active = texture;
            var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); image.Apply(); RenderTexture.active = null;
            File.WriteAllBytes(OUTPUT + file, image.EncodeToPNG());
            Object.DestroyImmediate(image); camera.targetTexture = null; texture.Release(); Object.DestroyImmediate(texture);
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }
}
