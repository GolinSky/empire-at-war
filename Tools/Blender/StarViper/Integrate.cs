using System;
using System.Collections.Generic;
using System.IO;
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

// Builds the StarViper gameplay view, placement preview and data from the T-Wing donor (5 craft, one gun each),
// then adds only the StarViper rows to the shared registries. Absolute values; safe to run again.
// unity command script run --file Tools/Blender/StarViper/Integrate.cs --entry StarViperIntegration.Apply --json
public static class StarViperIntegration
{
    private const string STEM = "StarViper";
    private const string DONOR = "TWing";
    private const string PREFABS = "Assets/Prefabs/Models/Squadrons/";
    private const string DATA = "Assets/Settings/Data/Squadron/";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/SquadronIcon/Underworld/StarViperIcon.png";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/StarViperReinforcementView.prefab";
    private const int MEMBERS = 5;
    private const float SPACING = 5.5f;
    private const float MEMBER_RADIUS = 2.5f;
    private const float LASER_DAMAGE = 8f;

    public static object Apply()
    {
        var portrait = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
        if (portrait == null) throw new InvalidOperationException("Run BuildArt.cs first.");
        var view = BuildView(portrait);
        BuildPreview();
        float navigation = Mathf.Ceil(FormationRadius());
        string path = DATA + STEM + "SquadronData.asset";
        if (AssetDatabase.LoadAssetAtPath<Object>(path) == null)
            AssetDatabase.CopyAsset(DATA + DONOR + "SquadronData.asset", path);
        var data = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(path));
        data.targetObject.name = STEM + "SquadronData";
        Field(data, "ShipClass").intValue = (int)ShipClass.Interceptor; // like A-Wing and TIE Avenger
        // Advanced layer: totals sit between A-Wing, TIE Avenger, E-Wing and TIE Defender. See README.
        foreach (var row in new[] { ("MemberHull", 235f), ("MemberShields", 80f), ("ShieldRegenFractionPerSecond", 0.06f),
            ("ShieldRegenerateDelay", 1f), ("CruiseSpeed", 92f), ("CombatSpeed", 104f), ("Acceleration", 36f), ("TurnRate", 135f),
            ("MaxBankAngle", 60f), ("FormationSpacing", SPACING), ("NavigationRadius", navigation) })
            Field(data, row.Item1).floatValue = row.Item2;
        Field(data, "MemberCount").intValue = MEMBERS;
        var loadout = data.FindProperty("weaponLoadout");
        loadout.arraySize = 1;
        loadout.GetArrayElementAtIndex(0).FindPropertyRelative("weaponType").intValue = (int)EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StarViperLaser");
        loadout.GetArrayElementAtIndex(0).FindPropertyRelative("count").intValue = MEMBERS;
        data.FindProperty("roles").intValue = 0; // same as the A-Wing; only ship AI reads roles
        Save(data);
        Register(portrait, path);
        AssetDatabase.SaveAssets();
        return new { view, navigation, data = path, preview = PREVIEW };
    }

    private static object BuildView(Sprite portrait)
    {
        var root = PrefabUtility.LoadPrefabContents(PREFABS + DONOR + "SquadronView.prefab");
        try
        {
            root.name = STEM + "SquadronView";
            var bindings = BalancePrefabBindings.Components(root).OfType<EntityBindings>().Single();
            var fighters = BalancePrefabBindings.References(bindings.SquadronHealth, "fighters").Cast<FighterHardPoint>().ToList();
            if (fighters.Count != MEMBERS) throw new InvalidOperationException("The T-Wing donor must have " + MEMBERS + " craft.");
            var guns = new List<WeaponHardPoint>();
            for (int i = 0; i < fighters.Count; i++)
            {
                var fighter = fighters[i];
                fighter.name = STEM + i;
                var gun = BalancePrefabBindings.Components(fighter.gameObject).OfType<WeaponHardPoint>().Single();
                fighter.Body.localScale = Vector3.one;
                foreach (Transform child in fighter.Body.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PREFABS + STEM + ".prefab"), fighter.Body);
                var modelTransforms = BalancePrefabBindings.Components(model).OfType<Transform>().ToArray();
                foreach (var t in modelTransforms) t.gameObject.layer = fighter.Body.gameObject.layer;
                var muzzles = modelTransforms.Where(t => t.name.StartsWith("MuzzleA_")).ToArray();
                if (muzzles.Length != 2) throw new InvalidOperationException("Expected 2 StarViper muzzles, found " + muzzles.Length);
                // The two cannons fire as one gameplay weapon from their centroid.
                gun.name = "Laser";
                gun.transform.SetPositionAndRotation(muzzles.Aggregate(Vector3.zero, (sum, t) => sum + t.position) / muzzles.Length, fighter.Body.rotation);
                var gunData = new SerializedObject(gun);
                Field(gunData, "Id").intValue = i;
                Field(gunData, "WeaponType").intValue = (int)EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StarViperLaser");
                Save(gunData);
                var fighterData = new SerializedObject(fighter);
                fighterData.FindProperty("id").intValue = i;
                fighterData.FindProperty("gun").objectReferenceValue = gun;
                fighterData.FindProperty("additionalGuns").arraySize = 0;
                Save(fighterData);
                var slot = SquadronFormation.GetSlot(i, SPACING);
                fighter.transform.localPosition = new Vector3(slot.X, slot.Y, slot.Z);
                guns.Add(gun);
            }
            SetList(bindings.SquadronHealth, "fighters", fighters.Cast<Object>().ToArray());
            SetList(bindings.SquadronFlight, "fighters", fighters.Cast<Object>().ToArray());
            SetList(bindings.Weapons.Single(), "hardPoints", guns.Cast<Object>().ToArray());
            SetList(bindings, "<Injectables>k__BackingField", fighters.Cast<Object>().Concat(guns).ToArray());
            var all = BalancePrefabBindings.Components(root).OfType<Component>().ToArray();
            SetList(bindings.FogVisibility.Single(), "renderers", all.OfType<Renderer>().Where(r => r is MeshRenderer || r is TrailRenderer).Cast<Object>().ToArray());
            var icon = new SerializedObject(bindings.SquadronIcon);
            ((UnityEngine.UI.Image)icon.FindProperty("iconImage").objectReferenceValue).sprite = portrait;
            var missing = MissingReferences(root);
            if (missing.Length > 0) throw new InvalidOperationException("Missing references: " + string.Join("; ", missing));
            if (guns[0].transform.localPosition.z <= 0f) throw new InvalidOperationException("The bow must face +Z.");
            PrefabUtility.SaveAsPrefabAsset(root, PREFABS + root.name + ".prefab");
            return new { fighters = fighters.Count, guns = guns.Count, gunLocal = guns[0].transform.localPosition.ToString("F3"),
                renderers = all.OfType<MeshRenderer>().Count(), injectables = fighters.Count + guns.Count };
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void BuildPreview()
    {
        var root = PrefabUtility.LoadPrefabContents("Assets/Prefabs/Ui/Reinforcement/" + DONOR + "ReinforcementView.prefab");
        try
        {
            root.name = STEM + "ReinforcementView";
            foreach (Transform child in root.transform.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
            root.transform.localScale = Vector3.one;
            var components = BalancePrefabBindings.Components(root).OfType<Component>().ToArray();
            var spawn = components.Single(c => c.GetType().Name == "UnitSpawnView");
            var material = (Material)new SerializedObject(spawn).FindProperty("hologramMaterial").objectReferenceValue;
            var renderers = new List<MeshRenderer>();
            for (int i = 0; i < MEMBERS; i++)
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PREFABS + STEM + ".prefab"), root.transform);
                var slot = SquadronFormation.GetSlot(i, SPACING);
                model.transform.localPosition = new Vector3(slot.X, slot.Y, slot.Z);
                foreach (var r in BalancePrefabBindings.Components(model).OfType<MeshRenderer>())
                { r.sharedMaterials = Enumerable.Repeat(material, r.sharedMaterials.Length).ToArray(); renderers.Add(r); }
            }
            SetList(spawn, "meshRenderers", renderers.Cast<Object>().ToArray());
            Bounds bounds = renderers[0].bounds; foreach (var r in renderers.Skip(1)) bounds.Encapsulate(r.bounds);
            var collider = components.OfType<BoxCollider>().Single(); collider.center = bounds.center; collider.size = bounds.size;
            var missing = MissingReferences(root);
            if (missing.Length > 0) throw new InvalidOperationException("Preview missing references: " + string.Join("; ", missing));
            PrefabUtility.SaveAsPrefabAsset(root, PREVIEW);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void Register(Sprite portrait, string dataPath)
    {
        var mapping = Load("Assets/Settings/AssetMappingData.asset");
        var reinforcement = Load("Assets/Settings/Data/Reinforcement/ReinforcementData.asset");
        var faction = Load("Assets/Settings/Data/Factions/Underworld/UnderworldFaction.asset");
        var ui = Load("Assets/Settings/Data/Models/ShipUi/ShipUiData.asset");
        var tooltip = Load("Assets/Settings/Data/Tooltip/TooltipIconData.asset");
        var weapons = Load("Assets/Settings/Data/Models/Weapon/WeaponsData.asset");
        var audio = Load("Assets/Settings/Data/Models/Audio/ShipSfxData.asset");
        const int id = (int)KnownSquadrons.STAR_VIPER;
        string view = PREFABS + STEM + "SquadronView.prefab";

        foreach (string asset in new[] { view, dataPath })
            Row(mapping.FindProperty("assetMappings.keyValue"), "key", Path.GetFileNameWithoutExtension(asset))
                .FindPropertyRelative("value.m_AssetGUID").stringValue = AssetDatabase.AssetPathToGUID(asset);
        Row(reinforcement.FindProperty("spawnSquadronWrapper.keyValue"), "key", id)
            .FindPropertyRelative("value.m_AssetGUID").stringValue = AssetDatabase.AssetPathToGUID(PREVIEW);
        Row(ui.FindProperty("squadronIconWrapper.keyValue"), "key", id).FindPropertyRelative("value").objectReferenceValue = portrait;
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(portrait, out string guid, out long localId);
        string iconKey = guid + ":" + localId;
        Row(tooltip.FindProperty("icons"), "key", iconKey).FindPropertyRelative("sprite").objectReferenceValue = portrait;

        var entry = Row(faction.FindProperty("squadrons.keyValue"), "key", id).FindPropertyRelative("value");
        entry.FindPropertyRelative("displayName").stringValue = "StarViper";
        entry.FindPropertyRelative("description").stringValue = "";
        entry.FindPropertyRelative("role").stringValue = "Interceptor / Space superiority";
        entry.FindPropertyRelative("iconKey").stringValue = iconKey;
        entry.FindPropertyRelative("isHero").boolValue = false;
        entry.FindPropertyRelative("isUnique").boolValue = false;
        entry.FindPropertyRelative("<Icon>k__BackingField").objectReferenceValue = portrait;
        entry.FindPropertyRelative("<Name>k__BackingField").stringValue = "StarViper Attack Squadron";
        // Level 1 by the user (2026-12-23, was the peers' 3).
        foreach (var item in new[] { ("MaxCount", 10), ("AvailableLevel", 1), ("Price", 750), ("BuildTime", 17), ("UnitCapacity", 1) })
        {
            var property = entry.FindPropertyRelative("<" + item.Item1 + ">k__BackingField");
            if (property.propertyType == SerializedPropertyType.Float) property.floatValue = item.Item2;
            else property.intValue = item.Item2;
        }

        var source = ((WeaponsData)weapons.targetObject).GetDefinition(EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("AWingInterceptorLaser"));
        var weapon = Row(weapons.FindProperty("weapons"), "weaponType", (int)EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StarViperLaser"));
        weapon.boxedValue = JsonUtility.FromJson<WeaponDefinition>(JsonUtility.ToJson(source));
        weapon.FindPropertyRelative("weaponType").intValue = (int)EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("StarViperLaser");
        weapon.FindPropertyRelative("unit").stringValue = STEM;
        weapon.FindPropertyRelative("faction").intValue = (int)KnownFactions.UNDERWORLD;
        weapon.FindPropertyRelative("damageMultiplier").floatValue = LASER_DAMAGE;
        weapon.FindPropertyRelative("reason").stringValue =
            "Advanced-layer squadron damage target; one channel fires both cannons.";
        weapon.FindPropertyRelative("overrideColor").boolValue = false; // green comes from the Underworld bolt color
        weapon.FindPropertyRelative("color").colorValue = Color.white;

        // Same donor as the other advanced fighters; the A-Wing has no sound entry of its own.
        // An existing row stays: Tools/Audio/ApplyUnderworldVoices.cs owns its engine loop and ready line.
        var sounds = audio.FindProperty("squadrons.keyValue");
        if (!Enumerable.Range(0, sounds.arraySize).Any(i => sounds.GetArrayElementAtIndex(i).FindPropertyRelative("key").intValue == id))
            Row(sounds, "key", id).FindPropertyRelative("value").boxedValue =
                ((ShipSfxData)audio.targetObject).GetUnit(KnownSquadrons.E_WING);
        // The enemy AI buys fighters by fleet job; A-Wing and E-Wing hold the same job and grade.
        var jobs = Load("Assets/Settings/Data/AI/FleetJobs/UnderworldFleetJobs.asset");
        var job = Row(jobs.FindProperty("entries"), "squadron", id);
        job.FindPropertyRelative("job").intValue = (int)FleetJob.FighterCover;
        job.FindPropertyRelative("grade").intValue = (int)FleetJobGrade.Quality;
        job.FindPropertyRelative("ship").intValue = 0;
        Save(jobs);
        foreach (var so in new[] { mapping, reinforcement, faction, ui, tooltip, weapons, audio }) Save(so);

        var settings = AddressableAssetSettingsDefaultObject.Settings;
        foreach (var item in new[] { (view, "UnderworldUnitViews"), (PREVIEW, "UnderworldUnitViews"), (dataPath, "Data"), (ICON, "SharedIcons") })
        {
            var group = settings.FindGroup(item.Item2);
            var address = settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(item.Item1), group);
            address.address = item.Item1 == ICON ? ICON : Path.GetFileNameWithoutExtension(item.Item1);
            EditorUtility.SetDirty(group);
        }
        EditorUtility.SetDirty(settings);
    }

    private static SerializedObject Load(string path) => new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(path));

    private static SerializedProperty Row(SerializedProperty rows, string keyField, object key)
    {
        for (int i = 0; i < rows.arraySize; i++)
        {
            var existing = rows.GetArrayElementAtIndex(i);
            var value = existing.FindPropertyRelative(keyField);
            if (key is string text ? value.stringValue == text : value.intValue == (int)key) return existing;
        }
        rows.arraySize++;
        var row = rows.GetArrayElementAtIndex(rows.arraySize - 1);
        var added = row.FindPropertyRelative(keyField);
        if (key is string name) added.stringValue = name; else added.intValue = (int)key;
        return row;
    }

    private static float FormationRadius()
    {
        var slots = Enumerable.Range(0, MEMBERS).Select(i => SquadronFormation.GetSlot(i, SPACING)).Select(s => new Vector2(s.X, s.Z)).ToArray();
        var centroid = slots.Aggregate(Vector2.zero, (sum, s) => sum + s) / MEMBERS;
        return slots.Max(s => (s - centroid).magnitude) + MEMBER_RADIUS;
    }

    private static string[] MissingReferences(GameObject root)
    {
        var missing = new List<string>();
        foreach (var component in BalancePrefabBindings.Components(root).OfType<Component>())
        {
            if (component == null) { missing.Add("missing script"); continue; }
            var so = new SerializedObject(component);
            var it = so.GetIterator();
            while (it.Next(true))
                if (it.propertyType == SerializedPropertyType.ObjectReference && it.objectReferenceValue == null && it.objectReferenceInstanceIDValue != 0)
                    missing.Add(component.name + "." + component.GetType().Name + "." + it.propertyPath);
        }
        return missing.ToArray();
    }

    private static void SetList(Object target, string field, Object[] values)
    {
        var so = new SerializedObject(target); var p = so.FindProperty(field); p.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i]; Save(so);
    }
    private static SerializedProperty Field(SerializedObject so, string name) => so.FindProperty("<" + name + ">k__BackingField");
    private static void Save(SerializedObject so) { so.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(so.targetObject); }
}
