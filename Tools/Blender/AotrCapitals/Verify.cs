using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Editor;
using EmpireAtWar.Editor.Rendering;
using EmpireAtWar.Game.Content;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using Object = UnityEngine.Object;

// Re-loads the saved assets of the five ships and asserts hardpoints, bindings, data and registrations, then the role
// flags of every ship against its class mates (the medians move when a class gets a new member).
// unity command script run --file Tools/Blender/AotrCapitals/Verify.cs --entry AotrCapitalsVerify.Run --json
public static class AotrCapitalsVerify
{
    private const string SETTINGS = "Assets/Settings/";
    private const string UNDERWORLD = "Underworld";
    private const string PIRATE = "Pirate";
    private static readonly string[] FACTIONS = { "Empire", "Republic", "Rebellion", "Separatist", UNDERWORLD };
    private static readonly List<string> _failures = new List<string>();
    private static int _checks;
    private static string _ship;

    private static readonly (ShipType Type, string Folder, float Length, int HardPoints, int Hangars, bool Hero)[] SHIPS =
    {
        (KnownShips.TAGGE_BATTLECRUISER, UNDERWORLD, 336f, 40, 1, false),
        (KnownShips.DORBULLA, UNDERWORLD, 180f, 38, 1, false),
        (KnownShips.QUNAALAC, UNDERWORLD, 140f, 24, 0, false),
        (KnownShips.BLOODSTAR, UNDERWORLD, 138f, 35, 1, true),
        (KnownShips.MANDALORIAN_KELDABE, PIRATE, 165f, 30, 0, false),
    };

    public static string Run()
    {
        _failures.Clear();
        _checks = 0;
        var report = new StringBuilder();
        foreach (var (type, folder, length, hardPoints, hangars, hero) in SHIPS)
        {
            _ship = EditorUnitCatalog.Load().GetShip(type).Key;
            report.AppendLine(CheckShip(type, folder, length, hardPoints, hangars, hero));
        }
        _ship = "roles";
        CheckRoles();
        return (_failures.Count == 0 ? $"ALL {_checks} CHECKS PASSED" : "FAILURES:\n" + string.Join("\n", _failures)) + "\n" + report;
    }

