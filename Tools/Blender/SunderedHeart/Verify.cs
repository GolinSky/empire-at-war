using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Editor;
using EmpireAtWar.Editor.AI;
using EmpireAtWar.Editor.Rendering;
using EmpireAtWar.Game.Content;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;

/// <summary>Reads the saved Sundered Heart assets and registrations back through the project's own lookups. Read-only.</summary>
public static class VerifySunderedHeart
{
    const string VIEW = "Assets/Prefabs/Models/Ships/Rebellion/View/SunderedHeartShipView.prefab";
    const string VISUAL = "Assets/Prefabs/Models/Ships/Rebellion/Models/SunderedHeart.prefab";
    const string DATA = "Assets/Settings/Data/Ship/Rebellion/SunderedHeartShipData.asset";
    const string WRECK = "Assets/Prefabs/Models/Wrecks/SunderedHeartWreckView.prefab";
    const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/SunderedHeartReinforcementView.prefab";
    const string ICON = "Assets/Art/Textures/Ui/Icons/ShipIcon/Rebellion/SunderedHeartIcon.png";
    const string HULL = "Assets/Art/Materials/Models/RebellionShips/SunderedHeart/SunderedHeart_Hull.mat";
    const string WRECK_HULL = "Assets/Art/Materials/Wrecks/Rebellion/SunderedHeart/SunderedHeart_Hull_Wreck.mat";
    const ShipType TYPE = KnownShips.SUNDERED_HEART;

