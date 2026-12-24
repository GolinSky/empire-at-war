using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Editor.Balance;
using EmpireAtWar.Platform.Audio;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using Object = UnityEngine.Object;

// unity command script run --file Tools/Blender/SkiprayBlastboat/Integrate.cs --entry SkiprayIntegration.Build --json
// unity command script run --file Tools/Blender/SkiprayBlastboat/Integrate.cs --entry SkiprayIntegration.Register --json
// Build: squadron view, placement preview and data from the B-Wing donor (3 craft, laser + ion + torpedo).
// Register: weapons, faction roster, AI bomber job, mappings, icons, SFX and Addressables. Both are re-runnable.
public static class SkiprayIntegration
{
    private const string STEM = "SkiprayBlastboat";
    private const string DONOR = "BWing";
    private const string PREFABS = "Assets/Prefabs/Models/Squadrons/";
    private const string VISUAL = PREFABS + STEM + ".prefab";
    private const string VIEW = PREFABS + STEM + "SquadronView.prefab";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/" + STEM + "ReinforcementView.prefab";
    private const string DATA = "Assets/Settings/Data/Squadron/" + STEM + "SquadronData.asset";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/SquadronIcon/Underworld/" + STEM + "Icon.png";
    private const int UNIT_ID = (int)KnownSquadrons.SKIPRAY_BLASTBOAT;
    private const int MEMBERS = 3;
    private const float SPACING = 6f;
    // Lore size against the ARC-170: 25 m / 12.71 m. The visual prefab is already 4.02 units long.
    private const float BODY_SCALE = 1.967f;
    private static readonly WeaponType[] WEAPONS = { EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("SkiprayLaser"), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("SkiprayIonCannon"), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("SkiprayTorpedo") };
    // Source fire bones: HP_SKIPRAY_LASER_00, HP_SKIPRAY_ION_00, HP_SKIPRAY_TORP_00/01.
    private static readonly string[][] MUZZLES = { new[] { "MuzzleA_00" }, new[] { "MuzzleA_01" }, new[] { "MuzzleB_00", "MuzzleB_01" } };
    private static readonly string[] NAMES = { "LaserCannon0", "IonCannon1", "ProtonTorpedo2" };

    public static object Build()
    {
        var icon = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
        if (icon == null) throw new InvalidOperationException("Run SkiprayArt.Apply first.");
        var muzzles = BuildView(icon);
        string bounds = BuildPreview();
        BuildData();
        AssetDatabase.SaveAssets();
        return new { muzzles, bounds, VIEW, PREVIEW, DATA };
    }

    public static object Register()
    {
        var icon = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(icon, out string iconGuid, out long iconId);
        string iconKey = iconGuid + ":" + iconId;

        var weapons = Serialized("Assets/Settings/Data/Models/Weapon/WeaponsData.asset");
        var rows = weapons.FindProperty("weapons");
        // Small green laser: two-barrel turret battery at the B-Wing/TIE Punisher bolt level.
        Weapon(rows, EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("SkiprayLaser"), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("BWingLaser"), "Light Dual Fighter Laser Cannon",
            WeaponCaliber.Light, WeaponMount.Dual, 1.125f, true,
            "Advanced bomber layer: squadron laser DPS between TIE Punisher and B-Wing. Green bolts from the source unit.");
        Weapon(rows, EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("SkiprayIonCannon"), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("BWingIonCannon"), "Medium Dual Fighter Ion Cannon",
            WeaponCaliber.Medium, WeaponMount.Dual, 26.8f, false,
            "Advanced bomber layer: secondary ion battery at about 60% of the ion-led B-Wing.");
        Weapon(rows, EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("SkiprayTorpedo"), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("BWingTorpedo"), "Light Dual Fighter Proton Torpedo",
            WeaponCaliber.Light, WeaponMount.Dual, 1f, false,
            "Two source launchers fire as one mount.");
        Save(weapons);

