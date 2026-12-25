using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Editor.Balance;
using EmpireAtWar.Game.Content;
using EmpireAtWar.Platform.Audio;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Read-only checks and geometry-only renders:
// unity command script run --file Tools/Blender/SkiprayBlastboat/Verify.cs --entry SkiprayVerify.Assets --json
// unity command script run --file Tools/Blender/SkiprayBlastboat/Verify.cs --entry SkiprayVerify.Render --json
public static class SkiprayVerify
{
    private const string STEM = "SkiprayBlastboat";
    private const string SQUADRONS = "Assets/Prefabs/Models/Squadrons/";
    private const string VIEW = SQUADRONS + STEM + "SquadronView.prefab";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/" + STEM + "ReinforcementView.prefab";
    private const string DATA = "Assets/Settings/Data/Squadron/" + STEM + "SquadronData.asset";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/SquadronIcon/Underworld/" + STEM + "Icon.png";
    private const string OUTPUT = "Temp/SquadronImport/" + STEM + "/Previews/";
    private const int UNIT_ID = (int)KnownSquadrons.SKIPRAY_BLASTBOAT;
    private const int RENDER_LAYER = 31;
    private static readonly WeaponType[] WEAPONS = { EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("SkiprayLaser"), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("SkiprayIonCannon"), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("SkiprayTorpedo") };

    public static object Assets()
    {
        var passed = new List<string>();
        void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException("FAILED: " + label);
            passed.Add(label);
        }

        var view = AssetDatabase.LoadAssetAtPath<GameObject>(VIEW);
        var components = BalancePrefabBindings.Components(view).OfType<Component>().ToArray();
        var bindings = components.OfType<EntityBindings>().Single();
        var fighters = components.OfType<FighterHardPoint>().ToArray();
        var guns = components.OfType<WeaponHardPoint>().ToArray();
        var data = AssetDatabase.LoadAssetAtPath<SquadronData>(DATA);
        Check(fighters.Length == data.MemberCount, "fighters == MemberCount");
        Check(new HashSet<Object>(BalancePrefabBindings.References(bindings.SquadronHealth, "fighters")).SetEquals(fighters), "every fighter is a health unit");
        Check(new HashSet<Object>(BalancePrefabBindings.References(bindings.SquadronFlight, "fighters")).SetEquals(fighters), "every fighter flies");
        Check(new HashSet<Object>(BalancePrefabBindings.References(bindings.Weapons.Single(), "hardPoints")).SetEquals(guns), "every gun is registered");
        Check(new HashSet<Object>(bindings.Injectables).SetEquals(fighters.Cast<Object>().Concat(guns)), "every fighter and gun is injectable");
        Check(guns.Select(gun => gun.Id).OrderBy(id => id).SequenceEqual(Enumerable.Range(0, guns.Length)), "gun ids are unique");
        foreach (var type in WEAPONS)
            Check(guns.Count(gun => gun.WeaponType == type) == data.MemberCount
                && data.WeaponLoadout.Single(entry => entry.WeaponType == type).Count == data.MemberCount, type + " on every fighter and in the loadout");
        Check(guns.Length == WEAPONS.Length * data.MemberCount, "no other weapon");
        Check(!components.OfType<Collider>().Any() && !components.OfType<TrailRenderer>().Any(), "no colliders or trails");
        Check(!components.OfType<LODGroup>().Any() && !BalancePrefabBindings.Components(AssetDatabase.LoadAssetAtPath<GameObject>(PREVIEW)).OfType<LODGroup>().Any(),
            "no LODGroup hides the hull");
        Check(components.All(c => c != null), "no missing scripts");
        foreach (string path in new[] { VIEW, PREVIEW, DATA })
        {
            string[] donors = AssetDatabase.GetDependencies(path).Where(d => d.Contains("BWing")).ToArray();
            Check(donors.Length == 0, Path.GetFileName(path) + " has no donor dependency " + string.Join(",", donors));
        }
        var hulls = fighters.Select(f => BalancePrefabBindings.Components(f.gameObject).OfType<MeshRenderer>().Single()).ToArray();
        Check(new HashSet<Object>(BalancePrefabBindings.References(bindings.FogVisibility.Single(), "renderers")).SetEquals(hulls), "fog list == hulls");
        float length = hulls[0].bounds.size.z;
        Check(Mathf.Abs(length - 25f / 12.71f * 4.02f) < 0.02f, "hull length is the lore size");

