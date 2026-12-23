using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Editor;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;

/// <summary>Read-only audit of the saved Crusader assets and registrations. Run with --entry CrusaderVerify.Run.</summary>
public static class CrusaderVerify
{
    private const int TYPE = (int)ShipType.Crusader;
    private const string VISUAL = "Assets/Prefabs/Models/Ships/Underworld/Models/Crusader.prefab";
    private const string VIEW = "Assets/Prefabs/Models/Ships/Underworld/View/CrusaderShipView.prefab";
    private const string DATA = "Assets/Settings/Data/Ship/Underworld/CrusaderShipData.asset";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/CrusaderReinforcementView.prefab";
    private const string WRECK = "Assets/Prefabs/Models/Wrecks/CrusaderWreckView.prefab";
    private const string WRECK_DATA = "Assets/Settings/Data/Models/Wrecks/Underworld/CrusaderWreckData.asset";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/ShipIcon/Underworld/CrusaderIcon.png";

    public static string Run()
    {
        var failures = new List<string>();
        void Expect(bool condition, string message) { if (!condition) failures.Add(message); }

        var root = AssetDatabase.LoadAssetAtPath<GameObject>(VIEW);
        var data = AssetDatabase.LoadAssetAtPath<ShipData>(DATA);
        MonoBehaviour Find(string type) => root.GetComponentsInChildren<MonoBehaviour>(true).Single(c => c.GetType().Name == type);
        HardPoint[] points = root.GetComponentsInChildren<HardPoint>(true);
        WeaponHardPoint[] weapons = points.OfType<WeaponHardPoint>().ToArray();
        List<Object> units = Refs(Find("HealthComponent"), "<ShipUnits>k__BackingField");
        List<Object> injectables = Refs(Find("EntityBindings"), "<Injectables>k__BackingField");
        List<Object> mounts = Refs(Find("WeaponComponent"), "hardPoints");
        List<Object> fog = Refs(Find("FogVisibilityComponent"), "renderers");
        Expect(units.Count == points.Length && points.All(units.Contains), "ShipUnits != all hardpoints");
        Expect(points.All(injectables.Contains) && injectables.All(i => i != null) && injectables.Distinct().Count() == injectables.Count, "Injectables");
        Expect(mounts.Count == weapons.Length && weapons.All(mounts.Contains), "WeaponComponent.hardPoints");
        Expect(units.Cast<HardPoint>().Select(p => p.Id).SequenceEqual(Enumerable.Range(0, points.Length)), "ids not 0..n-1 in ShipUnits order");
        Expect(points.All(p => p.HealthOverride == 0f && p.HealthWeight > 0f && p.UnlockLevel == 1), "hardpoint health fields");
        Expect(points.Count(p => p.HardPointType == HardPointType.Engines) == 1 && points.Count(p => p.HardPointType == HardPointType.ShieldGenerator) == 1, "engine/shield generator");
        Expect(points.All(p => ((Transform)new SerializedObject(p).FindProperty("destroyedVfxAnchor").objectReferenceValue).IsChildOf(p.transform)), "VFX anchors");
        Expect(weapons.Count(w => w.WeaponType == WeaponType.DualLaser) == 8 && weapons.Count(w => w.WeaponType == WeaponType.PointDefense) == 4 && weapons.Length == 12, "plan loadout 8 + 4");
        Expect(weapons.Where(w => w.WeaponType == WeaponType.PointDefense).All(w => w.MinYaw == -180f && w.MaxYaw == 180f), "point defense arc");
        Expect(weapons.Where(w => w.WeaponType == WeaponType.DualLaser).All(w => Mathf.Sign(w.MinYaw + w.MaxYaw) == Mathf.Sign(w.transform.position.x)), "dual laser faces its side");
        foreach (WeaponHardPoint weapon in weapons)
        {
            Transform bone = root.GetComponentsInChildren<Transform>(true).Single(t => t.name == weapon.name.Substring(weapon.name.IndexOf('_') + 1));
            Expect((bone.position - weapon.transform.position).magnitude < 0.001f, weapon.name + " off its source bone");
        }
        Expect(data.WeaponLoadout.Count == 2 && data.WeaponLoadout.All(e => e.Count == weapons.Count(w => w.WeaponType == e.WeaponType)), "data loadout != mounts");
        Expect(root.GetComponentsInChildren<Transform>(true).All(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) == 0), "missing script");
        Expect(!root.GetComponentsInChildren<MonoBehaviour>(true).Any(m => m.GetType().Name is "HangarComponent"), "hangar present");
        MonoBehaviour lampGroup = Find("WeaponPowerBeaconComponent");
        MeshRenderer[] lamps = lampGroup.GetComponentsInChildren<MeshRenderer>(true);
        Expect(new SerializedObject(Find("EntityBindings")).FindProperty("<WeaponPowerBeacons>k__BackingField").objectReferenceValue == lampGroup, "lamps not bound");
        Expect(lamps.Length is >= 3 and <= 7 && new HashSet<Object>(Refs(lampGroup, "beacons")).SetEquals(lamps), "lamp list");
        Expect(lamps.All(l => fog.Contains(l) && !Refs(Find("UnitRenderStateComponent"), "meshRenderers").Contains(l)), "lamp fog or user value writer");
        Expect(lamps.All(l => l.sharedMaterial.shader.name == "EmpireAtWar/Alert Beacon"), "lamp shader");
        Expect(lampGroup.transform.IsChildOf((Transform)new SerializedObject(Find("ShipMoveComponent")).FindProperty("bodyTransform").objectReferenceValue), "lamps do not bank with the hull");

