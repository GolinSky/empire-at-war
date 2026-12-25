using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Editor.Balance;
using EmpireAtWar.Editor.Rendering;
using EmpireAtWar.Game.Content;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

// Re-loads the saved assets of both Underworld hero fighters, asserts bindings and registrations, and renders a
// geometry-only size comparison against the StarViper and the Slave I.
// unity command script run --file Tools/Blender/UnderworldHeroFighters/Verify.cs --entry HeroFighterVerify.Run --json
public static class HeroFighterVerify
{
    private const string PREFABS = "Assets/Prefabs/Models/Squadrons/";
    private const string OUTPUT = "Temp/SquadronImport/UnderworldHeroFighters/";
    private static readonly List<string> _passed = new List<string>();
    private static string _stem;

    public static object Run()
    {
        _passed.Clear();
        object bossk = Check("BosskHoundsTooth", KnownSquadrons.BOSSK_HOUNDS_TOOTH,
            new[] { EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("BosskLaser"), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("BosskConcussionMissile") }, new ShipAbilityId[0]);
        object ig88 = Check("IG88IG2000", KnownSquadrons.IG88_IG2000, new[] { EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("IG88Laser") }, new[] { EmpireAtWar.Editor.EditorAbilityCatalog.Ability("IonShot") });
        Render();
        return new { passed = _passed.Count, bossk, ig88, render = OUTPUT + "Peers.png" };
    }

    private static object Check(string stem, SquadronType type, WeaponType[] weaponTypes, ShipAbilityId[] abilities)
    {
        _stem = stem;
        string viewPath = PREFABS + stem + "SquadronView.prefab";
        string visual = PREFABS + stem + ".prefab";
        string preview = "Assets/Prefabs/Ui/Reinforcement/" + stem + "ReinforcementView.prefab";
        string dataPath = "Assets/Settings/Data/Squadron/" + stem + "SquadronData.asset";
        string iconPath = "Assets/Art/Textures/Ui/Icons/SquadronIcon/Underworld/" + stem + "Icon.png";
        int id = (int)type;

        var view = AssetDatabase.LoadAssetAtPath<GameObject>(viewPath);
        Component[] parts = BalancePrefabBindings.Components(view).OfType<Component>().ToArray();
        EntityBindings bindings = parts.OfType<EntityBindings>().Single();
        FighterHardPoint[] fighters = BalancePrefabBindings.References(bindings.SquadronHealth, "fighters").Cast<FighterHardPoint>().ToArray();
        WeaponHardPoint[] guns = parts.OfType<WeaponHardPoint>().ToArray();
        Expect("one craft", fighters.Length == 1 && parts.OfType<FighterHardPoint>().Count() == 1);
        Expect("health and flight share the craft", fighters.SequenceEqual(BalancePrefabBindings.References(bindings.SquadronFlight, "fighters").Cast<FighterHardPoint>()));
        Expect("every hardpoint is injected", parts.OfType<HardPoint>().All(h => bindings.Injectables.Contains(h)));
        Expect("the craft is injected", bindings.Injectables.Contains(fighters[0]) && bindings.Injectables.All(i => i != null));
        Expect("mounts", guns.Select(g => g.WeaponType).SequenceEqual(weaponTypes) && guns.Select(g => g.Id).SequenceEqual(Enumerable.Range(0, guns.Length)));
        Expect("craft owns every mount", fighters[0].Gun == guns[0] &&
            BalancePrefabBindings.References(fighters[0], "additionalGuns").Cast<Object>().SequenceEqual(guns.Skip(1)));
        Expect("missiles are run-only mounts", guns.All(g => g is FighterTorpedoHardPoint == (g.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("BosskConcussionMissile"))));
        Expect("weapon component lists every mount", BalancePrefabBindings.References(bindings.Weapons.Single(), "hardPoints").Cast<Object>().SequenceEqual(guns));
        Expect("mounts ahead of the center", guns.All(g => view.transform.InverseTransformPoint(g.transform.position).z > 0f));
        Expect("no colliders, trails", !parts.OfType<Collider>().Any() && !parts.OfType<TrailRenderer>().Any());
        Expect("no missing scripts", parts.OfType<Transform>().All(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) == 0));
        MeshRenderer[] renderers = parts.OfType<MeshRenderer>().ToArray();
        Expect("one hull mesh with its own material", renderers.Length == 1 && renderers[0].sharedMaterials.All(m => m != null && m.name == stem + "_Hull"));
        Expect("fog hides the craft", renderers.All(r => BalancePrefabBindings.References(bindings.FogVisibility.Single(), "renderers").Contains(r)));
        var icon = AssetDatabase.LoadAssetAtPath<Sprite>(iconPath);
        Expect("marker icon", icon != null && ((UnityEngine.UI.Image)new SerializedObject(bindings.SquadronIcon).FindProperty("iconImage").objectReferenceValue).sprite == icon);
        Expect("no donor dependency", new[] { viewPath, visual, preview, dataPath }.SelectMany(p => AssetDatabase.GetDependencies(p, true))
            .All(d => !d.Contains("PloKoon") && !d.Contains("Delta7") && !d.Contains("CloneZ95") && !d.Contains("SlaveI")));
        Expect("no helper meshes", UnitHelperMeshStripper.FindHelpers(new[] { viewPath, visual, preview }, new string[0]).Count == 0);

