using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Economy;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;

/// <summary>Reloads the saved Underworld station assets and throws on the first broken contract.</summary>
public static class UnderworldStationVerify
{
    private const string NAME = "UnderworldSpaceStation";
    private const string VIEW = "Assets/Prefabs/Models/Stations/Underworld/" + NAME + "View.prefab";

    public static string Main()
    {
        var report = new StringBuilder();
        var weaponsData = Load<WeaponsData>("Assets/Settings/Data/Models/Weapon/WeaponsData.asset");
        GameObject view = Load<GameObject>(VIEW);
        HardPoint[] points = view.GetComponentsInChildren<HardPoint>(true).OrderBy(h => h.Id).ToArray();
        WeaponHardPoint[] weapons = points.OfType<WeaponHardPoint>().ToArray();
        Require(points.Select(p => p.Id).SequenceEqual(Enumerable.Range(0, points.Length)), "contiguous ids");
        foreach (var (component, field, expected) in new (string, string, UnityEngine.Object[])[]
                 {
                     ("HealthComponent", "<ShipUnits>k__BackingField", points), ("StationLevelComponent", "hardPoints", points),
                     ("WeaponComponent", "hardPoints", weapons),
                 })
            Require(References(view, component, field).SequenceEqual(expected), component + "." + field);
        UnityEngine.Object[] injectables = References(view, "EntityBindings", "<Injectables>k__BackingField");
        Require(injectables.All(o => o != null), "null injectables");
        Require(points.All(injectables.Contains), "hardpoints missing from Injectables");
        MeshRenderer[] renderers = view.GetComponentsInChildren<MeshRenderer>(true);
        UnityEngine.Object[] state = References(view, "UnitRenderStateComponent", "meshRenderers").Concat(References(view, "UnitRenderStateComponent", "lightRenderers")).ToArray();
        Require(state.Length == renderers.Length && renderers.All(state.Contains), "render state lists");
        Require(renderers.All(References(view, "FogVisibilityComponent", "renderers").Contains), "fog list");
        Require(view.GetComponentsInChildren<Component>(true).All(c => c != null), "missing scripts");

        JToken source = JObject.Parse(File.ReadAllText("Tools/Blender/UnderworldSpaceStation/Anchors.json"));
        // Same guns, arcs included, as every other faction's station.
        string[] arsenal = Arsenal(weapons);
        UnityEngine.Object[] models = References(view, "StationLevelComponent", "levelModels");
        for (int level = 1; level <= 5; level++)
        {
            var model = (StationLevelArt)models[level - 1];
            string[] pieces = source["levels"][level - 1]["attachments"].Select(p => (string)p["model"]).ToArray();
            Transform[] transforms = model.GetComponentsInChildren<Transform>(true);
            foreach (JToken piece in source["levels"][level - 1]["attachments"])
                Require(transforms.Count(t => t.name == (string)piece["model"] && t.parent.name == (string)piece["bone"]) == 1, "attachment " + piece + " at level " + level);
            Require(!transforms.Any(t => t.name.ToUpperInvariant().Contains("_GUN") && t.GetComponentInChildren<MeshRenderer>(true) != null), "main cannon model");
            WeaponHardPoint[] installed = weapons.Where(w => w.UnlockLevel <= level).ToArray();
            Require(model.Mounts.Select(m => m.HardPointId).OrderBy(i => i).SequenceEqual(points.Where(p => p.UnlockLevel <= level).Select(p => p.Id)), "mounts at level " + level);
            float damage = Damage(view, weaponsData, level);
            foreach (string faction in new[] { "Empire", "Republic", "Rebellion", "Separatist" })
            {
                GameObject peerView = Load<GameObject>($"Assets/Prefabs/Models/Stations/{faction}/{faction}SpaceStationView.prefab");
                Require(arsenal.SequenceEqual(Arsenal(peerView.GetComponentsInChildren<WeaponHardPoint>(true))), "arsenal differs from " + faction);
                float peer = Damage(peerView, weaponsData, level);
                Require(Mathf.Approximately(damage, peer), $"damage {damage} against {faction} {peer} at level {level}");
            }
            int triangles = model.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled).Sum(r => r.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3);
            report.AppendLine($"level {level}: {triangles} triangles, pieces {string.Join(" ", pieces)}, {installed.Length} weapons "
                + string.Join(" ", installed.GroupBy(w => w.WeaponType).Select(g => g.Key + "x" + g.Count())) + $", {damage:F1} dps");
        }