        MeshRenderer hull = root.GetComponentsInChildren<MeshRenderer>(true).Single(r => r.name == "Crusader_Hull");
        MeshRenderer glow = root.GetComponentsInChildren<MeshRenderer>(true).Single(r => r.name == "Crusader_EngineGlow");
        Bounds bounds = hull.bounds;
        Expect(root.transform.localScale == Vector3.one && Mathf.Abs(bounds.size.z - 15.75f) < 0.01f && bounds.center.magnitude < 0.01f, "length/center " + bounds);
        Expect(points.Single(p => p.HardPointType == HardPointType.Engines).transform.position.z < -6f && weapons[0].transform.position.z > 5f, "bow is not +Z");
        Expect(fog.Contains(hull) && fog.Contains(glow) && root.GetComponentsInChildren<TrailRenderer>(true).All(fog.Contains) && fog.All(r => r != null), "fog list");
        Expect(!Refs(Find("UnitRenderStateComponent"), "meshRenderers").Contains(glow), "glow has two user value writers");
        Expect(Refs(Find("Ship"), "explosionHullRenderers").SequenceEqual(new Object[] { hull }), "explosion hull");
        Expect(new SerializedObject(Find("ShipMoveComponent")).FindProperty("enginePlumes").arraySize == 3, "plumes");
        foreach (string path in new[] { VISUAL, VIEW, PREVIEW, WRECK, DATA, WRECK_DATA })
            foreach (string dependency in AssetDatabase.GetDependencies(path, true))
                Expect(!System.Text.RegularExpressions.Regex.IsMatch(dependency, "Tartan|Corellian|EmpireShips|RebellionShips"), $"{path} depends on donor {dependency}");

        Expect(data.ShipClass == ShipClass.Corvette && data.Hull == 1400f && data.Shields == 1000f && data.Speed == 50f, "class/hull/shields/speed");
        Expect(data.Abilities.SequenceEqual(new[] { ShipAbilityId.BoostWeaponPower }) && data.HangarBays.Count == 0 && data.ShowBattleMarker && data.Roles.HasFlag(UnitRole.AntiStrikecraft), "abilities/bays/marker/role");
        var tartan = AssetDatabase.LoadAssetAtPath<ShipData>("Assets/Settings/Data/Ship/Empire/TartanShipData.asset");
        Expect(data.Abilities.SequenceEqual(tartan.Abilities), "ability differs from the Tartan");
        ShipAbilityDefinition ability = AssetDatabase.LoadAssetAtPath<ShipAbilityCatalog>("Assets/Settings/Data/Models/ShipAbilities/ShipAbilityCatalog.asset").Get(ShipAbilityId.BoostWeaponPower);
        Expect(ability.Settings != null && ability.Icon != null && !ability.RequiresEnemyTarget, "ability catalog entry");
        Expect(AssetDatabase.GUIDToAssetPath(new SerializedObject(data.Wreck).FindProperty("prefab.m_AssetGUID").stringValue) == WRECK, "wreck");
        GameObject preview = AssetDatabase.LoadAssetAtPath<GameObject>(PREVIEW);
        Bounds placed = preview.GetComponentsInChildren<MeshRenderer>(true).Single().bounds;
        Expect((placed.size - bounds.size).magnitude < 0.05f && (placed.center - bounds.center).magnitude < 0.05f, "placement size");