        var faction = Serialized("Assets/Settings/Data/Factions/Underworld/UnderworldFaction.asset");
        var entry = Row(faction.FindProperty("squadrons.keyValue"), "key", UNIT_ID).FindPropertyRelative("value");
        entry.FindPropertyRelative("displayName").stringValue = "Skipray Blastboat";
        entry.FindPropertyRelative("description").stringValue = "";
        entry.FindPropertyRelative("role").stringValue = "Heavy bomber / Anti-ship";
        entry.FindPropertyRelative("iconKey").stringValue = iconKey;
        entry.FindPropertyRelative("isHero").boolValue = false;
        entry.FindPropertyRelative("isUnique").boolValue = false;
        entry.FindPropertyRelative("<Name>k__BackingField").stringValue = "Skipray Blastboat Squadron";
        entry.FindPropertyRelative("<Icon>k__BackingField").objectReferenceValue = icon;
        // Count, capacity and price equal both peers; level 1 by the user (2026-12-23, was the peers' 3); build time follows price / 40 s, as for the B-Wing,
        // less the faction's 10% (user 2026-12-23).
        foreach (var (name, value) in new[] { ("MaxCount", 10), ("AvailableLevel", 1), ("Price", 775), ("BuildTime", 17), ("UnitCapacity", 1) })
        {
            var property = entry.FindPropertyRelative("<" + name + ">k__BackingField");
            if (property.propertyType == SerializedPropertyType.Float) property.floatValue = value;
            else property.intValue = value;
        }
        Save(faction);

        // The faction's bomber job; the B-Wing holds the same grade for the Rebellion.
        var jobs = Serialized("Assets/Settings/Data/AI/FleetJobs/UnderworldFleetJobs.asset");
        var job = Row(jobs.FindProperty("entries"), "squadron", UNIT_ID);
        job.FindPropertyRelative("job").intValue = (int)FleetJob.BomberStrike;
        job.FindPropertyRelative("grade").intValue = (int)FleetJobGrade.Quality;
        job.FindPropertyRelative("ship").intValue = 0;
        Save(jobs);

        var mapping = Serialized("Assets/Settings/AssetMappingData.asset");
        foreach (string path in new[] { VIEW, DATA })
            SetGuid(Row(mapping.FindProperty("assetMappings.keyValue"), "key", System.IO.Path.GetFileNameWithoutExtension(path)).FindPropertyRelative("value"), path);
        Save(mapping);

        var reinforcement = Serialized("Assets/Settings/Data/Reinforcement/ReinforcementData.asset");
        SetGuid(Row(reinforcement.FindProperty("spawnSquadronWrapper.keyValue"), "key", UNIT_ID).FindPropertyRelative("value"), PREVIEW);
        Save(reinforcement);

        var ui = Serialized("Assets/Settings/Data/Models/ShipUi/ShipUiData.asset");
        Row(ui.FindProperty("squadronIconWrapper.keyValue"), "key", UNIT_ID).FindPropertyRelative("value").objectReferenceValue = icon;
        Save(ui);

        var tooltip = Serialized("Assets/Settings/Data/Tooltip/TooltipIconData.asset");
        Row(tooltip.FindProperty("icons"), "key", iconKey).FindPropertyRelative("sprite").objectReferenceValue = icon;
        Save(tooltip);

        var audio = Serialized("Assets/Settings/Data/Models/Audio/ShipSfxData.asset");
        var donorSfx = ((ShipSfxData)audio.targetObject).GetUnit(KnownSquadrons.B_WING);
        // An existing row stays: Tools/Audio/ApplyUnderworldVoices.cs owns its ready line.
        var sounds = audio.FindProperty("squadrons.keyValue");
        if (!Enumerable.Range(0, sounds.arraySize).Any(i => sounds.GetArrayElementAtIndex(i).FindPropertyRelative("key").intValue == UNIT_ID))
            Row(sounds, "key", UNIT_ID).FindPropertyRelative("value").boxedValue = donorSfx;
        Save(audio);