    private static string CheckShip(ShipType type, string folder, float length, int hardPoints, int hangars, bool hero)
    {
        string view = $"Assets/Prefabs/Models/Ships/{folder}/View/{_ship}ShipView.prefab";
        string visual = $"Assets/Prefabs/Models/Ships/{folder}/Models/{_ship}.prefab";
        string preview = $"Assets/Prefabs/Ui/Reinforcement/{_ship}ReinforcementView.prefab";
        string wreck = $"Assets/Prefabs/Models/Wrecks/{_ship}WreckView.prefab";
        string dataPath = $"{SETTINGS}Data/Ship/{folder}/{_ship}ShipData.asset";
        string iconPath = $"Assets/Art/Textures/Ui/Icons/ShipIcon/{folder}/{_ship}Icon.png";
        var root = AssetDatabase.LoadAssetAtPath<GameObject>(view);
        var data = AssetDatabase.LoadAssetAtPath<ShipData>(dataPath);
        var icon = AssetDatabase.LoadAssetAtPath<Sprite>(iconPath);
        var weaponsData = AssetDatabase.LoadAssetAtPath<WeaponsData>(SETTINGS + "Data/Models/Weapon/WeaponsData.asset");

        // Prefab
        var bindings = root.GetComponent<EntityBindings>();
        HardPoint[] points = root.GetComponentsInChildren<HardPoint>(true);
        List<HardPoint> units = root.GetComponentInChildren<HealthComponent>(true).ShipUnits;
        WeaponHardPoint[] weapons = units.OfType<WeaponHardPoint>().ToArray();
        Expect(root.GetComponentsInChildren<Component>(true).All(c => c != null), "missing script");
        Expect(points.Length == hardPoints && units.Count == hardPoints && points.All(units.Contains), $"every hardpoint is a health unit ({points.Length}/{units.Count})");
        Expect(units.Select(u => u.Id).SequenceEqual(Enumerable.Range(0, units.Count)), "ids follow the ShipUnits order");
        Expect(points.All(p => bindings.Injectables.Contains(p)) && bindings.Injectables.All(i => i != null), "every hardpoint is injected");
        Expect(points.All(p => p.HealthWeight == 1f && p.HealthOverride == 0f && p.UnlockLevel == 1), "hardpoint health settings");
        Expect(Refs(root.GetComponentInChildren<WeaponComponent>(true), "hardPoints").SequenceEqual(weapons), "weapon component lists every mount");
        Expect(units.Any(u => u.HardPointType == HardPointType.Engines) && units.Count(u => u.HardPointType == HardPointType.ShieldGenerator) >= 1, "engine and shield generator");
        Expect(units.Count(u => u.HardPointType == HardPointType.Hangar) == hangars && (bindings.Hangar != null) == (hangars > 0) &&
               root.GetComponentsInChildren<HangarComponent>(true).Length == hangars, "hangar hardpoint and component");
        if (hangars > 0) Expect(units.Last().HardPointType == HardPointType.Hangar &&
            new SerializedObject(bindings.Hangar).FindProperty("hangarHardPoint").objectReferenceValue == units.Last(), "hangar is the last health unit");
        WeaponHardPoint[] main = weapons.Where(w => new SerializedObject(w).FindProperty("mainBattery").boolValue).ToArray();
        Expect(main.Length > 0, "main batteries");
        foreach (WeaponHardPoint mount in main)
            foreach (float angle in new[] { -4f, 0f, 4f })
                Expect(WeaponTargetSelector.TryCalculateAim(mount.Position + Quaternion.Euler(0f, angle, 0f) * Vector3.forward, mount.Position,
                    mount.transform.parent.rotation, 2f, mount.MinYaw, mount.MaxYaw, out _, out _), $"{mount.name} aims {angle} degrees off the bow");
        MeshRenderer[] hull = root.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.sharedMaterial != null && r.sharedMaterial.shader.name == "EmpireAtWar/Ship Lit").ToArray();
        Bounds bounds = hull.Select(r => r.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; });
        Expect(Mathf.Abs(bounds.size.z - length) < 0.5f, "hull length " + bounds.size.z);
        Expect(hull.All(r => r.sharedMaterial.name.StartsWith(_ship + "_", StringComparison.Ordinal)), "own hull materials");
        Expect(UnitHelperMeshStripper.FindHelpers(new[] { view, visual, preview, wreck }, new string[0]).All(h => h.BlockedBy != null), "no strippable helper meshes");

        // Data
        Expect(data.name == _ship + "ShipData" && data.Wreck != null && data.Wreck.name == _ship + "WreckData", "data identity");
        Expect(data.WeaponLoadout.SelectMany(row => Enumerable.Repeat(row.WeaponType, row.Count)).OrderBy(w => w)
            .SequenceEqual(weapons.Select(w => w.WeaponType).OrderBy(w => w)), "loadout matches mounts");
        Expect((data.HangarBays.Count > 0) == (hangars > 0), "hangar bays");
        Expect(data.ShowBattleMarker == hero, "only a hero shows its battle marker");
        Expect(!data.Abilities.Contains(EmpireAtWar.Editor.EditorAbilityCatalog.Ability("BoostWeaponPower")) || bindings.WeaponPowerBeacons != null, "alert lamps for Boost Weapon Power");
        Expect(!data.Abilities.Contains(EmpireAtWar.Editor.EditorAbilityCatalog.Ability("TractorBeam")) || units.Any(u => u.HardPointType == HardPointType.TractorBeam), "tractor beam hardpoint");
        float radar = new SerializedObject(data).FindProperty("<Range>k__BackingField").floatValue;
        Expect(weapons.All(w => weaponsData.GetProfile(w.WeaponType).Range <= radar), "radar reaches the longest gun");
        float damage = weapons.Sum(w => weaponsData.GetProfile(w.WeaponType).DamagePerSecond);

        // Registrations
        Expect(AssetDatabase.GUIDToAssetPath(AssetDatabase.LoadAssetAtPath<ShipsData>(SETTINGS + "Data/Ship/Shared/ShipsData.asset").GetShipDataPath(type)) == dataPath, "ShipsData");
        Expect(Row("Data/Reinforcement/ReinforcementData.asset", "spawnShipWrapper", type)?.FindPropertyRelative("value.m_AssetGUID").stringValue == AssetDatabase.AssetPathToGUID(preview), "placement preview");
        Expect(Row("Data/Models/ShipUi/ShipUiData.asset", "shipIconWrapper", type)?.FindPropertyRelative("value").objectReferenceValue == icon, "HUD icon");
        foreach (string rows in new[] { "ships", "shipVoices" }) Expect(Row("Data/Models/Audio/ShipSfxData.asset", rows, type) != null, "sound row " + rows);
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        string views = folder == PIRATE ? "View" : folder + "UnitViews";
        foreach (var (path, group, address) in new[] { (view, views, _ship + "ShipView"), (preview, views, _ship + "ReinforcementView"),
            (wreck, views, _ship + "WreckView"), (dataPath, "Data", _ship + "ShipData"), (iconPath, "SharedIcons", iconPath) })
        {
            var entry = settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(path));
            Expect(entry != null && entry.parentGroup.Name == group && entry.address == address, "addressable " + address);
        }

        // Rosters: Underworld station ships, or the merchant dock of all five factions.
        FactionData unit = null;
        foreach (string name in FACTIONS)
        {
            var faction = AssetDatabase.LoadAssetAtPath<FactionDefinition>($"{SETTINGS}Data/Factions/{name}/{name}Faction.asset");
            bool sold = folder == PIRATE || name == UNDERWORLD;
            bool found = faction.Ships.TryGetValue(type, out FactionData row);
            Expect(found == sold && faction.DockShips.Contains(type) == (folder == PIRATE), name + " roster and dock");
            if (!found) continue;
            unit = row;
            Expect(row.Icon == icon && row.IsHero == hero && row.Price > 0 && row.BuildTime > 0 && (!hero || row.MaxCount == 1), name + " roster row");
            FleetJobEntry job = faction.FleetJobs.Entries.Single(e => e.Unit.Equals(UnitTypeId.Ship(type)));
            foreach (FleetJobEntry other in faction.FleetJobs.Entries.Where(e => e.Job == job.Job && e.Unit.IsShip && e.Grade != job.Grade))
            {
                int price = faction.Ships[other.Unit.ShipType].Price;
                Expect(other.Grade > job.Grade ? price <= row.Price : price >= row.Price, $"{name} grade {job.Grade} against {other.Unit.ShipType} {other.Grade}");
            }
        }

        return $"{_ship}: size {bounds.size:F1}, {units.Count} hardpoints; hull {data.Hull:F0}, shields {data.Shields:F0}, {damage:F0} x {data.WeaponDamageMultiplier} = " +
               $"{damage * data.WeaponDamageMultiplier:F0} damage/s, radar {radar}, roles {data.Roles}; price {unit.Price}, {unit.BuildTime} s, level {unit.AvailableLevel}, limit {unit.MaxCount}";
    }

    /// <summary>The median rules of ShipRoleValidationTests, for every ship of every faction.</summary>
    private static void CheckRoles()
    {
        var weapons = AssetDatabase.LoadAssetAtPath<WeaponsData>(SETTINGS + "Data/Models/Weapon/WeaponsData.asset");
        List<ShipRoleEntry> roster = ShipRoleRoster.Load();
        foreach (ShipRoleEntry entry in roster.Where(e => e.IsOwner))
        {
            var mates = ShipRoleRoster.ClassMates(roster, entry);
            void Median(UnitRole above, UnitRole below, Func<ShipRoleEntry, float> value)
            {
                float own = value(entry), median = ShipRoleRules.Median(mates.Select(value));
                UnitRole roles = entry.Ship.Roles;
                Expect(!roles.HasFlag(above) || own > median, $"{entry.Ship.name} is {above} at {own:F2}, median {median:F2}");
                Expect(below == UnitRole.None || !roles.HasFlag(below) || own < median, $"{entry.Ship.name} is {below} at {own:F2}, median {median:F2}");
            }
            Median(UnitRole.Fast, UnitRole.Slow, e => e.Ship.Speed);
            Median(UnitRole.Dps, UnitRole.None, e => ShipRoleRules.TotalDamage(e.Ship, weapons));
            Median(UnitRole.Brawler, UnitRole.Fragile, ShipRoleRules.DurabilityPerCredit);
        }
    }

    private static void Expect(bool ok, string name)
    {
        _checks++;
        if (!ok) _failures.Add($"{_ship}: {name}");
    }

    private static Object[] Refs(Object target, string field)
    {
        SerializedProperty property = new SerializedObject(target).FindProperty(field);
        return Enumerable.Range(0, property.arraySize).Select(i => property.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
    }

    private static SerializedProperty Row(string path, string list, ShipType key)
    {
        SerializedProperty rows = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(SETTINGS + path)).FindProperty(list + ".keyValue");
        return Enumerable.Range(0, rows.arraySize).Select(i => rows.GetArrayElementAtIndex(i)).FirstOrDefault(r => r.FindPropertyRelative("key").intValue == (int)key);
    }
}