        var weapons = AssetDatabase.LoadAssetAtPath<WeaponsData>("Assets/Settings/Data/Models/Weapon/WeaponsData.asset");
        Check(weapons.Weapons.Select(w => w.WeaponType).Distinct().Count() == weapons.Weapons.Count, "weapon rows are unique");
        foreach (var station in new[] { EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationQuadIonCannon"), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationPointDefense"), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StationLaser") })
            Check(weapons.GetDefinition(station).Unit != STEM, station + " untouched");
        Check(!weapons.Weapons.GroupBy(d => (d.Family, d.Caliber, d.Mount, d.Scope, d.Faction, d.Unit, d.DamageMultiplier, d.ReloadMultiplier, d.RangeMultiplier))
            .Any(g => g.Count() > 1), "no shared taxonomy");
        var profiles = WEAPONS.Select(type => weapons.GetProfile(type, KnownFactions.UNDERWORLD)).ToArray();
        Check(profiles[0].Color.g > profiles[0].Color.r && profiles[0].Color.g > profiles[0].Color.b, "laser bolts are green");

        var faction = AssetDatabase.LoadAssetAtPath<FactionDefinition>("Assets/Settings/Data/Factions/Underworld/UnderworldFaction.asset");
        var entry = faction.Squadrons[KnownSquadrons.SKIPRAY_BLASTBOAT];
        var icon = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(icon, out string iconGuid, out long iconId);
        Check(entry.Icon == icon && entry.IconKey == iconGuid + ":" + iconId, "roster entry uses the Skipray icon");
        Check(faction.FleetJobs.Entries.Count(e => e.Unit.IsSquadron && e.Unit.SquadronType == KnownSquadrons.SKIPRAY_BLASTBOAT) == 1, "one AI job entry");
        var image = (UnityEngine.UI.Image)new SerializedObject(bindings.SquadronIcon).FindProperty("iconImage").objectReferenceValue;
        Check(image.sprite == icon, "marker icon");

        Check(Rows("Assets/Settings/AssetMappingData.asset", "assetMappings.keyValue", STEM + "SquadronView", "value.m_AssetGUID").stringValue == AssetDatabase.AssetPathToGUID(VIEW), "view mapping");
        Check(Rows("Assets/Settings/AssetMappingData.asset", "assetMappings.keyValue", STEM + "SquadronData", "value.m_AssetGUID").stringValue == AssetDatabase.AssetPathToGUID(DATA), "data mapping");
        Check(Rows("Assets/Settings/Data/Reinforcement/ReinforcementData.asset", "spawnSquadronWrapper.keyValue", UNIT_ID, "value.m_AssetGUID").stringValue == AssetDatabase.AssetPathToGUID(PREVIEW), "placement mapping");
        Check(Rows("Assets/Settings/Data/Models/ShipUi/ShipUiData.asset", "squadronIconWrapper.keyValue", UNIT_ID, "value").objectReferenceValue == icon, "HUD icon");
        Check(Rows("Assets/Settings/Data/Tooltip/TooltipIconData.asset", "icons", iconGuid + ":" + iconId, "sprite").objectReferenceValue == icon, "tooltip icon");
        Rows("Assets/Settings/Data/Models/Audio/ShipSfxData.asset", "squadrons.keyValue", UNIT_ID, "value");
        var sfx = AssetDatabase.LoadAssetAtPath<ShipSfxData>("Assets/Settings/Data/Models/Audio/ShipSfxData.asset").GetUnit(KnownSquadrons.SKIPRAY_BLASTBOAT);
        Check(sfx.Engine.HasClip && sfx.Explosion.HasClip, "engine and explosion sounds");
        foreach (var (path, address, group) in new[] { (VIEW, STEM + "SquadronView", "UnderworldUnitViews"), (PREVIEW, STEM + "ReinforcementView", "UnderworldUnitViews"),
            (DATA, STEM + "SquadronData", "Data"), (ICON, ICON, "SharedIcons") })
        {
            var addressable = AddressableAssetSettingsDefaultObject.Settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(path));
            Check(addressable.address == address && addressable.parentGroup.Name == group, "address " + address);
        }