        var data = AssetDatabase.LoadAssetAtPath<SquadronData>(dataPath);
        Expect("data name", data.name == stem + "SquadronData");
        Expect("hero strikecraft, one member", data.ShipClass == ShipClass.HeroStrikecraft && data.MemberCount == 1);
        Expect("loadout matches mounts", data.WeaponLoadout.Select(row => (row.WeaponType, row.Count)).SequenceEqual(weaponTypes.Select(w => (w, 1))));
        Expect("abilities", data.Abilities.SequenceEqual(abilities));
        var weapons = AssetDatabase.LoadAssetAtPath<WeaponsData>("Assets/Settings/Data/Models/Weapon/WeaponsData.asset");
        Expect("weapon definitions", weaponTypes.All(w => weapons.Weapons.Count(row => row.WeaponType == w) == 1 &&
            weapons.GetDefinition(w).Scope == WeaponScope.Unit && weapons.GetDefinition(w).Unit == stem && weapons.GetDefinition(w).Reason.Length > 0));
        float damage = weaponTypes.Sum(w => weapons.GetProfile(w).DamagePerSecond);
        float radar = new SerializedObject(data).FindProperty("<Range>k__BackingField").floatValue;
        Expect("radar reaches the longest gun", weaponTypes.All(w => weapons.GetProfile(w).Range <= radar));

