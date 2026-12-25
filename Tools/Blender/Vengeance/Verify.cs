using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Editor;
using EmpireAtWar.Editor.AI;
using EmpireAtWar.Editor.Rendering;
using EmpireAtWar.Game.Content;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>Read-only checks of the saved Vengeance assets and registrations. Throws on the first list of failures.</summary>
public static class VerifyVengeance
{
    const string VIEW = "Assets/Prefabs/Models/Ships/Underworld/View/VengeanceShipView.prefab";
    const string DATA = "Assets/Settings/Data/Ship/Underworld/VengeanceShipData.asset";
    const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/VengeanceReinforcementView.prefab";
    const string WRECK = "Assets/Prefabs/Models/Wrecks/VengeanceWreckView.prefab";
    const string WRECK_DATA = "Assets/Settings/Data/Models/Wrecks/Underworld/VengeanceWreckData.asset";
    const string ICON = "Assets/Art/Textures/Ui/Icons/ShipIcon/Underworld/VengeanceIcon.png";
    static readonly List<string> _failures = new List<string>();
    static readonly StringBuilder _report = new StringBuilder();

    static void Check(bool valid, string message) { if (!valid) _failures.Add(message); }

    public static string Main()
    {
        _failures.Clear();
        var root = AssetDatabase.LoadAssetAtPath<GameObject>(VIEW);
        var data = AssetDatabase.LoadAssetAtPath<ShipData>(DATA);
        var weaponsData = AssetDatabase.LoadAssetAtPath<WeaponsData>("Assets/Settings/Data/Models/Weapon/WeaponsData.asset");

        HardPoint[] points = root.GetComponentsInChildren<HardPoint>(true);
        var units = root.GetComponentInChildren<HealthComponent>(true).ShipUnits;
        var bindings = root.GetComponent<EntityBindings>();
        Check(points.Length == 9 && units.Count == 9 && points.All(units.Contains), "Every hardpoint is a health unit");
        Check(units.Select(p => p.Id).SequenceEqual(Enumerable.Range(0, 9)), "Ids follow ShipUnits order");
        Check(points.All(p => bindings.Injectables.Contains(p)), "Every hardpoint is injected");
        Check(bindings.Injectables.All(o => o != null), "No empty injectable");
        Check(points.Count(p => p.HardPointType == HardPointType.Engines) == 1 && points.All(p => p.HardPointType != HardPointType.ShieldGenerator), "One engine, no shield generator");
        Check(points.All(p => p.HealthOverride == 0f && p.HealthWeight == 1f), "Budget health");
        WeaponHardPoint[] weapons = points.OfType<WeaponHardPoint>().ToArray();
        Check(weapons.Count(w => w.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyQuadMassDriver")) == 2 && weapons.Count(w => w.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("DualHeavyTurboLaser")) == 2 &&
              weapons.Count(w => w.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumQuadTurbolaser")) == 4 && weapons.Length == 8, "Weapons");
        Check(units[4].HardPointType == HardPointType.Engines, "Engines keep index 4");
        var fired = References(new SerializedObject(root.GetComponentInChildren<WeaponComponent>(true)).FindProperty("hardPoints"));
        Check(fired.Length == 8 && weapons.All(fired.Contains), "Every weapon fires");
        Check(points.Select(p => new SerializedObject(p).FindProperty("destroyedVfxAnchor").objectReferenceValue).Distinct().Count(a => a != null) == 9, "Own wreck fire anchors");
        foreach (WeaponHardPoint weapon in weapons)
            Check(new SerializedObject(weapon).FindProperty("mainBattery").boolValue == (weapon.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyQuadMassDriver")), "Main battery " + weapon.name);
        foreach (HardPoint point in units)
        {
            Vector3 p = root.transform.InverseTransformPoint(point.transform.position);
            _report.AppendLine($"  {point.Id} {point.name} {point.HardPointType} {(point as WeaponHardPoint)?.WeaponType} at {p.ToString("F1")}" +
                (point is WeaponHardPoint w ? $" yaw {new SerializedObject(w).FindProperty("yAxisRange.<Min>k__BackingField").floatValue}..{new SerializedObject(w).FindProperty("yAxisRange.<Max>k__BackingField").floatValue}" : ""));
        }
        Check(string.Join(",", WeaponLoadoutBaker.DeriveLoadout(root).Select(e => (int)e.WeaponType + "x" + e.Count)) ==
              string.Join(",", data.WeaponLoadout.Select(e => (int)e.WeaponType + "x" + e.Count)), "Baked loadout");
        float dps = data.WeaponLoadout.Sum(e => { WeaponProfile w = weaponsData.GetProfile(e.WeaponType); return e.Count * w.Damage * w.ShotsPerSalvo / w.Reload; }) * data.WeaponDamageMultiplier;
        Check(data.WeaponDamageMultiplier == 1.7f && dps >= 900f && dps <= 1000f, "Damage per second 900-1,000");
        foreach (WeaponLoadoutEntry e in data.WeaponLoadout) _report.AppendLine($"  {e.WeaponType} damage per shot {weaponsData.GetProfile(e.WeaponType).Damage * data.WeaponDamageMultiplier:0.#}");
        float reach = data.WeaponLoadout.Max(e => weaponsData.GetProfile(e.WeaponType).Range);
        float shots = data.WeaponLoadout.Sum(e => { WeaponProfile w = weaponsData.GetProfile(e.WeaponType); return e.Count * w.ShotsPerSalvo * 60f / w.Reload; });
        _report.AppendLine($"  shots per minute {shots:0.#}");
        foreach (float yaw in new[] { 0f, 15f, 45f, 90f, 135f, 180f })
            _report.AppendLine($"  guns bearing at yaw {yaw}: {weapons.Count(w => Bears(w, yaw))} / {weapons.Count(w => Bears(w, -yaw))}");
        _report.AppendLine($"  damage/s {dps:0.#}; weapon ranges {string.Join("/", data.WeaponLoadout.Select(e => weaponsData.GetProfile(e.WeaponType).Range))}; radar {data.Range}");
        Check(data.Range >= reach, "Radar reaches the longest weapon");

        Check(data.ShipClass == ShipClass.Cruiser && data.Hull == 22100f && data.Shields == 0f && data.Speed == 45f, "Plan stats");
        Check(data.ShieldRegenerateValue == 0f, "No regeneration without shields");
        Check(AssetDatabase.GetAssetPath(new SerializedObject(data).FindProperty("shieldRegenTiers").objectReferenceValue) ==
              "Assets/Settings/Data/Ship/Underworld/UnderworldShipShieldRegenTiersData.asset", "Faction shield regen tiers");
        Check(data.Abilities.SequenceEqual(new[] { EmpireAtWar.Editor.EditorAbilityCatalog.Ability("Cloak") }), "Cloak");
        Check(data.HangarBays.Count == 0 && bindings.Hangar == null, "No hangar");
        Check(data.Roles != UnitRole.None, "Roles");
        Check(bindings.Cloak != null && !bindings.Injectables.Contains(bindings.Cloak), "Cloak binding");
        var cloak = new SerializedObject(bindings.Cloak);
        Check(References(cloak.FindProperty("hullRenderers")).All(o => o != null) && cloak.FindProperty("shieldRenderer").objectReferenceValue != null &&
              cloak.FindProperty("cloakMaterial").objectReferenceValue != null, "Cloak references");
        Check(root.GetComponentsInChildren<Shield>(true).Single().GetComponent<MeshRenderer>().enabled == false, "Shield shell starts hidden");

        MeshRenderer hull = root.GetComponentsInChildren<MeshRenderer>(true).Single(r => r.name == "Vengeance_BaseMesh");
        MeshRenderer light = root.GetComponentsInChildren<MeshRenderer>(true).Single(r => r.name == "Vengeance_lighting");
        Bounds size = Measure(root, hull);
        _report.AppendLine($"  hull length {size.size.z:0.00}, width {size.size.x:0.00}, height {size.size.y:0.00}, center {size.center}");
        Check(Mathf.Abs(size.size.z - 44.36f) < 0.05f && root.transform.localScale == Vector3.one, "Hull length");
        var state = new SerializedObject(root.GetComponent<UnitRenderStateComponent>());
        Check(References(state.FindProperty("meshRenderers")).ToHashSet().SetEquals(ShipLitSetupTool.TeamColoredRenderers(root)), "Render state list");
        Check(References(state.FindProperty("lightRenderers")).SequenceEqual(new Object[] { light }), "Light list");
        Check(UnitLightsHullPairing.FindPairedHull(light, UnitLightsHullPairing.HullRenderers(root)) == hull, "Light shares the hull space");
        Check(light.sharedMaterial.GetFloat("_HullDamageMarkScale") == hull.sharedMaterial.GetFloat("_HullDamageMarkScale"), "Mark scale");
        var fog = References(new SerializedObject(root.GetComponent<FogVisibilityComponent>()).FindProperty("renderers"));
        var plumes = References(new SerializedObject(root.GetComponent<ShipMoveComponent>()).FindProperty("enginePlumes"));
        Check(fog.All(o => o != null) && plumes.Length == 3 && plumes.All(fog.Contains) && fog.Contains(hull) && fog.Contains(light), "Fog and plumes");
        foreach (TrailRenderer plume in plumes) _report.AppendLine($"  plume {root.transform.InverseTransformPoint(plume.transform.position).ToString("F1")} width {plume.widthMultiplier:0.0}");
        Check(References(new SerializedObject(root.GetComponent<Ship>()).FindProperty("explosionHullRenderers")).SequenceEqual(new Object[] { hull }), "Explosion hull");
        var outline = ShipVisionHullBaker.MeasureHull(root);
        Check(outline.Length == data.VisionHull.Count && outline.Zip(data.VisionHull, (a, b) => (a - b).magnitude).All(d => d < 0.001f), "Vision hull");
        object[] arguments = { root, data.BodyRotationMaxAngle, null };
        var banked = (Bounds)typeof(ShipHullHeightBaker).GetMethod("MeasureHull", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, arguments);
        _report.AppendLine($"  hull heights baked {data.HullBottom:0.00}..{data.HullTop:0.00}, tool {banked.min.y:0.00}..{banked.max.y:0.00}");
        Check(Mathf.Abs(banked.min.y - data.HullBottom) < 0.05f && Mathf.Abs(banked.max.y - data.HullTop) < 0.05f, "Hull heights");
        foreach (string guid in AssetDatabase.FindAssets("t:ShipData", new[] { "Assets/Settings/Data/Ship" }))
        {
            var other = AssetDatabase.LoadAssetAtPath<ShipData>(AssetDatabase.GUIDToAssetPath(guid));
            if (other.Height == data.Height) continue;
            if (other.Height + other.HullBottom < data.Height + data.HullTop && data.Height + data.HullBottom < other.Height + other.HullTop)
                _report.AppendLine($"  height band crosses {other.name} ({other.Height + other.HullBottom:0.0}..{other.Height + other.HullTop:0.0})");
        }

        // Registrations.
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        foreach (var (path, group, address) in new[] { (VIEW, "UnderworldUnitViews", "VengeanceShipView"), (WRECK, "UnderworldUnitViews", "VengeanceWreckView"),
                     (PREVIEW, "UnderworldUnitViews", "VengeanceReinforcementView"), (DATA, "Data", "VengeanceShipData"), (ICON, "SharedIcons", ICON) })
        {
            var entry = settings.FindAssetEntry(Guid(path));
            Check(entry != null && entry.parentGroup.Name == group && entry.address == address, "Addressable " + path);
        }
        Check(AssetDatabase.LoadAssetAtPath<ShipsData>("Assets/Settings/Data/Ship/Shared/ShipsData.asset").GetShipDataPath(KnownShips.VENGEANCE) == Guid(DATA), "ShipsData");
        Check(AssetDatabase.GetAssetPath(WeaponLoadoutBaker.LoadShipView(data)) == VIEW, "AssetMapping view");
        Check(ShipReinforcementPreviewSync.GetPreviewPath(KnownShips.VENGEANCE) == PREVIEW, "Preview mapping");
        var preview = AssetDatabase.LoadAssetAtPath<GameObject>(PREVIEW);
        Check(ShipReinforcementPreviewSync.IsMatch(ShipReinforcementPreviewSync.MeasureModel(preview.transform),
            ShipReinforcementPreviewSync.MeasureModel(root.transform)), "Preview size");
        var icon = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
        var faction = AssetDatabase.LoadAssetAtPath<FactionDefinition>("Assets/Settings/Data/Factions/Underworld/UnderworldFaction.asset");
        Check(faction.Ships.TryGetValue(KnownShips.VENGEANCE, out FactionData unit), "Faction row");
        Check(unit.Price == 4800 && unit.BuildTime == 29 && unit.UnitCapacity == 4 && unit.Icon == icon && !unit.IsHero && !unit.IsUnique, "Faction values");
        _report.AppendLine($"  roster: level {unit.AvailableLevel}, max {unit.MaxCount}, roles {data.Roles}");
        Check(AssetDatabase.LoadAssetAtPath<EmpireAtWar.Ui.Hud.ShipSelection.ShipUiData>("Assets/Settings/Data/Models/ShipUi/ShipUiData.asset").GetShipIcon(KnownShips.VENGEANCE) == icon, "Ship icon");
        var tooltips = new SerializedObject(AssetDatabase.LoadMainAssetAtPath("Assets/Settings/Data/Tooltip/TooltipIconData.asset")).FindProperty("icons");
        Check(Enumerable.Range(0, tooltips.arraySize).Count(i => tooltips.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue == unit.IconKey &&
            tooltips.GetArrayElementAtIndex(i).FindPropertyRelative("sprite").objectReferenceValue == icon) == 1, "Tooltip icon");
        foreach (string registry in new[] { "Assets/Settings/Data/Models/Audio/ShipSfxData.asset|ships.keyValue", "Assets/Settings/Data/Factions/Underworld/UnderworldFaction.asset|ships.keyValue",
                     "Assets/Settings/Data/Ship/Shared/ShipsData.asset|shipsData.keyValue", "Assets/Settings/Data/Reinforcement/ReinforcementData.asset|spawnShipWrapper.keyValue",
                     "Assets/Settings/Data/Models/ShipUi/ShipUiData.asset|shipIconWrapper.keyValue" })
        {
            string[] parts = registry.Split('|');
            var rows = new SerializedObject(AssetDatabase.LoadMainAssetAtPath(parts[0])).FindProperty(parts[1]);
            Check(Enumerable.Range(0, rows.arraySize).Count(i => rows.GetArrayElementAtIndex(i).FindPropertyRelative("key").intValue == 402) == 1, "One row in " + registry);
        }
        Check(data.Wreck != null && AssetDatabase.GetAssetPath(data.Wreck) == WRECK_DATA && AssetDatabase.GUIDToAssetPath(data.Wreck.PrefabKey) == WRECK, "Wreck chain");

        foreach (string material in new[] { "Models/UnderworldShips/Vengeance/Vengeance_Hull", "Wrecks/Underworld/Vengeance/Vengeance_Hull_Wreck" })
        {
            var baked = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/" + material + ".mat");
            Check(baked.GetTexture("_OcclusionMap") != null && baked.GetTexture("_OcclusionMap").name == "Vengeance_Hull_AO" && baked.GetFloat("_OcclusionUV") == 1f, "AO on " + material);
        }
        Check(hull.GetComponent<MeshFilter>().sharedMesh.uv2.Length == hull.GetComponent<MeshFilter>().sharedMesh.vertexCount, "UV2 for the AO map");
        var voices = new SerializedObject(AssetDatabase.LoadMainAssetAtPath("Assets/Settings/Data/Models/Audio/ShipSfxData.asset")).FindProperty("shipVoices.keyValue");
        Check(Enumerable.Range(0, voices.arraySize).Count(i => voices.GetArrayElementAtIndex(i).FindPropertyRelative("key").intValue == 402) == 1, "Own voices");
        var jobs = new SerializedObject(AssetDatabase.LoadMainAssetAtPath("Assets/Settings/Data/AI/FleetJobs/UnderworldFleetJobs.asset")).FindProperty("entries");
        Check(string.Join(",", Enumerable.Range(0, jobs.arraySize).Select(i => jobs.GetArrayElementAtIndex(i)).Where(e => e.FindPropertyRelative("ship").intValue == 402)
            .Select(e => e.FindPropertyRelative("job").intValue + ":" + e.FindPropertyRelative("grade").intValue)) == "3:0,0:3", "Fleet jobs");

        // Donor and missing references.
        foreach (string path in new[] { VIEW, PREVIEW, WRECK, DATA, WRECK_DATA })
        {
            foreach (string dependency in AssetDatabase.GetDependencies(path, true))
                Check(!dependency.Contains("StealthCorvette") && !dependency.Contains("Arquitens"), path + " depends on donor " + dependency);
            foreach (Component component in (AssetDatabase.LoadMainAssetAtPath(path) as GameObject)?.GetComponentsInChildren<Component>(true) ?? new Component[0])
            {
                if (component == null) { Check(false, path + ": missing script"); continue; }
                SerializedProperty property = new SerializedObject(component).GetIterator();
                while (property.NextVisible(true))
                    if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue == null && property.objectReferenceInstanceIDValue != 0)
                        Check(false, $"{path}/{component.GetType().Name}/{property.propertyPath} is missing");
            }
        }
        var settingsPath = AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets("t:HardPointHealthSettings").Single());
        float[] health = AssetDatabase.LoadAssetAtPath<HardPointHealthSettings>(settingsPath).CreateBudget().Calculate(data.Hull, data.ShipClass,
            units.Select(p => new HardPointModel(p.HardPointType, p.Id, p.UnlockLevel, healthWeight: p.HealthWeight)).ToArray());
        _report.AppendLine("  hardpoint health " + string.Join(", ", health.Select((h, i) => units[i].name + " " + h.ToString("0"))) + $"; total {health.Sum():0}");
        Check(health.All(h => h > 0f), "Hardpoint health");
        // AI: the strength mark and matchup stay finite at 0 shields.
        var matrix = AssetDatabase.LoadAssetAtPath<DamageMatrixData>("Assets/Settings/Data/Models/Weapon/DamageMatrixData.asset");
        foreach (string path in new[] { DATA, "Assets/Settings/Data/Ship/Republic/ArquitensShipData.asset", "Assets/Settings/Data/Ship/Empire/GladiatorShipData.asset" })
        {
            var ship = AssetDatabase.LoadAssetAtPath<ShipData>(path);
            UnitStrengthMark mark = UnitStrengthMark.From(UnitCombatProfileFactory.Create(ship.ShipClass, ship.Hull, ship.Shields, ship.WeaponLoadout, weaponsData, matrix,
                Array.Empty<UnitCombatProfile>(), shieldRegen: ship.ShieldRegenerateValue / ship.ShieldRegenerateDelay, speed: ship.Speed,
                unitDamageMultiplier: ship.WeaponDamageMultiplier));
            _report.AppendLine($"  AI mark {ship.name}: offense {mark.Offense:0}, defense {mark.Defense:0}, durability {mark.MaxDurability:0}, half hull share {mark.LiveShare(ship.Hull / 2, 0, 1):0.00}, regen/s {ship.ShieldRegenerateValue / ship.ShieldRegenerateDelay:0.#}");
            Check(mark.Defense > 0f && !float.IsNaN(mark.Defense) && !float.IsInfinity(mark.Offense), "AI mark " + ship.name);
        }
        if (_failures.Count > 0) throw new InvalidOperationException(string.Join("\n", _failures) + "\n" + _report);
        return "All checks passed\n" + _report;
    }

    static bool Bears(WeaponHardPoint weapon, float yaw)
    {
        var config = new SerializedObject(weapon);
        return yaw >= config.FindProperty("yAxisRange.<Min>k__BackingField").floatValue && yaw <= config.FindProperty("yAxisRange.<Max>k__BackingField").floatValue;
    }
    static string Guid(string path) => AssetDatabase.AssetPathToGUID(path);
    static Object[] References(SerializedProperty array) => Enumerable.Range(0, array.arraySize).Select(i => array.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
    static Bounds Measure(GameObject root, MeshRenderer renderer)
    {
        Vector3[] points = renderer.GetComponent<MeshFilter>().sharedMesh.vertices.Select(v => root.transform.InverseTransformPoint(renderer.transform.TransformPoint(v))).ToArray();
        var bounds = new Bounds(points[0], Vector3.zero);
        foreach (Vector3 point in points) bounds.Encapsulate(point);
        return bounds;
    }
}