        return new { passed = passed.Count, checks = passed, length, size = hulls[0].bounds.size.ToString("F2"),
            weapons = profiles.Select((p, i) => $"{WEAPONS[i]} {p.DisplayName}: {p.Damage:F0} dmg, range {p.Range:F0}, squadron DPS {p.DamagePerSecond * data.MemberCount:F0}").ToArray(),
            data.TotalHull, data.TotalShields, data.CruiseSpeed, data.CombatSpeed, entry.Price, entry.BuildTime, entry.AvailableLevel, entry.MaxCount, entry.UnitCapacity };
    }

    // Two owned palettes and an unowned craft beside both bomber peers at their in-game size, then the placement preview.
    public static object Render()
    {
        Directory.CreateDirectory(OUTPUT);
        Draw(OUTPUT + "Peers.png", new[] { (STEM, 1.967f, 0, -9f), (STEM, 1.967f, 1, -4.5f), (STEM, 1.967f, 3, 0f), ("BWing", 1.271f, 0, 5f), ("TIEPunisher", PunisherScale(), 0, 10f) }, null);
        Draw(OUTPUT + "Placement.png", null, PREVIEW);
        return Path.GetFullPath(OUTPUT);
    }

    private static float PunisherScale() => BalancePrefabBindings.Components(AssetDatabase.LoadAssetAtPath<GameObject>(SQUADRONS + "TIEPunisherSquadronView.prefab"))
        .OfType<FighterHardPoint>().First().Body.localScale.x;

    private static void Draw(string path, (string stem, float scale, int team, float x)[] units, string prefab)
    {
        var palette = AssetDatabase.LoadAssetAtPath<TeamColorPalette>("Assets/Settings/Data/Models/Players/TeamColorPalette.asset").CreateLinearColors();
        var scene = EditorSceneManager.NewPreviewScene();
        var clones = new List<Material>();
        var target = new RenderTexture(1400, 700, 24);
        var image = new Texture2D(1400, 700, TextureFormat.RGB24, false);
        var previous = RenderTexture.active;
        try
        {
            var renderers = new List<MeshRenderer>();
            foreach (var (stem, scale, team, x) in units ?? new[] { (prefab, 1f, 0, 0f) })
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(prefab ?? SQUADRONS + stem + ".prefab"), scene);
                model.transform.position = new Vector3(x, 0f, 0f);
                model.transform.localScale = Vector3.one * scale;
                foreach (var transform in BalancePrefabBindings.Components(model).OfType<Transform>()) transform.gameObject.layer = RENDER_LAYER;
                foreach (var renderer in BalancePrefabBindings.Components(model).OfType<MeshRenderer>().Where(r => r.enabled))
                {
                    renderer.sharedMaterials = renderer.sharedMaterials.Select(source =>
                    {
                        var clone = new Material(source);
                        clone.SetVectorArray("_TeamColors", palette);
                        clones.Add(clone);
                        return clone;
                    }).ToArray();
                    renderer.SetShaderUserValue((uint)team);
                    renderers.Add(renderer);
                }
            }
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
            foreach (var (rotation, intensity) in new[] { (new Vector3(50f, 150f, 0f), 1.8f), (new Vector3(25f, -40f, 0f), 0.7f) })
            {
                var lightObject = new GameObject("Light");
                SceneManager.MoveGameObjectToScene(lightObject, scene);
                var light = lightObject.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = intensity;
                light.cullingMask = 1 << RENDER_LAYER;
                light.transform.rotation = Quaternion.Euler(rotation);
            }
            var cameraObject = new GameObject("Camera");
            SceneManager.MoveGameObjectToScene(cameraObject, scene);
            var camera = cameraObject.AddComponent<Camera>();
            camera.scene = scene;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.12f, 0.12f, 0.15f, 1f);
            camera.cullingMask = 1 << RENDER_LAYER;
            camera.orthographic = true;
            camera.orthographicSize = bounds.extents.x * 0.62f;
            camera.transform.position = bounds.center + new Vector3(-0.15f, 0.75f, 0.8f).normalized * 60f;
            camera.transform.LookAt(bounds.center);
            camera.targetTexture = target;
            camera.Render();
            camera.targetTexture = null;
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, 1400, 700), 0, 0);
            image.Apply();
            File.WriteAllBytes(path, image.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = previous;
            foreach (var clone in clones) Object.DestroyImmediate(clone);
            Object.DestroyImmediate(image);
            Object.DestroyImmediate(target);
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    private static SerializedProperty Rows(string path, string array, object key, string value)
    {
        var rows = new SerializedObject(AssetDatabase.LoadMainAssetAtPath(path)).FindProperty(array);
        var matches = Enumerable.Range(0, rows.arraySize).Select(rows.GetArrayElementAtIndex)
            .Where(row => key is string text ? row.FindPropertyRelative("key").stringValue == text : row.FindPropertyRelative("key").intValue == (int)key).ToArray();
        return matches.Single().FindPropertyRelative(value);
    }
}