    public static string Main()
    {
        var log = new List<string>();
        void Check(bool condition, string what) => log.Add((condition ? "ok " : "FAILED ") + what);
        var data = AssetDatabase.LoadAssetAtPath<ShipData>(DATA);
        var view = AssetDatabase.LoadAssetAtPath<GameObject>(VIEW);

        // Registrations.
        var ships = AssetDatabase.LoadAssetAtPath<ShipsData>("Assets/Settings/Data/Ship/Shared/ShipsData.asset");
        Check(AssetDatabase.GUIDToAssetPath(ships.GetShipDataPath(TYPE)) == DATA, "ShipsData -> data");
        Check(ShipReinforcementPreviewSync.LoadShipView(TYPE) == view && WeaponLoadoutBaker.LoadShipView(data) == view, "AssetMappingData view -> prefab");
        var reinforcement = AssetDatabase.LoadAssetAtPath<ReinforcementData>("Assets/Settings/Data/Reinforcement/ReinforcementData.asset");
        Check(AssetDatabase.GUIDToAssetPath(reinforcement.GetSpawnPrefabKey(TYPE)) == PREVIEW, "ReinforcementData -> preview");
        Check(ShipReinforcementPreviewSync.IsMatch(ShipReinforcementPreviewSync.MeasureModel(AssetDatabase.LoadAssetAtPath<GameObject>(PREVIEW).transform),
            view.GetComponentsInChildren<MeshRenderer>(true).Single(r => r.name == "SunderedHeart_Hull" || r.sharedMaterial.name == "SunderedHeart_Hull").bounds), "preview matches the view hull");
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
        Check(Row(Load("Assets/Settings/Data/Models/ShipUi/ShipUiData.asset"), "shipIconWrapper").objectReferenceValue == sprite, "ShipUiData -> icon");
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sprite, out string guid, out long local);
        Check(Rows(Load("Assets/Settings/Data/Tooltip/TooltipIconData.asset").FindProperty("icons")).Single(r => r.FindPropertyRelative("key").stringValue == guid + ":" + local)
            .FindPropertyRelative("sprite").objectReferenceValue == sprite, "TooltipIconData -> icon");
        SerializedProperty unit = Row(Load("Assets/Settings/Data/Factions/Rebellion/RebellionFaction.asset"), "ships");
        Check(unit.FindPropertyRelative("isHero").boolValue && unit.FindPropertyRelative("<MaxCount>k__BackingField").intValue == 1 &&
              unit.FindPropertyRelative("<Icon>k__BackingField").objectReferenceValue == sprite, "roster: hero, one at a time, icon");
        log.Add("   " + string.Join(", ", new[] { "Price", "AvailableLevel", "BuildTime", "UnitCapacity" }.Select(f => f + " " + unit.FindPropertyRelative($"<{f}>k__BackingField").intValue)));
        Check(Rows(Load("Assets/Settings/Data/AI/FleetJobs/RebellionFleetJobs.asset").FindProperty("entries")).Count(r => r.FindPropertyRelative("ship").intValue == (int)TYPE) == 1, "one AI fleet job");
        foreach (var (path, group, address) in new[] { (VIEW, "RebellionUnitViews", "SunderedHeartShipView"), (WRECK, "RebellionUnitViews", "SunderedHeartWreckView"),
            (PREVIEW, "RebellionUnitViews", "SunderedHeartReinforcementView"), (DATA, "Data", "SunderedHeartShipData"), (ICON, "SharedIcons", ICON) })
        {
            var entry = AddressableAssetSettingsDefaultObject.Settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(path));
            Check(entry != null && entry.parentGroup.Name == group && entry.address == address, "Addressables " + group + " / " + address);
        }

        // Voices.
        SerializedObject sounds = Load("Assets/Settings/Data/Models/Audio/ShipSfxData.asset");
        foreach (string action in new[] { "selection", "move", "attack" })
        {
            string[] clips = Rows(Row(sounds, "shipVoices").FindPropertyRelative(action + ".array")).Select(r => AssetDatabase.GetAssetPath(r.objectReferenceValue)).ToArray();
            Check(clips.Length == 6 && clips.All(c => c.Contains("/Rebellion/Antilles/")), action + " lines are Captain Antilles'");
        }
        Check(Row(sounds, "shipVoices").FindPropertyRelative("alarm.array").arraySize > 0, "alarm lines");
        Check(AssetDatabase.GetAssetPath(Row(sounds, "ships").FindPropertyRelative("ready").objectReferenceValue).Contains("/Antilles/"), "ready line");

        // Data and hardpoints.
        Check(AssetDatabase.GUIDToAssetPath(data.Wreck.PrefabKey) == WRECK, "wreck data -> wreck prefab");
        Check(data.ShipClass == ShipClass.Corvette && data.ShowBattleMarker && data.HangarBays.Count == 0 && data.Abilities.Count == 0, "corvette with marker, no hangar, no abilities yet");
        log.Add($"   hull {data.Hull}, shields {data.Shields}, regen {data.ShieldRegenerateValue}, speed {data.Speed}, roles {data.Roles}, nav {data.NavigationRadius:F2}");
        var bindings = view.GetComponent<EntityBindings>();
        var health = view.GetComponentsInChildren<HealthComponent>(true).Single();
        HardPoint[] points = view.GetComponentsInChildren<HardPoint>(true);
        Check(health.ShipUnits.Count == points.Length && !points.Except(health.ShipUnits).Any(), $"ShipUnits = every hardpoint ({points.Length})");
        Check(!points.Except(bindings.Injectables.OfType<HardPoint>()).Any() && bindings.Injectables.All(i => i != null), "Injectables hold every hardpoint, none empty");
        Check(points.Select(p => p.Id).Distinct().Count() == points.Length, "hardpoint ids are unique");
        Check(points.OfType<WeaponHardPoint>().All(w => w.MinYaw == -180f && w.MaxYaw == 180f), "every gun fires in the full circle");
        Check(WeaponLoadoutBaker.DeriveLoadout(view).OrderBy(e => e.WeaponType).Select(e => (e.WeaponType, e.Count))
            .SequenceEqual(data.WeaponLoadout.OrderBy(e => e.WeaponType).Select(e => (e.WeaponType, e.Count))), "loadout = mounts");

        // Render lists and references.
        var state = Rows(new SerializedObject(view.GetComponentInChildren<UnitRenderStateComponent>(true)).FindProperty("meshRenderers")).Select(r => r.objectReferenceValue).ToArray();
        Check(state.Length == ShipLitSetupTool.TeamColoredRenderers(view).Length && !ShipLitSetupTool.TeamColoredRenderers(view).Except(state).Any(), "render state lists every hull and shield renderer");
        Check(view.GetComponentsInChildren<TrailRenderer>(true).Length == 4, "4 engine trails");
        foreach (string path in new[] { VIEW, WRECK, PREVIEW, VISUAL })
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Check(prefab.GetComponentsInChildren<Transform>(true).All(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) == 0), path + " no missing scripts");
            Check(!prefab.GetComponentsInChildren<Component>(true).Any(HasBrokenReference), path + " no broken references");
            // The corvette's textures are shared on purpose; its model and material are not.
            Check(!AssetDatabase.GetDependencies(path, true).Any(d => d.Contains("CorellianCorvette") && !d.Contains("Assets/Art/Textures/")), path + " no donor model or material");
        }
        var hullMesh = view.GetComponentsInChildren<MeshRenderer>(true).Single(r => r.sharedMaterial.name == "SunderedHeart_Hull").GetComponent<MeshFilter>().sharedMesh;
        Check(hullMesh.uv2.Length == hullMesh.vertexCount, "hull mesh carries UV2");
        foreach (string path in new[] { HULL, WRECK_HULL })
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            Check(AssetDatabase.GetAssetPath(material.GetTexture("_OcclusionMap")).EndsWith("/SunderedHeart_Hull_AO.png") && material.GetFloat("_OcclusionUV") == 1f, "own AO map on " + path);
        }
        return (log.Any(l => l.StartsWith("FAILED")) ? "FAILED\n" : "ALL OK\n") + string.Join("\n", log);
    }

    static bool HasBrokenReference(Component component)
    {
        var property = new SerializedObject(component).GetIterator();
        while (property.Next(true))
            if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue == null && property.objectReferenceEntityIdValue != EntityId.None) return true;
        return false;
    }

    static SerializedObject Load(string path) => new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(path));
    static SerializedProperty[] Rows(SerializedProperty array) => Enumerable.Range(0, array.arraySize).Select(i => array.GetArrayElementAtIndex(i)).ToArray();
    static SerializedProperty Row(SerializedObject asset, string wrapper) =>
        Rows(asset.FindProperty(wrapper + ".keyValue")).Single(r => r.FindPropertyRelative("key").intValue == (int)TYPE).FindPropertyRelative("value");
}
