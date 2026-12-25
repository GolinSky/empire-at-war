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
using EmpireAtWar.Editor.Rendering;
using EmpireAtWar.Editor.Ship;
using EmpireAtWar.Game.Content;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>Read-only audit of the saved Keldabe assets and registrations: --entry KeldabeVerify.Run.</summary>
public static class KeldabeVerify
{
    private const int TYPE = 404;
    private const string VIEW = "Assets/Prefabs/Models/Ships/Underworld/View/KeldabeShipView.prefab";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/KeldabeReinforcementView.prefab";
    private const string WRECK = "Assets/Prefabs/Models/Wrecks/KeldabeWreckView.prefab";
    private const string DATA = "Assets/Settings/Data/Ship/Underworld/KeldabeShipData.asset";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/ShipIcon/Underworld/KeldabeIcon.png";
    private static readonly string[] SHARED_WITH_DONOR = { "Separatist", "Bulwark" };

    public static string Run()
    {
        var failures = new List<string>();
        void Expect(bool condition, string message) { if (!condition) failures.Add(message); }

        GameObject view = AssetDatabase.LoadAssetAtPath<GameObject>(VIEW);
        var data = AssetDatabase.LoadAssetAtPath<ShipData>(DATA);
        MonoBehaviour Find(GameObject root, string type) =>
            root.GetComponentsInChildren<MonoBehaviour>(true).Single(c => c.GetType().Name == type);

        HardPoint[] points = view.GetComponentsInChildren<HardPoint>(true);
        WeaponHardPoint[] weapons = points.OfType<WeaponHardPoint>().ToArray();
        Object[] units = Refs(Find(view, "HealthComponent"), "<ShipUnits>k__BackingField");
        Object[] injectables = Refs(Find(view, "EntityBindings"), "<Injectables>k__BackingField");
        Expect(points.Length == 24 && units.Length == 24 && points.All(units.Contains), "ShipUnits != 24 hardpoints");
        Expect(points.All(injectables.Contains) && injectables.All(o => o != null) && injectables.Distinct().Count() == injectables.Length, "Injectables");
        Expect(units.Cast<HardPoint>().Select(p => p.Id).SequenceEqual(Enumerable.Range(0, 24)), "ids follow ShipUnits order");
        Expect(Refs(Find(view, "WeaponComponent"), "hardPoints").SequenceEqual(units.OfType<WeaponHardPoint>()), "WeaponComponent.hardPoints");
        Expect(points.All(p => p.HealthOverride == 0f && p.HealthWeight > 0f && p.UnlockLevel == 1), "health weight/override/unlock");
        Transform[] anchors = points.Select(p => (Transform)new SerializedObject(p).FindProperty("destroyedVfxAnchor").objectReferenceValue).ToArray();
        Expect(anchors.All(a => a != null && a.root == view.transform) && anchors.Distinct().Count() == 24, "destroyed VFX anchors");

        int Weapons(WeaponType type) => weapons.Count(w => w.WeaponType == type);
        Expect(weapons.Length == 20 && Weapons(EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyOctupleTurbolaser")) == 4 && Weapons(EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyDualIonCannon")) == 2 &&
               Weapons(EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("HeavyQuadMassDriver")) == 2 && Weapons(EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("DualHeavyTurboLaser")) == 4 &&
               Weapons(EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense")) == 8, "weapons differ from the plan");
        Expect(points.Count(p => p.HardPointType == HardPointType.Engines) == 2 && points.Count(p => p.HardPointType == HardPointType.ShieldGenerator) == 1, "systems");
        Expect(data.WeaponLoadout.Sum(e => e.Count) == 20 && data.WeaponLoadout.All(e => Weapons(e.WeaponType) == e.Count), "loadout != mounts");
        // Every heavy gun that can fire forward keeps the bow on the target.
        Expect(weapons.All(w => new SerializedObject(w).FindProperty("mainBattery").boolValue ==
            (w.WeaponType != EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense") && w.name != "MassDriver_Stern")), "main battery flags");
        Expect(weapons.Where(w => w.name.EndsWith("Port", StringComparison.Ordinal)).All(w => w.transform.position.x < 0f) &&
               weapons.Where(w => w.name.EndsWith("Starboard", StringComparison.Ordinal)).All(w => w.transform.position.x > 0f), "port/starboard");
        foreach (float bearing in new[] { 0f, 90f, 180f, -90f })
            Expect(weapons.Count(w => Mathf.Abs(Mathf.DeltaAngle(w.transform.parent.localEulerAngles.y, bearing)) <= w.MaxYaw) >= 7, "few weapons bear " + bearing);

        Expect(units.Skip(20).All(u => u is WeaponHardPoint w && w.WeaponType == EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense")), "point defense after the hangar");
        foreach (WeaponHardPoint mount in weapons.Where(w => w.name.EndsWith("Port", StringComparison.Ordinal)))
        {
            Vector3 mirror = weapons.Single(w => w.name == mount.name.Replace("Port", "Starboard")).transform.position;
            Expect(mount.WeaponType != EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PointDefense") || Vector3.Distance(Vector3.Scale(mirror, new Vector3(-1f, 1f, 1f)), mount.transform.position) < 1f, mount.name + " not mirrored");
        }

        var bindings = view.GetComponent<EntityBindings>();
        // Power to Weapons needs the alert lamps SetPowerAbilities places.
        Expect(bindings.WeaponPowerBeacons != null, "alert lamps bound");
        // The hangar: one hardpoint that keeps health unit 19, launching below the keel.
        Expect(bindings.Hangar != null && view.GetComponentsInChildren<HangarComponent>(true).Length == 1, "hangar binding");
        var hangarConfig = new SerializedObject(bindings.Hangar);
        var hangarPoint = (HardPoint)hangarConfig.FindProperty("hangarHardPoint").objectReferenceValue;
        var launchPoint = (Transform)hangarConfig.FindProperty("launchPoint").objectReferenceValue;
        Expect(units[19] == hangarPoint && points.Single(p => p.HardPointType == HardPointType.Hangar) == hangarPoint, "hangar hardpoint is health unit 19");
        Expect(launchPoint.IsChildOf(view.transform) && launchPoint.position.y < hangarPoint.transform.position.y, "launch point below the bay");
        Expect(hangarConfig.FindProperty("bayHardPoints").arraySize == 0 && hangarConfig.FindProperty("bayLaunchPoints").arraySize == 0, "one shared bay");
        var roster4 = AssetDatabase.LoadAssetAtPath<EmpireAtWar.Battle.Economy.FactionDefinition>("Assets/Settings/Data/Factions/Underworld/UnderworldFaction.asset");
        Expect(data.HangarBays.Select(b => (b.SquadronType, b.Reserve, b.MaxActive)).SequenceEqual(new[]
            { (KnownSquadrons.ASSAULT_FIGHTER, 5, 1), (KnownSquadrons.STAR_VIPER, 3, 1), (KnownSquadrons.SKIPRAY_BLASTBOAT, 4, 1) }) &&
               data.HangarBays.All(b => roster4.Squadrons.ContainsKey(b.SquadronType)), "hangar bays");
        Expect(HangarCapacity.MaxLaunched(data) == 3 && data.HangarInitialDelay == 4f && data.HangarLaunchInterval == 1f, "hangar cap and timers");
        Expect(data.Roles.HasFlag(UnitRole.Carrier), "carrier role");
        Expect(view.GetComponentsInChildren<Component>(true).All(c => c != null), "missing script");
        Expect(data.Hull == 48000f && data.Shields == 36000f && data.WeaponDamageMultiplier == 1.8f && data.HeightTier == ShipHeightTier.Low && data.Speed == 30f && data.ShipClass == ShipClass.Capital, "plan values");
        Expect(data.Abilities.SequenceEqual(new[] { EmpireAtWar.Editor.EditorAbilityCatalog.Ability("BoostShieldPower"), EmpireAtWar.Editor.EditorAbilityCatalog.Ability("BoostWeaponPower") }), "abilities");

        Expect(data.name == "KeldabeShipData" && data.Wreck.name == "KeldabeWreckData" && view.name == "KeldabeShipView", "asset names");
        SerializedProperty jobs = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(
            "Assets/Settings/Data/AI/FleetJobs/UnderworldFleetJobs.asset")).FindProperty("entries");
        SerializedProperty[] own = Enumerable.Range(0, jobs.arraySize).Select(i => jobs.GetArrayElementAtIndex(i))
            .Where(row => row.FindPropertyRelative("ship").intValue == TYPE).ToArray();
        Expect(own.Length == 1 && own[0].FindPropertyRelative("job").intValue == 0 && own[0].FindPropertyRelative("grade").intValue == 0 &&
               own[0].FindPropertyRelative("squadron").intValue == 0, "fleet job row");

        const float LENGTH = 165f;
        foreach (string guid in AssetDatabase.FindAssets("t:ShipData", new[] { "Assets/Settings/Data/Ship" }))
        {
            var other = AssetDatabase.LoadAssetAtPath<ShipData>(AssetDatabase.GUIDToAssetPath(guid));
            Expect(other.Height == data.Height || other.Height + other.HullBottom >= data.Height + data.HullTop ||
                   other.Height + other.HullTop <= data.Height + data.HullBottom, "height span overlaps " + other.name);
        }
        MeshRenderer hull = view.GetComponentsInChildren<MeshRenderer>(true).Single(r => r.name == "Keldabe_Hull");
        var box = view.GetComponent<BoxCollider>();
        Expect(Mathf.Abs(hull.bounds.size.z - LENGTH) < 0.02f && Vector3.Distance(box.size, hull.bounds.size) < 0.02f && box.enabled, "hull length/box");
        Expect(Mathf.Abs(data.HullHalfLength * 2f - LENGTH) < 0.05f && data.HullBottom < -20f && data.HullTop > 20f, "baked hull extents");
        Expect(points.Where(p => p.HardPointType == HardPointType.Engines).All(p => p.transform.position.z < 0f), "engines not aft");

        MeshRenderer light = UnitLightsSetup.LightRenderers(view).Single();
        Expect(UnitLightsHullPairing.FindPairedHull(light, new[] { hull }) == hull && light.sharedMaterial.GetFloat("_HullDamageMarkScale") ==
               hull.sharedMaterial.GetFloat("_HullDamageMarkScale"), "lights not paired with the hull");
        Expect(Refs(Find(view, "UnitRenderStateComponent"), "lightRenderers").SequenceEqual(new Object[] { light }), "light list");
        MeshRenderer[] glows = view.GetComponentsInChildren<MeshRenderer>(true).Where(ShipEngineGlowSetup.UsesEngineGlow).ToArray();
        SerializedProperty glowRows = new SerializedObject(view.GetComponent<ShipEngineGlowComponent>()).FindProperty("glows");
        Expect(glows.Length == 2 && glowRows.arraySize == 2 && Enumerable.Range(0, 2)
            .Select(i => glowRows.GetArrayElementAtIndex(i).FindPropertyRelative("engineHardPointIndex").intValue).OrderBy(i => i).SequenceEqual(new[] { 9, 10 }), "one glow per engine");
        Object[] fog = Refs(Find(view, "FogVisibilityComponent"), "renderers");
        Expect(fog.All(o => o != null) && view.GetComponentsInChildren<MeshRenderer>(true).All(fog.Contains) &&
               view.GetComponentsInChildren<TrailRenderer>(true).Length == 4 && view.GetComponentsInChildren<TrailRenderer>(true).All(fog.Contains), "fog renderers/plumes");
        Material wreckMaterial = AssetDatabase.LoadAssetAtPath<GameObject>(WRECK).GetComponentsInChildren<MeshRenderer>(true).Single().sharedMaterial;
        Expect(wreckMaterial.GetTexture("_TeamMaskMap") == hull.sharedMaterial.GetTexture("_TeamMaskMap") && wreckMaterial.GetFloat("_TeamMaskStrength") == 1f, "wreck team mask");
        foreach (Material material in new[] { hull.sharedMaterial, wreckMaterial })
            Expect(AssetDatabase.GetAssetPath(material.GetTexture("_OcclusionMap")).EndsWith("Keldabe_Hull_AO.png", StringComparison.Ordinal) &&
                   material.GetFloat("_OcclusionUV") == 1f, "baked AO lost on " + material.name);
        Expect(hull.GetComponent<MeshFilter>().sharedMesh.uv2.Length > 0, "hull UV2 missing");
        Expect(AssetDatabase.GUIDToAssetPath(data.Wreck.PrefabKey) == WRECK, "wreck data");

        foreach (string asset in new[] { VIEW, PREVIEW, WRECK, DATA })
            foreach (string path in AssetDatabase.GetDependencies(asset, true))
                Expect(!SHARED_WITH_DONOR.Any(path.Contains), $"{asset} depends on {path}");

        var settings = AddressableAssetSettingsDefaultObject.Settings;
        void Address(string path, string group, string address)
        {
            var entry = settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(path));
            Expect(entry != null && entry.parentGroup.Name == group && entry.address == address, "Addressables " + path);
        }
        Address(VIEW, "UnderworldUnitViews", "KeldabeShipView");
        Address(PREVIEW, "UnderworldUnitViews", "KeldabeReinforcementView");
        Address(WRECK, "UnderworldUnitViews", "KeldabeWreckView");
        Address(DATA, "Data", "KeldabeShipData");
        Address(ICON, "SharedIcons", ICON);

        string viewGuid = AssetDatabase.AssetPathToGUID(VIEW), dataGuid = AssetDatabase.AssetPathToGUID(DATA);
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
        SerializedObject Load(string path) => new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(path));
        SerializedObject mapping = Load("Assets/Settings/AssetMappingData.asset");
        Expect(Row(mapping, "assetMappings.keyValue", "KeldabeShipView").FindPropertyRelative("m_AssetGUID").stringValue == viewGuid, "mapping view");
        Expect(Row(mapping, "assetMappings.keyValue", "KeldabeShipData").FindPropertyRelative("m_AssetGUID").stringValue == dataGuid, "mapping data");
        Expect(Row(Load("Assets/Settings/Data/Ship/Shared/ShipsData.asset"), "shipsData.keyValue", TYPE).FindPropertyRelative("m_AssetGUID").stringValue == dataGuid, "ShipsData");
        Expect(Row(Load("Assets/Settings/Data/Reinforcement/ReinforcementData.asset"), "spawnShipWrapper.keyValue", TYPE)
            .FindPropertyRelative("m_AssetGUID").stringValue == AssetDatabase.AssetPathToGUID(PREVIEW), "ReinforcementData");
        Expect(Row(Load("Assets/Settings/Data/Models/ShipUi/ShipUiData.asset"), "shipIconWrapper.keyValue", TYPE).objectReferenceValue == sprite, "ShipUiData");
        SerializedProperty unit = Row(Load("Assets/Settings/Data/Factions/Underworld/UnderworldFaction.asset"), "ships.keyValue", TYPE);
        Expect(unit.FindPropertyRelative("<Icon>k__BackingField").objectReferenceValue == sprite &&
               unit.FindPropertyRelative("<Price>k__BackingField").intValue == 11000 && unit.FindPropertyRelative("<BuildTime>k__BackingField").intValue == 54 &&
               unit.FindPropertyRelative("<UnitCapacity>k__BackingField").intValue == 12, "faction roster");
        SerializedProperty icons = Load("Assets/Settings/Data/Tooltip/TooltipIconData.asset").FindProperty("icons");
        Expect(Enumerable.Range(0, icons.arraySize).Select(i => icons.GetArrayElementAtIndex(i)).Count(i =>
            i.FindPropertyRelative("key").stringValue == unit.FindPropertyRelative("iconKey").stringValue &&
            i.FindPropertyRelative("sprite").objectReferenceValue == sprite) == 1, "TooltipIconData");
        SerializedObject audio = Load("Assets/Settings/Data/Models/Audio/ShipSfxData.asset");
        Row(audio, "ships.keyValue", TYPE);
        Row(audio, "shipVoices.keyValue", TYPE);
        var guns = AssetDatabase.LoadAssetAtPath<WeaponsData>("Assets/Settings/Data/Models/Weapon/WeaponsData.asset");
        float damage = data.WeaponLoadout.Sum(e => guns.GetProfile(e.WeaponType).DamagePerSecond * e.Count);
        float shots = data.WeaponLoadout.Sum(e => 60f / guns.GetProfile(e.WeaponType).CycleSeconds * guns.GetProfile(e.WeaponType).ShotsPerSalvo * e.Count);
        Expect(data.WeaponLoadout.All(e => guns.GetProfile(e.WeaponType).Range <= data.Range), "radar shorter than a gun");

        return failures.Count > 0 ? "FAILURES: " + string.Join(" | ", failures)
            : $"ALL CHECKS PASSED: size {hull.bounds.size}, radius {data.NavigationRadius}, height {data.HullBottom:F1}..{data.HullTop:F1}, roles {data.Roles}, " +
              $"{damage:F1} x {data.WeaponDamageMultiplier} = {damage * data.WeaponDamageMultiplier:F0} damage/s, {shots:F0} shots/min";
    }

    private static SerializedProperty Row(SerializedObject registry, string array, object key)
    {
        SerializedProperty rows = registry.FindProperty(array);
        return Enumerable.Range(0, rows.arraySize).Select(i => rows.GetArrayElementAtIndex(i)).Single(row =>
        {
            SerializedProperty k = row.FindPropertyRelative("key");
            return key is int number ? k.intValue == number : k.stringValue == (string)key;
        }).FindPropertyRelative("value");
    }

    private static Object[] Refs(Object target, string field)
    {
        SerializedProperty property = new SerializedObject(target).FindProperty(field);
        return Enumerable.Range(0, property.arraySize).Select(i => property.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
    }
}
