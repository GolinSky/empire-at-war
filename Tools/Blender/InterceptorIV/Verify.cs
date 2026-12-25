using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Editor;
using EmpireAtWar.Editor.AI;
using EmpireAtWar.Editor.Rendering;
using EmpireAtWar.Editor.Ship;
using EmpireAtWar.Game.Content;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>Read-only audit of the saved Interceptor IV assets and registrations. Entry: InterceptorIVVerify.Run.</summary>
public static class InterceptorIVVerify
{
    private const string VIEW = "Assets/Prefabs/Models/Ships/Underworld/View/InterceptorIVShipView.prefab";
    private const string DATA = "Assets/Settings/Data/Ship/Underworld/InterceptorIVShipData.asset";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/InterceptorIVReinforcementView.prefab";
    private const string WRECK = "Assets/Prefabs/Models/Wrecks/InterceptorIVWreckView.prefab";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/ShipIcon/Underworld/InterceptorIVIcon.png";
    private const int SHIP_TYPE = (int)KnownShips.INTERCEPTOR_IV;

    public static string Run()
    {
        var failures = new List<string>();
        void Expect(bool condition, string message) { if (!condition) failures.Add(message); }

        GameObject view = AssetDatabase.LoadAssetAtPath<GameObject>(VIEW);
        var data = AssetDatabase.LoadAssetAtPath<ShipData>(DATA);
        var weaponsData = AssetDatabase.LoadAssetAtPath<WeaponsData>("Assets/Settings/Data/Models/Weapon/WeaponsData.asset");
        MonoBehaviour Find(string type) => view.GetComponentsInChildren<MonoBehaviour>(true).Single(c => c.GetType().Name == type);
        Expect(view.GetComponentsInChildren<Component>(true).All(c => c != null), "missing script");
        Expect(view.transform.localScale == Vector3.one, "root scale");

        HardPoint[] points = view.GetComponentsInChildren<HardPoint>(true);
        WeaponHardPoint[] weapons = points.OfType<WeaponHardPoint>().ToArray();
        List<Object> units = Refs(Find("HealthComponent"), "<ShipUnits>k__BackingField");
        List<Object> injectables = Refs(Find("EntityBindings"), "<Injectables>k__BackingField");
        Expect(points.Length == 13 && units.Count == 13 && points.All(units.Contains), "ShipUnits != every hardpoint");
        Expect(points.All(injectables.Contains) && injectables.All(o => o != null) && injectables.Distinct().Count() == injectables.Count, "Injectables");
        Expect(points.All(p => units.IndexOf(p) == p.Id), "hardpoint ids follow ShipUnits order");
        Expect(points.All(p => p.HealthOverride == 0f && p.HealthWeight > 0f && p.UnlockLevel == 1), "hardpoint health settings");
        Expect(points.Count(p => p.HardPointType == HardPointType.Engines) == 1 &&
               points.Count(p => p.HardPointType == HardPointType.ShieldGenerator) == 1, "engine and shield generator");
        Expect(Refs(Find("WeaponComponent"), "hardPoints").ToHashSet().SetEquals(weapons), "WeaponComponent mounts");
        Expect(weapons.Count(w => w.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumQuadTurbolaser")) == 4 &&
               weapons.Count(w => w.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumDualMissileLauncher")) == 2 &&
               weapons.Count(w => w.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("MediumDualLaser")) == 2 &&
               weapons.Count(w => w.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense")) == 2 && weapons.Length == 10, "weapon types");
        HardPoint[] defense = units.Skip(11).Cast<HardPoint>().ToArray();
        Expect(defense.Select(p => p.name).SequenceEqual(new[] { "PointDefenseLeft", "PointDefenseRight" }) &&
               defense.Cast<WeaponHardPoint>().All(w => w.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense") && w.MinYaw == -180f && w.MaxYaw == 180f) &&
               Vector3.Distance(Vector3.Scale(defense[0].transform.position, new Vector3(-1f, 1f, 1f)), defense[1].transform.position) < 0.01f,
            "point defense pair: last two health units, full circle, mirrored");
        Transform[] anchors = points.Select(p => (Transform)new SerializedObject(p).FindProperty("destroyedVfxAnchor").objectReferenceValue).ToArray();
        Expect(anchors.All(a => a != null && a.IsChildOf(view.transform)) && anchors.Distinct().Count() == 13, "destruction anchors");

        // The hangar: one hardpoint, health unit 10, launching below the hull.
        var hangar = view.GetComponent<EntityBindings>().Hangar;
        Expect(hangar != null && view.GetComponentsInChildren<HangarComponent>(true).Length == 1, "hangar binding");
        var hangarConfig = new SerializedObject(hangar);
        var hangarPoint = (HardPoint)hangarConfig.FindProperty("hangarHardPoint").objectReferenceValue;
        var launchPoint = (Transform)hangarConfig.FindProperty("launchPoint").objectReferenceValue;
        Expect(units[10] == hangarPoint && points.Single(p => p.HardPointType == HardPointType.Hangar) == hangarPoint, "hangar hardpoint is health unit 10");
        Expect(launchPoint.IsChildOf(view.transform) && launchPoint.position.y < hangarPoint.transform.position.y, "launch point below the bay");
        Expect(hangarConfig.FindProperty("bayHardPoints").arraySize == 0 && hangarConfig.FindProperty("bayLaunchPoints").arraySize == 0, "one shared bay");
        var roster4 = AssetDatabase.LoadAssetAtPath<EmpireAtWar.Battle.Economy.FactionDefinition>("Assets/Settings/Data/Factions/Underworld/UnderworldFaction.asset");
        Expect(data.HangarBays.Select(b => (b.SquadronType, b.Reserve, b.MaxActive)).SequenceEqual(new[]
            { (KnownSquadrons.ASSAULT_FIGHTER, 4, 1), (KnownSquadrons.STAR_VIPER, 2, 1) }) && data.HangarBays.All(b => roster4.Squadrons.ContainsKey(b.SquadronType)), "hangar bays");
        Expect(HangarCapacity.MaxLaunched(data) == 2 && data.HangarInitialDelay == 4f && data.HangarLaunchInterval == 1f, "hangar cap and timers");
        Expect(data.Roles.HasFlag(UnitRole.Carrier), "carrier role");
        Expect(data.WeaponLoadout.Select(e => (e.WeaponType, e.Count))
            .SequenceEqual(WeaponLoadoutBaker.DeriveLoadout(view).Select(e => (e.WeaponType, e.Count))), "baked loadout");

        // Frigate caliber rule and radar reach, as WeaponTaxonomyTests checks them.
        Expect(weapons.All(w => weaponsData.GetDefinition(w.WeaponType).Family != EmpireAtWar.Editor.EditorWeaponCatalog.Family("Turbolaser") ||
                                weaponsData.GetDefinition(w.WeaponType).Caliber != WeaponCaliber.Heavy), "heavy turbolaser on a frigate");
        Expect(data.Range >= weapons.Max(w => weaponsData.GetProfile(w.WeaponType).Range), "radar shorter than the longest gun");

        MeshRenderer[] hull = view.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.enabled &&
            r.GetComponent<Shield>() == null && !ShipEngineGlowSetup.UsesEngineGlow(r)).ToArray();
        Bounds bounds = hull.Select(r => r.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; });
        Expect(Mathf.Abs(bounds.size.z - 78f) < 0.05f, "hull length " + bounds.size.z);
        Expect(points.Where(p => p.HardPointType == HardPointType.Engines).All(p => p.transform.position.z < -25f) &&
               weapons.Single(w => w.name == "MissileLauncher").transform.position.z > 25f, "bow +Z");
        // Point defense reaches 300 units, so its target stands closer.
        foreach (WeaponHardPoint mount in weapons)
            Expect(WeaponTargetSelector.TryCalculateAim(Vector3.forward * (mount.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense") ? 200f : 300f),
                mount.Position, mount.transform.parent.rotation,
                weaponsData.GetProfile(mount.WeaponType).Range, mount.MinYaw, mount.MaxYaw, out _, out _), mount.name + " cannot fire ahead");
        List<Object> fog = Refs(Find("FogVisibilityComponent"), "renderers");
        Expect(view.GetComponentsInChildren<Renderer>(true).Where(r => !(r is SpriteRenderer)).All(fog.Contains) && fog.All(o => o != null), "fog list");
        MonoBehaviour state = Find("UnitRenderStateComponent");
        Expect(Refs(state, "meshRenderers").ToHashSet().SetEquals(ShipLitSetupTool.TeamColoredRenderers(view)), "team colored renderers");
        MeshRenderer[] lights = UnitLightsSetup.LightRenderers(view);
        Expect(lights.Length == 1 && Refs(state, "lightRenderers").SequenceEqual(lights) &&
               UnitLightsHullPairing.FindPairedHull(lights[0], UnitLightsHullPairing.HullRenderers(view)) != null, "window light pairing");
        Expect(new SerializedObject(Find("ShipMoveComponent")).FindProperty("enginePlumes").arraySize == 4, "plumes");
        Expect(hull.All(r => !r.name.Contains("Blast") && !r.name.Contains("Collision") && r.name != "shadow"), "helper meshes");

        foreach (string path in new[] { VIEW, PREVIEW, WRECK, DATA })
        {
            string[] donor = AssetDatabase.GetDependencies(path, true).Where(p => p.Contains("CD273")).ToArray();
            Expect(donor.Length == 0, path + " depends on " + string.Join(",", donor));
        }

        Expect(data.ShipClass == ShipClass.Frigate && data.Hull == 6000f && data.Shields == 2500f && data.Speed == 45f && data.WeaponDamageMultiplier == 1.5f, "class, hull, shields, speed, damage multiplier");
        Expect(data.Abilities.SequenceEqual(new[] { EmpireAtWar.Editor.EditorAbilityCatalog.Ability("FullSalvo") }), "abilities");
        Expect(AssetDatabase.GUIDToAssetPath(data.Wreck.PrefabKey) == WRECK, "wreck");

        Expect(AssetDatabase.GetAssetPath(new SerializedObject(data).FindProperty("shieldRegenTiers").objectReferenceValue) ==
               "Assets/Settings/Data/Ship/Underworld/UnderworldShipShieldRegenTiersData.asset", "shield regeneration tiers");
        SerializedProperty jobs = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(
            "Assets/Settings/Data/AI/FleetJobs/UnderworldFleetJobs.asset")).FindProperty("entries");
        SerializedProperty[] jobRows = Enumerable.Range(0, jobs.arraySize).Select(jobs.GetArrayElementAtIndex)
            .Where(row => row.FindPropertyRelative("ship").intValue == SHIP_TYPE).ToArray();
        Expect(jobRows.Length == 2 && jobRows[0].FindPropertyRelative("job").intValue == 3 &&
               jobRows[0].FindPropertyRelative("grade").intValue == 2 && jobRows[1].FindPropertyRelative("job").intValue == 4 &&
               jobRows[1].FindPropertyRelative("grade").intValue == 3, "fleet jobs Line / Cheap and Artillery / LastResort");

        foreach (string path in new[] { "Assets/Art/Materials/Models/UnderworldShips/InterceptorIV/InterceptorIV_Hull.mat",
                     "Assets/Art/Materials/Wrecks/Underworld/InterceptorIV/InterceptorIV_Hull_Wreck.mat" })
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            Expect(material.GetTexture("_OcclusionMap") != null && material.GetTexture("_OcclusionMap").name == "InterceptorIV_Hull_AO" &&
                   material.GetFloat("_OcclusionUV") == 1f, "AO map on " + path);
        }

        // Highest hulls must clear every ship at another height (ShipHeightTierTests).
        foreach (string guid in AssetDatabase.FindAssets("t:ShipData"))
        {
            var other = AssetDatabase.LoadAssetAtPath<ShipData>(AssetDatabase.GUIDToAssetPath(guid));
            if (other.Height == data.Height || other.name is "ViscountDreadnoughtShipData" or "DiamondShipData" or "WavecrestShipData") continue;
            Expect(other.Height + other.HullTop < data.Height + data.HullBottom || other.Height + other.HullBottom > data.Height + data.HullTop,
                "height span overlaps " + other.name);
        }

        var settings = AddressableAssetSettingsDefaultObject.Settings;
        foreach (var (path, group, address) in new[]
                 {
                     (VIEW, "UnderworldUnitViews", "InterceptorIVShipView"), (PREVIEW, "UnderworldUnitViews", "InterceptorIVReinforcementView"),
                     (WRECK, "UnderworldUnitViews", "InterceptorIVWreckView"), (DATA, "Data", "InterceptorIVShipData"), (ICON, "SharedIcons", ICON)
                 })
        {
            var entry = settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(path));
            Expect(entry != null && entry.parentGroup.Name == group && entry.address == address, "addressable " + path);
        }

        string Guid(string path) => AssetDatabase.AssetPathToGUID(path);
        string Yaml(string path) => File.ReadAllText("Assets/Settings/" + path).Replace("\r", "");
        var icon = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
        SerializedProperty Row(string path, string array, object key)
        {
            SerializedProperty rows = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Settings/" + path)).FindProperty(array);
            return Enumerable.Range(0, rows.arraySize).Select(rows.GetArrayElementAtIndex).Single(r => key is int n
                ? r.FindPropertyRelative("key").intValue == n : r.FindPropertyRelative("key").stringValue == (string)key).FindPropertyRelative("value");
        }
        Expect(Row("Data/Ship/Shared/ShipsData.asset", "shipsData.keyValue", SHIP_TYPE).FindPropertyRelative("m_AssetGUID").stringValue == Guid(DATA), "ShipsData");
        Expect(Row("AssetMappingData.asset", "assetMappings.keyValue", "InterceptorIVShipView").FindPropertyRelative("m_AssetGUID").stringValue == Guid(VIEW) &&
               Row("AssetMappingData.asset", "assetMappings.keyValue", "InterceptorIVShipData").FindPropertyRelative("m_AssetGUID").stringValue == Guid(DATA), "AssetMappingData");
        Expect(Row("Data/Reinforcement/ReinforcementData.asset", "spawnShipWrapper.keyValue", SHIP_TYPE).FindPropertyRelative("m_AssetGUID").stringValue == Guid(PREVIEW), "ReinforcementData");
        Expect(icon != null && Row("Data/Models/ShipUi/ShipUiData.asset", "shipIconWrapper.keyValue", SHIP_TYPE).objectReferenceValue == icon, "ShipUiData");
        Expect(Yaml("Data/Tooltip/TooltipIconData.asset").Contains("key: " + Guid(ICON) + ":21300000"), "TooltipIconData");
        Row("Data/Models/Audio/ShipSfxData.asset", "ships.keyValue", SHIP_TYPE);
        Row("Data/Models/Audio/ShipSfxData.asset", "shipVoices.keyValue", SHIP_TYPE);
        SerializedProperty roster = Row("Data/Factions/Underworld/UnderworldFaction.asset", "ships.keyValue", SHIP_TYPE);
        int Value(string name) => roster.FindPropertyRelative($"<{name}>k__BackingField").intValue;
        Expect(Value("Price") == 2400 && Value("BuildTime") == 22 && Value("UnitCapacity") == 4 && Value("AvailableLevel") == 2 && Value("MaxCount") == 3 &&
               roster.FindPropertyRelative("<Icon>k__BackingField").objectReferenceValue == icon, "roster row");

        return $"size={bounds.size} span={data.HullBottom:F1}..{data.HullTop:F1} radius={data.NavigationRadius:F1} roles={data.Roles} " +
               $"damage/s={ShipRoleRules.TotalDamage(data, weaponsData):F1} x{data.WeaponDamageMultiplier} = {ShipRoleRules.TotalDamage(data, weaponsData) * data.WeaponDamageMultiplier:F1} " +
               string.Join(" ", points.Select(p => $"{p.Id}:{p.name}{p.transform.position:F1}")) + "\n" +
               (failures.Count == 0 ? "ALL CHECKS PASSED" : "FAILURES:\n  " + string.Join("\n  ", failures));
    }

    private static List<Object> Refs(Object target, string field)
    {
        SerializedProperty property = new SerializedObject(target).FindProperty(field);
        return Enumerable.Range(0, property.arraySize).Select(i => property.GetArrayElementAtIndex(i).objectReferenceValue).ToList();
    }
}