        var settings = AddressableAssetSettingsDefaultObject.Settings;
        foreach (var (path, groupName) in new[] { (VIEW, "UnderworldUnitViews"), (PREVIEW, "UnderworldUnitViews"), (DATA, "Data"), (ICON, "SharedIcons") })
        {
            var group = settings.FindGroup(groupName);
            var address = settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(path), group);
            address.address = path == ICON ? ICON : System.IO.Path.GetFileNameWithoutExtension(path);
            EditorUtility.SetDirty(group);
        }
        EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssets();
        return iconKey;
    }

    private static string[] BuildView(Sprite icon)
    {
        var root = PrefabUtility.LoadPrefabContents(PREFABS + DONOR + "SquadronView.prefab");
        try
        {
            root.name = STEM + "SquadronView";
            var bindings = BalancePrefabBindings.Components(root).OfType<EntityBindings>().Single();
            var fighters = BalancePrefabBindings.References(bindings.SquadronHealth, "fighters").Cast<FighterHardPoint>().ToList();
            if (fighters.Count != MEMBERS) throw new InvalidOperationException("Donor member count changed: " + fighters.Count);
            var donorWeapons = new[] { EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("BWingLaser"), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("BWingIonCannon"), EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("BWingTorpedo") };
            var guns = new List<WeaponHardPoint>();
            var report = new List<string>();
            for (int i = 0; i < fighters.Count; i++)
            {
                var fighter = fighters[i];
                var mounted = BalancePrefabBindings.Components(fighter.gameObject).OfType<WeaponHardPoint>().ToArray();
                var fighterGuns = donorWeapons.Select(type => mounted.Single(gun => gun.WeaponType == type)).ToArray();
                foreach (Transform child in fighter.Body.Cast<Transform>().ToArray())
                    if (!fighterGuns.Any(gun => gun.transform == child)) Object.DestroyImmediate(child.gameObject);
                fighter.Body.localScale = Vector3.one * BODY_SCALE;
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL), fighter.Body);
                var transforms = BalancePrefabBindings.Components(model).OfType<Transform>().ToArray();
                foreach (var t in transforms) t.gameObject.layer = fighter.Body.gameObject.layer;
                for (int k = 0; k < WEAPONS.Length; k++)
                {
                    var bones = MUZZLES[k].Select(name => transforms.Single(t => t.name == name).position).ToArray();
                    var center = bones.Aggregate(Vector3.zero, (sum, p) => sum + p) / bones.Length;
                    fighterGuns[k].transform.SetPositionAndRotation(center, fighter.Body.rotation);
                    fighterGuns[k].name = NAMES[k];
                    var gun = new SerializedObject(fighterGuns[k]);
                    Field(gun, "Id").intValue = i * WEAPONS.Length + k;
                    Field(gun, "WeaponType").intValue = (int)WEAPONS[k];
                    Save(gun);
                    if (fighterGuns[k].transform.localPosition.z <= 0f) throw new InvalidOperationException("Bow must face +Z.");
                    if (i == 0) report.Add(NAMES[k] + fighterGuns[k].transform.localPosition.ToString("F3"));
                }
                var slot = SquadronFormation.GetSlot(i, SPACING);
                fighter.transform.localPosition = new Vector3(slot.X, slot.Y, slot.Z);
                guns.AddRange(fighterGuns);
            }
            SetList(bindings.Weapons.Single(), "hardPoints", guns.Cast<Object>().ToArray());
            SetList(bindings, "<Injectables>k__BackingField", fighters.Cast<Object>().Concat(guns).ToArray());
            SetList(bindings.FogVisibility.Single(), "renderers",
                BalancePrefabBindings.Components(root).OfType<MeshRenderer>().Where(r => r.enabled).Cast<Object>().ToArray());
            var image = (UnityEngine.UI.Image)new SerializedObject(bindings.SquadronIcon).FindProperty("iconImage").objectReferenceValue;
            image.sprite = icon;
            EditorUtility.SetDirty(image);
            PrefabUtility.SaveAsPrefabAsset(root, VIEW);
            return report.ToArray();
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static string BuildPreview()
    {
        var root = PrefabUtility.LoadPrefabContents("Assets/Prefabs/Ui/Reinforcement/" + DONOR + "ReinforcementView.prefab");
        try
        {
            root.name = STEM + "ReinforcementView";
            foreach (Transform child in root.transform.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
            var components = BalancePrefabBindings.Components(root).OfType<Component>().ToArray();
            var spawn = components.Single(c => c.GetType().Name == "UnitSpawnView");
            var material = (Material)new SerializedObject(spawn).FindProperty("hologramMaterial").objectReferenceValue;
            var renderers = new List<MeshRenderer>();
            for (int i = 0; i < MEMBERS; i++)
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VISUAL), root.transform);
                var slot = SquadronFormation.GetSlot(i, SPACING);
                model.transform.localPosition = new Vector3(slot.X, slot.Y, slot.Z);
                model.transform.localScale = Vector3.one * BODY_SCALE;
                foreach (var r in BalancePrefabBindings.Components(model).OfType<MeshRenderer>())
                {
                    r.sharedMaterials = Enumerable.Repeat(material, r.sharedMaterials.Length).ToArray();
                    renderers.Add(r);
                }
            }
            SetList(spawn, "meshRenderers", renderers.Cast<Object>().ToArray());
            Bounds bounds = renderers[0].bounds;
            foreach (var r in renderers.Skip(1)) bounds.Encapsulate(r.bounds);
            var collider = components.OfType<BoxCollider>().Single();
            collider.center = bounds.center;
            collider.size = bounds.size;
            PrefabUtility.SaveAsPrefabAsset(root, PREVIEW);
            return bounds.ToString("F2");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void BuildData()
    {
        if (AssetDatabase.LoadAssetAtPath<Object>(DATA) == null)
            AssetDatabase.CopyAsset("Assets/Settings/Data/Squadron/" + DONOR + "SquadronData.asset", DATA);
        var data = Serialized(DATA);
        data.targetObject.name = STEM + "SquadronData";
        // Advanced bomber layer: squadron total 1,830 lies between B-Wing (1,671) and TIE Punisher (2,244).
        foreach (var (name, value) in new[] { ("MemberHull", 440f), ("MemberShields", 170f), ("CruiseSpeed", 36f), ("CombatSpeed", 41.6f),
            ("FormationSpacing", SPACING), ("WarheadDamageMultiplier", 0.9f) })
            Field(data, name).floatValue = value;
        Field(data, "MemberCount").intValue = MEMBERS;
        // No ability: SensorJammingSettings requires a SensorArray hardpoint, which a squadron does not have.
        Field(data, "Abilities").arraySize = 0;
        data.FindProperty("roles").intValue = (int)(UnitRole.Balanced | UnitRole.MissileSpecialist);
        var loadout = data.FindProperty("weaponLoadout");
        loadout.arraySize = WEAPONS.Length;
        for (int i = 0; i < WEAPONS.Length; i++)
        {
            loadout.GetArrayElementAtIndex(i).FindPropertyRelative("weaponType").intValue = (int)WEAPONS[i];
            loadout.GetArrayElementAtIndex(i).FindPropertyRelative("count").intValue = MEMBERS;
        }
        Save(data);
    }

    private static void Weapon(SerializedProperty rows, WeaponType type, WeaponType donor, string displayName,
        WeaponCaliber caliber, WeaponMount mount, float damage, bool green, string reason)
    {
        var source = ((WeaponsData)rows.serializedObject.targetObject).GetDefinition(donor);
        var row = Row(rows, "weaponType", (int)type);
        row.boxedValue = JsonUtility.FromJson<WeaponDefinition>(JsonUtility.ToJson(source));
        row.FindPropertyRelative("weaponType").intValue = (int)type;
        row.FindPropertyRelative("displayName").stringValue = displayName;
        row.FindPropertyRelative("caliber").intValue = (int)caliber;
        row.FindPropertyRelative("mount").intValue = (int)mount;
        row.FindPropertyRelative("scope").intValue = (int)WeaponScope.Unit;
        row.FindPropertyRelative("faction").intValue = (int)KnownFactions.UNDERWORLD;
        row.FindPropertyRelative("unit").stringValue = STEM;
        row.FindPropertyRelative("damageMultiplier").floatValue = damage;
        row.FindPropertyRelative("reason").stringValue = reason;
        row.FindPropertyRelative("overrideColor").boolValue = green;
        row.FindPropertyRelative("color").colorValue = green ? new Color(0.2f, 1f, 0.25f, 1f) : Color.white;
    }

    // Finds the row with this key, or appends one.
    private static SerializedProperty Row(SerializedProperty array, string field, object key)
    {
        for (int i = 0; i < array.arraySize; i++)
        {
            var existing = array.GetArrayElementAtIndex(i);
            var value = existing.FindPropertyRelative(field);
            if (key is string text ? value.stringValue == text : value.intValue == (int)key) return existing;
        }
        array.arraySize++;
        var row = array.GetArrayElementAtIndex(array.arraySize - 1);
        if (key is string added) row.FindPropertyRelative(field).stringValue = added;
        else row.FindPropertyRelative(field).intValue = (int)key;
        return row;
    }

    private static void SetGuid(SerializedProperty reference, string path)
    {
        reference.FindPropertyRelative("m_AssetGUID").stringValue = AssetDatabase.AssetPathToGUID(path);
        reference.FindPropertyRelative("m_SubObjectName").stringValue = "";
    }

    private static void SetList(Object target, string field, Object[] values)
    {
        var so = new SerializedObject(target);
        var list = so.FindProperty(field);
        list.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        Save(so);
    }

    private static SerializedObject Serialized(string path) => new SerializedObject(AssetDatabase.LoadMainAssetAtPath(path));
    private static SerializedProperty Field(SerializedObject so, string name) => so.FindProperty("<" + name + ">k__BackingField");
    private static void Save(SerializedObject so) { so.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(so.targetObject); }
}