        var faction = AssetDatabase.LoadAssetAtPath<FactionDefinition>("Assets/Settings/Data/Factions/Underworld/UnderworldFaction.asset");
        FactionData entry = faction.Squadrons[type];
        Expect("hero roster row", entry.IsHero && entry.MaxCount == 1 && entry.Icon == icon && entry.Price > 0 && entry.BuildTime > 0 && entry.UnitCapacity > 0);
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(icon, out string iconGuid, out long localId);
        Expect("roster icon key", entry.IconKey == iconGuid + ":" + localId);
        Expect("tooltip icon", Rows("Assets/Settings/Data/Tooltip/TooltipIconData.asset", "icons").Single(r => r.FindPropertyRelative("key").stringValue == entry.IconKey).FindPropertyRelative("sprite").objectReferenceValue == icon);
        Expect("HUD icon", Rows("Assets/Settings/Data/Models/ShipUi/ShipUiData.asset", "squadronIconWrapper.keyValue").Single(r => r.FindPropertyRelative("key").intValue == id).FindPropertyRelative("value").objectReferenceValue == icon);
        Expect("placement preview", Rows("Assets/Settings/Data/Reinforcement/ReinforcementData.asset", "spawnSquadronWrapper.keyValue").Single(r => r.FindPropertyRelative("key").intValue == id).FindPropertyRelative("value.m_AssetGUID").stringValue == AssetDatabase.AssetPathToGUID(preview));
        foreach (string path in new[] { viewPath, dataPath })
            Expect("mapping " + Path.GetFileNameWithoutExtension(path), Rows("Assets/Settings/AssetMappingData.asset", "assetMappings.keyValue").Single(r => r.FindPropertyRelative("key").stringValue == Path.GetFileNameWithoutExtension(path)).FindPropertyRelative("value.m_AssetGUID").stringValue == AssetDatabase.AssetPathToGUID(path));
        foreach (string rows in new[] { "squadrons.keyValue", "squadronVoices.keyValue" })
            Expect("sound row " + rows, Rows("Assets/Settings/Data/Models/Audio/ShipSfxData.asset", rows).Count(r => r.FindPropertyRelative("key").intValue == id) == 1);
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        foreach (var (path, group, address) in new[] { (viewPath, "UnderworldUnitViews", stem + "SquadronView"), (preview, "UnderworldUnitViews", stem + "ReinforcementView"), (dataPath, "Data", stem + "SquadronData"), (iconPath, "SharedIcons", iconPath) })
        {
            var asset = settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(path));
            Expect("addressable " + address, asset != null && asset.parentGroup.Name == group && asset.address == address);
        }
        MeshRenderer[] hologram = BalancePrefabBindings.Components(AssetDatabase.LoadAssetAtPath<GameObject>(preview)).OfType<MeshRenderer>().ToArray();
        Expect("hologram craft", hologram.Length == 1 && hologram.All(r => r.sharedMaterials.All(m => m.name == "Hologram")));

        Bounds bounds = VisualBounds(visual);
        return new
        {
            stem, size = bounds.size.ToString("F2"), mounts = guns.Select(g => g.name + " " + g.WeaponType + " yaw " + g.MinYaw + ".." + g.MaxYaw).ToArray(),
            data.MemberHull, data.MemberShields, damage, radar, data.CruiseSpeed, data.CombatSpeed, data.NavigationRadius,
            entry.Price, entry.BuildTime, entry.AvailableLevel, entry.MaxCount, entry.UnitCapacity,
        };
    }

    private static void Expect(string name, bool ok)
    {
        if (!ok) throw new InvalidOperationException("FAILED: " + _stem + " " + name);
        _passed.Add(_stem + " " + name);
    }

    private static IEnumerable<SerializedProperty> Rows(string path, string list)
    {
        SerializedProperty rows = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(path)).FindProperty(list);
        return Enumerable.Range(0, rows.arraySize).Select(i => rows.GetArrayElementAtIndex(i)).ToArray();
    }

    private static Bounds VisualBounds(string visual)
    {
        Vector3[] points = BalancePrefabBindings.Components(AssetDatabase.LoadAssetAtPath<GameObject>(visual)).OfType<MeshFilter>()
            .SelectMany(f => f.sharedMesh.vertices.Select(v => f.transform.TransformPoint(v))).ToArray();
        var bounds = new Bounds(points[0], Vector3.zero);
        foreach (Vector3 point in points) bounds.Encapsulate(point);
        return bounds;
    }

    private static void Render()
    {
        Directory.CreateDirectory(OUTPUT);
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            // Left to right: StarViper, IG-2000, Slave I, Hound's Tooth. The scale is the body scale of the peer's view.
            foreach (var (name, scale, x) in new[] { ("StarViper", 1f, -16f), ("IG88IG2000", 1f, -8f), ("BobaFettSlaveI", 1.15f, 1f), ("BosskHoundsTooth", 1f, 12f) })
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PREFABS + name + ".prefab"), scene);
                model.transform.position = new Vector3(x, 0f, 0f);
                model.transform.localScale *= scale;
            }
            var lightObject = new GameObject("Light");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(lightObject, scene);
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 2f;
            lightObject.transform.rotation = Quaternion.Euler(40f, 170f, 0f);
            var cameraObject = new GameObject("Camera");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(cameraObject, scene);
            var camera = cameraObject.AddComponent<Camera>();
            camera.scene = scene;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.12f, .13f, .16f);
            camera.orthographic = true;
            camera.orthographicSize = 12f;
            cameraObject.transform.position = new Vector3(-20f, 22f, 34f);
            cameraObject.transform.LookAt(Vector3.zero);
            var texture = new RenderTexture(1280, 720, 24);
            camera.targetTexture = texture;
            camera.Render();
            RenderTexture.active = texture;
            var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            image.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(OUTPUT + "Peers.png", image.EncodeToPNG());
            Object.DestroyImmediate(image);
            camera.targetTexture = null;
            texture.Release();
            Object.DestroyImmediate(texture);
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }
}