        var settings = AddressableAssetSettingsDefaultObject.Settings;
        foreach ((string path, string group, string address) in new[]
                 {
                     (VIEW, "UnderworldUnitViews", "CrusaderShipView"), (PREVIEW, "UnderworldUnitViews", "CrusaderReinforcementView"),
                     (WRECK, "UnderworldUnitViews", "CrusaderWreckView"), (DATA, "Data", "CrusaderShipData"), (ICON, "SharedIcons", ICON),
                 })
        {
            var entry = settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(path));
            Expect(entry != null && entry.parentGroup.Name == group && entry.address == address, "addressable " + path);
        }
        string Guid(string asset, string field, object key) => AssetDatabase.GUIDToAssetPath(Row(asset, field, key).FindPropertyRelative("m_AssetGUID").stringValue);
        Expect(Guid("Assets/Settings/Data/Ship/Shared/ShipsData.asset", "shipsData.keyValue", TYPE) == DATA, "ShipsData");
        Expect(Guid("Assets/Settings/AssetMappingData.asset", "assetMappings.keyValue", "CrusaderShipView") == VIEW, "AssetMappingData view");
        Expect(Guid("Assets/Settings/AssetMappingData.asset", "assetMappings.keyValue", "CrusaderShipData") == DATA, "AssetMappingData data");
        Expect(Guid("Assets/Settings/Data/Reinforcement/ReinforcementData.asset", "spawnShipWrapper.keyValue", TYPE) == PREVIEW, "ReinforcementData");
        var icon = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
        Expect(Row("Assets/Settings/Data/Models/ShipUi/ShipUiData.asset", "shipIconWrapper.keyValue", TYPE).objectReferenceValue == icon, "ShipUiData");
        SerializedProperty tooltip = Open("Assets/Settings/Data/Tooltip/TooltipIconData.asset").FindProperty("icons");
        Expect(Enumerable.Range(0, tooltip.arraySize).Count(i => tooltip.GetArrayElementAtIndex(i).FindPropertyRelative("sprite").objectReferenceValue == icon) == 1, "TooltipIconData");
        foreach (string field in new[] { "ships.keyValue", "shipVoices.keyValue" })
            Expect(Row("Assets/Settings/Data/Models/Audio/ShipSfxData.asset", field, TYPE) != null, "ShipSfxData " + field);
        SerializedProperty unit = Row("Assets/Settings/Data/Factions/Underworld/UnderworldFaction.asset", "ships.keyValue", TYPE);
        Expect(unit.FindPropertyRelative("<Price>k__BackingField").intValue == 1600 && unit.FindPropertyRelative("<BuildTime>k__BackingField").intValue == 20 &&
               unit.FindPropertyRelative("<UnitCapacity>k__BackingField").intValue == 3 && unit.FindPropertyRelative("<Icon>k__BackingField").objectReferenceValue == icon, "roster row");

        // The new corvette moves the all-faction corvette medians; every saved flag must still match the rules.
        var weaponsData = AssetDatabase.LoadAssetAtPath<WeaponsData>("Assets/Settings/Data/Models/Weapon/WeaponsData.asset");
        List<ShipRoleEntry> roster = ShipRoleRoster.Load();
        var roles = new List<string>();
        foreach (ShipRoleEntry entry in roster.Where(e => e.IsOwner && e.Ship.ShipClass == ShipClass.Corvette))
            roles.Add($"{entry.Ship.name}: saved {entry.Ship.Roles} / proposed {ShipRoleRules.Propose(entry, ShipRoleRoster.ClassMates(roster, entry), weaponsData)}");
        return $"size={bounds.size} nav={data.NavigationRadius:F2} height={data.HullBottom:F2}..{data.HullTop:F2} damage/s={ShipRoleRules.TotalDamage(data, weaponsData):F1} roles={data.Roles}\n" +
               string.Join("\n", points.Select(p => $"{p.Id} {p.name} {p.transform.position:F2}" + (p is WeaponHardPoint w ? $" yaw {w.MinYaw}..{w.MaxYaw}" : ""))) + "\n" +
               string.Join("\n", lamps.Select(l => $"{l.name} {l.transform.position:F2} size {l.transform.lossyScale.x:F2}")) + "\n" + string.Join("\n", roles) + "\n" + (failures.Count == 0 ? "ALL CHECKS PASSED" : "FAILURES:\n  " + string.Join("\n  ", failures));
    }

    private static SerializedObject Open(string path) => new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(path));

    private static SerializedProperty Row(string path, string field, object key)
    {
        SerializedProperty rows = Open(path).FindProperty(field);
        return Enumerable.Range(0, rows.arraySize).Select(i => rows.GetArrayElementAtIndex(i))
            .Single(r => key is int n ? r.FindPropertyRelative("key").intValue == n : r.FindPropertyRelative("key").stringValue == (string)key).FindPropertyRelative("value");
    }

    private static List<Object> Refs(Object target, string field)
    {
        SerializedProperty property = new SerializedObject(target).FindProperty(field);
        return Enumerable.Range(0, property.arraySize).Select(i => property.GetArrayElementAtIndex(i).objectReferenceValue).ToList();
    }
}