        var station = Load<SpaceStationData>("Assets/Settings/Data/Models/SpaceStation/SpaceStationData.asset");
        Require(station.TryGetWrecks(KnownFactions.UNDERWORLD, out StationLevelWrecks wrecks), "wrecks");
        var own = new List<string> { VIEW, "Assets/Prefabs/Ui/Reinforcement/UnderworldSecondStationReinforcementView.prefab" };
        for (int level = 1; level <= 5; level++)
        {
            string path = AssetDatabase.GUIDToAssetPath(wrecks.Get(level).PrefabKey);
            Require(Path.GetFileNameWithoutExtension(path) == NAME + (level < 5 ? "Level" + level : "") + "WreckView", "wreck " + path);
            Require(Load<GameObject>(path).GetComponentsInChildren<MeshRenderer>(true).Length == ((StationLevelArt)models[level - 1]).HullRenderers.Length, "wreck parts " + path);
            own.Add(path);
            own.Add(AssetDatabase.GetAssetPath(wrecks.Get(level)));
        }
        var bay = station.GetHangarBay(KnownFactions.UNDERWORLD);
        Require(bay.SquadronType == KnownSquadrons.ASSAULT_FIGHTER, "hangar squadron");

        var settings = AddressableAssetSettingsDefaultObject.Settings;
        foreach (string path in own.Where(p => p.EndsWith(".prefab")))
        {
            var entry = settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(path));
            Require(entry != null && entry.parentGroup.Name == "UnderworldUnitViews" && entry.address == Path.GetFileNameWithoutExtension(path), "address " + path);
        }
        string icon = Load<StationLevelData>("Assets/Settings/Data/Factions/Shared/StationLevelData.asset").GetStationIconKey(KnownFactions.UNDERWORLD);
        string iconPath = AssetDatabase.GUIDToAssetPath(icon.Split(':')[0]);
        Require(iconPath.EndsWith("Underworld/" + NAME + "Icon.png") && settings.FindAssetEntry(icon.Split(':')[0])?.parentGroup.Name == "SharedIcons", "icon " + iconPath);
        Require(Reference("Assets/Settings/AssetMappingData.asset", "assetMappings.keyValue", NAME + "View") == VIEW, "view mapping");
        Require(Reference("Assets/Settings/Data/Reinforcement/ReinforcementData.asset", "secondStationWrapper.keyValue", KnownFactions.UNDERWORLD) == own[1], "second station preview");
        foreach (string path in own)
            foreach (string dependency in AssetDatabase.GetDependencies(path, true))
                Require(!new[] { "Empire", "Republic", "Rebel", "Cis", "Separatist" }.Any(f => dependency.Contains(f + "SpaceStation") || dependency.Contains(f + "ionSpaceStation")), path + " → " + dependency);
        float radius = Load<EmpireAtWar.Battle.Map.MapGenerationSettings>("Assets/Settings/Data/Models/Map/MapGenerationSettings.asset").GetStationRadius(KnownFactions.UNDERWORLD);
        Bounds hull = ((StationLevelArt)models[4]).HullBounds;
        float corner = new Vector2(Mathf.Max(-hull.min.x, hull.max.x), Mathf.Max(-hull.min.z, hull.max.z)).magnitude;
        Require(radius >= corner, "station radius");
        return report + $"radius {radius} (hull corner {corner:F1}), hangar {bay.SquadronType} reserve {bay.Reserve} active {bay.MaxActive}; all checks passed";
    }

    // Weapon type, unlock level and yaw arc of every mount; order does not matter.
    private static string[] Arsenal(IEnumerable<WeaponHardPoint> weapons) => weapons.Select(w =>
    {
        SerializedProperty arc = new SerializedObject(w).FindProperty("yAxisRange");
        return $"{w.WeaponType} {w.UnlockLevel} {arc.FindPropertyRelative("<Min>k__BackingField").floatValue} {arc.FindPropertyRelative("<Max>k__BackingField").floatValue}";
    }).OrderBy(s => s).ToArray();

    private static float Damage(GameObject view, WeaponsData data, int level) => view.GetComponentsInChildren<WeaponHardPoint>(true)
        .Where(w => w.UnlockLevel <= level).Sum(w => data.GetProfile(w.WeaponType).DamagePerSecond);

    private static string Reference(string asset, string list, object key)
    {
        SerializedProperty rows = new SerializedObject(Load<ScriptableObject>(asset)).FindProperty(list);
        for (int i = 0; i < rows.arraySize; i++)
        {
            SerializedProperty row = rows.GetArrayElementAtIndex(i), field = row.FindPropertyRelative("key");
            if (key is string text ? field.stringValue == text : field.intValue == (int)key)
                return AssetDatabase.GUIDToAssetPath(row.FindPropertyRelative("value.m_AssetGUID").stringValue);
        }
        throw new InvalidOperationException("No row " + key);
    }

    private static UnityEngine.Object[] References(GameObject root, string component, string field)
    {
        SerializedProperty list = new SerializedObject(root.GetComponentsInChildren<MonoBehaviour>(true).Single(c => c.GetType().Name == component)).FindProperty(field);
        return Enumerable.Range(0, list.arraySize).Select(i => list.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
    }

    private static T Load<T>(string path) where T : UnityEngine.Object
    {
        var asset = AssetDatabase.LoadAssetAtPath<T>(path);
        return asset != null ? asset : throw new FileNotFoundException(path);
    }

    private static void Require(bool condition, string check)
    {
        if (!condition) throw new InvalidOperationException("Underworld station check failed: " + check);
    }
}
