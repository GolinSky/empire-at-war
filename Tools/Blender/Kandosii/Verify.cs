using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Editor.Rendering;
using EmpireAtWar.Game.Content;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using Object = UnityEngine.Object;

// Re-loads the saved Kandosii assets and asserts hardpoints, bindings, data and registrations.
// unity command script run --file Tools/Blender/Kandosii/Verify.cs --entry KandosiiVerify.Run --json
public static class KandosiiVerify
{
    private const string VIEW = "Assets/Prefabs/Models/Ships/Underworld/View/KandosiiShipView.prefab";
    private const string VISUAL = "Assets/Prefabs/Models/Ships/Underworld/Models/Kandosii.prefab";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/KandosiiReinforcementView.prefab";
    private const string WRECK = "Assets/Prefabs/Models/Wrecks/KandosiiWreckView.prefab";
    private const string DATA = "Assets/Settings/Data/Ship/Underworld/KandosiiShipData.asset";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/ShipIcon/Underworld/KandosiiIcon.png";
    private const string SETTINGS = "Assets/Settings/";
    private const int TYPE = (int)KnownShips.KANDOSII;
    private static readonly List<string> _failures = new List<string>();
    private static int _checks;

    // Weapon type → mount count, in ShipUnits order.
    private static readonly (WeaponType Type, int Count)[] LOADOUT =
    {
        (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("DualHeavyTurboLaser"), 2), (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumQuadTurbolaser"), 5), (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("LightQuadTurbolaser"), 4),
        (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyDualLaser"), 4), (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyDualMissileLauncher"), 2), (EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense"), 4),
    };

    public static string Run()
    {
        _failures.Clear();
        _checks = 0;
        var view = AssetDatabase.LoadAssetAtPath<GameObject>(VIEW);
        var data = AssetDatabase.LoadAssetAtPath<ShipData>(DATA);
        var bindings = view.GetComponent<EntityBindings>();
        HardPoint[] points = view.GetComponentsInChildren<HardPoint>(true);
        List<HardPoint> units = view.GetComponentInChildren<HealthComponent>(true).ShipUnits;
        WeaponHardPoint[] weapons = units.OfType<WeaponHardPoint>().ToArray();

        Expect(view.name == "KandosiiShipView" && view.transform.localScale == Vector3.one, "view root");
        Expect(view.GetComponentsInChildren<Component>(true).All(c => c != null), "no missing script");
        Expect(points.Length == 24 && units.Count == 24 && points.All(units.Contains), "every hardpoint is a health unit");
        Expect(units.Select(u => u.Id).SequenceEqual(Enumerable.Range(0, units.Count)), "ids follow the ShipUnits order");
        Expect(points.All(p => bindings.Injectables.Contains(p)) && bindings.Injectables.All(i => i != null), "every hardpoint is injected");
        Expect(weapons.Length == 21 && weapons.Select(w => w.WeaponType).SequenceEqual(LOADOUT.SelectMany(row => Enumerable.Repeat(row.Type, row.Count))), "weapon mounts");
        Expect(Refs(view.GetComponentInChildren<WeaponComponent>(true), "hardPoints").SequenceEqual(weapons), "weapon component lists every mount");
        Expect(units.Count(u => u.HardPointType == HardPointType.Engines) == 2 && units.Count(u => u.HardPointType == HardPointType.Hangar) == 1 &&
               units.All(u => u.HardPointType != HardPointType.ShieldGenerator), "systems: two engines, one hangar, no shield generator");
        Expect(units.Last().HardPointType == HardPointType.Hangar, "hangar is the last health unit");
        Expect(points.All(p => p.HealthWeight == 1f && p.HealthOverride == 0f && p.UnlockLevel == 1), "hardpoint health settings");
        // Port mounts sit on the port side and face it; the same for starboard.
        foreach (WeaponHardPoint weapon in weapons.Where(w => w.name.EndsWith("Port", StringComparison.Ordinal) || w.name.EndsWith("Starboard", StringComparison.Ordinal)))
        {
            float side = weapon.name.EndsWith("Port", StringComparison.Ordinal) ? -1f : 1f;
            Expect(Mathf.Sign(weapon.transform.position.x) == side, weapon.name + " side");
            float pivot = Mathf.DeltaAngle(0f, weapon.transform.parent.localEulerAngles.y);
            Expect(weapon.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense") || Mathf.Sign(pivot) == side, weapon.name + " pivot");
        }
        // ForwardMainBatteryTests rule: every main battery can aim at a target dead ahead.
        WeaponHardPoint[] main = weapons.Where(w => new SerializedObject(w).FindProperty("mainBattery").boolValue).ToArray();
        Expect(main.Length == 13, "13 main batteries");
        foreach (WeaponHardPoint mount in main)
            foreach (float angle in new[] { -4f, 0f, 4f })
                Expect(WeaponTargetSelector.TryCalculateAim(mount.Position + Quaternion.Euler(0f, angle, 0f) * Vector3.forward, mount.Position,
                    mount.transform.parent.rotation, 2f, mount.MinYaw, mount.MaxYaw, out _, out _), $"{mount.name} aims {angle} degrees off the bow");

        Expect(bindings.Hangar != null && view.GetComponentsInChildren<HangarComponent>(true).Length == 1, "hangar binding");
        var hangar = new SerializedObject(bindings.Hangar);
        Expect(hangar.FindProperty("hangarHardPoint").objectReferenceValue == units.Last(), "hangar hardpoint");
        Expect(((Transform)hangar.FindProperty("launchPoint").objectReferenceValue).position.y > units.Last().transform.position.y + 5f, "launch point above the deck");
        Expect(bindings.WeaponPowerBeacons != null, "alert lamps bound");
        MeshRenderer[] hull = view.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.sharedMaterial != null && r.sharedMaterial.shader.name == "EmpireAtWar/Ship Lit").ToArray();
        Expect(hull.Length == 4 && hull.All(r => r.sharedMaterial.name.StartsWith("Kandosii_", StringComparison.Ordinal)), "four hull meshes with their own materials");
        Bounds bounds = hull.Select(r => r.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; });
        Expect(Mathf.Abs(bounds.size.z - 130f) < 0.5f, "hull length 130");
        string[] dependencies = new[] { VIEW, VISUAL, PREVIEW, WRECK, DATA }.SelectMany(p => AssetDatabase.GetDependencies(p, true)).Distinct().ToArray();
        Expect(dependencies.All(d => !d.Contains("BulwarkII")), "no donor asset: " + string.Join(", ", dependencies.Where(d => d.Contains("BulwarkII"))));
        // The shield shell is reported but blocked (it has a Shield); UnitHelperMeshTests counts unblocked helpers only.
        Expect(UnitHelperMeshStripper.FindHelpers(new[] { VIEW, VISUAL, PREVIEW, WRECK }, new string[0]).All(h => h.BlockedBy != null), "no strippable helper meshes");

        var profiles = AssetDatabase.LoadAssetAtPath<WeaponsData>(SETTINGS + "Data/Models/Weapon/WeaponsData.asset");
        Expect(data.name == "KandosiiShipData" && data.ShipClass == ShipClass.Capital && data.Wreck != null && data.Wreck.name == "KandosiiWreckData", "data identity");
        Expect(data.Hull > 0f && data.Shields == 0f && data.HardPointBudgetMultiplier == 1.5f && data.WeaponDamageMultiplier > 1f, "no shields, armored hull");
        Expect(data.Abilities.SequenceEqual(new[] { EmpireAtWar.Editor.EditorAbilityCatalog.Ability("BoostWeaponPower") }), "abilities");
        Expect(data.WeaponLoadout.Select(row => (row.WeaponType, row.Count)).SequenceEqual(LOADOUT), "loadout matches mounts");
        Expect(data.HangarBays.Count == 1 && data.HangarBays[0].SquadronType == KnownSquadrons.STAR_VIPER && HangarCapacity.MaxLaunched(data) == 1, "hangar bays");
        float radar = new SerializedObject(data).FindProperty("<Range>k__BackingField").floatValue;
        Expect(weapons.All(w => profiles.GetProfile(w.WeaponType).Range <= radar), "radar reaches the longest gun");
        Expect(data.Roles != UnitRole.None, "roles set");
        float damage = weapons.Sum(w => profiles.GetProfile(w.WeaponType).DamagePerSecond);

        var icon = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
        var faction = AssetDatabase.LoadAssetAtPath<FactionDefinition>(SETTINGS + "Data/Factions/Underworld/UnderworldFaction.asset");
        Expect(faction.Ships.TryGetValue(KnownShips.KANDOSII, out FactionData unit) && unit.Icon == icon && !unit.IsHero && unit.Price > 0 && unit.BuildTime > 0, "roster row");
        Expect(AssetDatabase.GUIDToAssetPath(AssetDatabase.LoadAssetAtPath<ShipsData>(SETTINGS + "Data/Ship/Shared/ShipsData.asset").GetShipDataPath(KnownShips.KANDOSII)) == DATA, "ShipsData");
        Expect(Row(SETTINGS + "Data/Reinforcement/ReinforcementData.asset", "spawnShipWrapper.keyValue", TYPE)?.FindPropertyRelative("value.m_AssetGUID").stringValue == AssetDatabase.AssetPathToGUID(PREVIEW), "placement preview");
        Expect(Row(SETTINGS + "Data/Models/ShipUi/ShipUiData.asset", "shipIconWrapper.keyValue", TYPE)?.FindPropertyRelative("value").objectReferenceValue == icon, "HUD icon");
        foreach (string rows in new[] { "ships.keyValue", "shipVoices.keyValue" })
            Expect(Row(SETTINGS + "Data/Models/Audio/ShipSfxData.asset", rows, TYPE) != null, "sound row " + rows);
        SerializedProperty jobs = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(SETTINGS + "Data/AI/FleetJobs/UnderworldFleetJobs.asset")).FindProperty("entries");
        Expect(Enumerable.Range(0, jobs.arraySize).Select(i => jobs.GetArrayElementAtIndex(i)).Count(e => e.FindPropertyRelative("ship").intValue == TYPE &&
            e.FindPropertyRelative("job").intValue == (int)FleetJob.Anchor) == 1, "fleet job");
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        foreach (var (path, group, address) in new[] { (VIEW, "UnderworldUnitViews", "KandosiiShipView"), (PREVIEW, "UnderworldUnitViews", "KandosiiReinforcementView"),
            (WRECK, "UnderworldUnitViews", "KandosiiWreckView"), (DATA, "Data", "KandosiiShipData"), (ICON, "SharedIcons", ICON) })
        {
            var entry = settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(path));
            Expect(entry != null && entry.parentGroup.Name == group && entry.address == address, "addressable " + address);
        }

        string summary = $"{_checks} checks; size {bounds.size:F1}; hull {data.Hull:F0}, shields {data.Shields:F0}; {damage:F1} x {data.WeaponDamageMultiplier} = " +
                         $"{damage * data.WeaponDamageMultiplier:F0} damage/s; radar {radar}; roles {data.Roles}; price {unit.Price}, build {unit.BuildTime} s, level {unit.AvailableLevel}";
        return _failures.Count == 0 ? "ALL CHECKS PASSED: " + summary : "FAILURES: " + string.Join("; ", _failures) + " | " + summary;
    }

    private static void Expect(bool ok, string name)
    {
        _checks++;
        if (!ok) _failures.Add(name);
    }

    private static Object[] Refs(Object target, string field)
    {
        SerializedProperty property = new SerializedObject(target).FindProperty(field);
        return Enumerable.Range(0, property.arraySize).Select(i => property.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
    }

    private static SerializedProperty Row(string path, string list, int key)
    {
        SerializedProperty rows = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(path)).FindProperty(list);
        return Enumerable.Range(0, rows.arraySize).Select(i => rows.GetArrayElementAtIndex(i)).FirstOrDefault(r => r.FindPropertyRelative("key").intValue == key);
    }
}
