using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Editor;
using EmpireAtWar.Game.Content;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Builds and registers the Profundity (ShipType 334), the Rebel hero version of the MC75. The ship view and the placement
/// preview are prefab variants of the MC75's; model, icon, wreck and hardpoints are shared. Safe to run again.
/// unity command script run --file Tools/Blender/MC75Profundity/BuildHero.cs --entry ProfundityBuilder.Main
/// </summary>
public static class ProfundityBuilder
{
    private const string NAME = "Profundity";
    private const int BASE_TYPE = (int)KnownShips.MC75_PROFUNDITY;
    private const int TYPE = (int)KnownShips.PROFUNDITY;
    // Mon Calamari crew lines; the MC75 itself has none and uses the faction voice.
    private const int VOICE_DONOR = (int)KnownShips.MC80_INDEPENDENCE;

    private const float HULL = 37500f;
    private const float SHIELDS = 15000f;
    private const float DAMAGE_MULTIPLIER = 1.5f;
    private const int PRICE = 9000;
    private const int LEVEL = 4;
    private const int BUILD_TIME = 55;
    private const int CAPACITY = 8;

    private const string VIEWS = "Assets/Prefabs/Models/Ships/Rebellion/View/";
    private const string BASE_VIEW = VIEWS + "MC75ProfundityShipView.prefab";
    private const string VIEW = VIEWS + "ProfundityShipView.prefab";
    private const string PREVIEWS = "Assets/Prefabs/Ui/Reinforcement/";
    private const string BASE_PREVIEW = PREVIEWS + "MC75ProfundityReinforcementView.prefab";
    private const string PREVIEW = PREVIEWS + "ProfundityReinforcementView.prefab";
    private const string DATA_FOLDER = "Assets/Settings/Data/Ship/Rebellion/";
    private const string BASE_DATA = DATA_FOLDER + "MC75ProfundityShipData.asset";
    private const string DATA = DATA_FOLDER + "ProfundityShipData.asset";

    public static string Main()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Run in Edit Mode.");
        Variant(BASE_VIEW, VIEW);
        Variant(BASE_PREVIEW, PREVIEW);
        BuildData();
        Register();
        AssetDatabase.SaveAssets();
        string report = Roles();
        AssetDatabase.SaveAssets();
        return report;
    }

    private static void Variant(string source, string target)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(target) != null) return;
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(source));
        try
        {
            instance.name = Path.GetFileNameWithoutExtension(target);
            PrefabUtility.SaveAsPrefabAsset(instance, target);
        }
        finally
        {
            Object.DestroyImmediate(instance);
        }
    }

    private static void BuildData()
    {
        if (AssetDatabase.LoadAssetAtPath<ShipData>(DATA) == null && !AssetDatabase.CopyAsset(BASE_DATA, DATA))
            throw new InvalidOperationException("CopyAsset failed: " + DATA);
        SerializedObject data = Load(DATA);
        data.FindProperty("<Hull>k__BackingField").floatValue = HULL;
        data.FindProperty("<Shields>k__BackingField").floatValue = SHIELDS;
        data.FindProperty("<WeaponDamageMultiplier>k__BackingField").floatValue = DAMAGE_MULTIPLIER;
        data.FindProperty("<ShowBattleMarker>k__BackingField").boolValue = true;
        ShipAbilityId[] ids = { EmpireAtWar.Editor.EditorAbilityCatalog.Ability("FullSalvo"), EmpireAtWar.Editor.EditorAbilityCatalog.Ability("BoostShieldPower") };
        SerializedProperty abilities = data.FindProperty("abilities");
        abilities.arraySize = ids.Length;
        for (int i = 0; i < ids.Length; i++) abilities.GetArrayElementAtIndex(i).intValue = (int)ids[i];
        Save(data);
    }

    private static void Register()
    {
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        var units = settings.FindGroup("RebellionUnitViews");
        var dataGroup = settings.FindGroup("Data");
        foreach (string path in new[] { VIEW, PREVIEW })
            settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(path), units).address = Path.GetFileNameWithoutExtension(path);
        settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(DATA), dataGroup).address = Path.GetFileNameWithoutExtension(DATA);
        foreach (Object asset in new Object[] { settings, units, dataGroup }) EditorUtility.SetDirty(asset);

        SerializedObject mapping = Load("Assets/Settings/AssetMappingData.asset");
        foreach (string path in new[] { VIEW, DATA })
            Entry(mapping.FindProperty("assetMappings.keyValue"), Path.GetFileNameWithoutExtension(path))
                .FindPropertyRelative("m_AssetGUID").stringValue = AssetDatabase.AssetPathToGUID(path);
        Save(mapping);

        SerializedObject ships = Load("Assets/Settings/Data/Ship/Shared/ShipsData.asset");
        Entry(ships.FindProperty("shipsData.keyValue"), TYPE).FindPropertyRelative("m_AssetGUID").stringValue =
            AssetDatabase.AssetPathToGUID(DATA);
        Save(ships);

        SerializedObject reinforcement = Load("Assets/Settings/Data/Reinforcement/ReinforcementData.asset");
        Entry(reinforcement.FindProperty("spawnShipWrapper.keyValue"), TYPE).FindPropertyRelative("m_AssetGUID").stringValue =
            AssetDatabase.AssetPathToGUID(PREVIEW);
        Save(reinforcement);

        SerializedObject faction = Load("Assets/Settings/Data/Factions/Rebellion/RebellionFaction.asset");
        SerializedProperty rows = faction.FindProperty("ships.keyValue");
        // The hero takes the name; the class ship is the plain MC75.
        SerializedProperty baseUnit = Entry(rows, BASE_TYPE);
        baseUnit.FindPropertyRelative("displayName").stringValue = "MC75";
        baseUnit.FindPropertyRelative("<Name>k__BackingField").stringValue = "MC75 Star Cruiser";
        string iconKey = baseUnit.FindPropertyRelative("iconKey").stringValue;
        Object icon = baseUnit.FindPropertyRelative("<Icon>k__BackingField").objectReferenceValue;
        SerializedProperty unit = Entry(rows, TYPE);
        unit.FindPropertyRelative("displayName").stringValue = NAME;
        unit.FindPropertyRelative("<Name>k__BackingField").stringValue = "Profundity / Admiral Raddus";
        unit.FindPropertyRelative("description").stringValue = string.Empty;
        unit.FindPropertyRelative("role").stringValue = "Hero cruiser / Torpedoes and shield disabler";
        unit.FindPropertyRelative("iconKey").stringValue = iconKey;
        unit.FindPropertyRelative("<Icon>k__BackingField").objectReferenceValue = icon;
        unit.FindPropertyRelative("isHero").boolValue = true;
        unit.FindPropertyRelative("isUnique").boolValue = false;
        unit.FindPropertyRelative("<MaxCount>k__BackingField").intValue = 1;
        unit.FindPropertyRelative("<AvailableLevel>k__BackingField").intValue = LEVEL;
        unit.FindPropertyRelative("<Price>k__BackingField").intValue = PRICE;
        unit.FindPropertyRelative("<BuildTime>k__BackingField").intValue = BUILD_TIME;
        unit.FindPropertyRelative("<UnitCapacity>k__BackingField").intValue = CAPACITY;
        Save(faction);

        SerializedObject ui = Load("Assets/Settings/Data/Models/ShipUi/ShipUiData.asset");
        Entry(ui.FindProperty("shipIconWrapper.keyValue"), TYPE).objectReferenceValue = icon;
        Save(ui);

        SerializedObject audio = Load("Assets/Settings/Data/Models/Audio/ShipSfxData.asset");
        CloneRow(audio.FindProperty("shipVoices.keyValue"), VOICE_DONOR, TYPE);
        Save(audio);

        // A hero with a job is what the AI's fleet plan buys first. The MC75's own job besides Anchor is Line.
        SerializedObject jobs = Load("Assets/Settings/Data/AI/FleetJobs/RebellionFleetJobs.asset");
        SerializedProperty entries = jobs.FindProperty("entries");
        if (Rows(entries).All(row => row.FindPropertyRelative("ship").intValue != TYPE))
        {
            SerializedProperty added = entries.GetArrayElementAtIndex(entries.arraySize++);
            added.FindPropertyRelative("job").intValue = (int)FleetJob.Line;
            added.FindPropertyRelative("grade").intValue = (int)FleetJobGrade.Quality;
            added.FindPropertyRelative("ship").intValue = TYPE;
            added.FindPropertyRelative("squadron").intValue = 0;
        }
        Save(jobs);
    }

    /// <summary>Writes the hero's roles from the shared rules and lists class mates whose saved roles no longer match.</summary>
    private static string Roles()
    {
        List<ShipRoleEntry> roster = ShipRoleRoster.Load();
        var weapons = AssetDatabase.LoadAssetAtPath<WeaponsData>("Assets/Settings/Data/Models/Weapon/WeaponsData.asset");
        ShipRoleEntry own = roster.Single(entry => entry.IsOwner && AssetDatabase.GetAssetPath(entry.Ship) == DATA);
        UnitRole roles = ShipRoleRules.Propose(own, ShipRoleRoster.ClassMates(roster, own), weapons);
        SerializedObject data = Load(DATA);
        data.FindProperty("roles").intValue = (int)roles;
        Save(data);
        IEnumerable<string> changed = roster.Where(entry => entry.IsOwner && entry.Ship != own.Ship)
            .Select(entry => (entry, proposed: ShipRoleRules.Propose(entry, ShipRoleRoster.ClassMates(roster, entry), weapons)))
            .Where(pair => pair.proposed != pair.entry.Ship.Roles)
            .Select(pair => $"{pair.entry.Ship.name}: {pair.entry.Ship.Roles} -> {pair.proposed}");
        var baseShip = AssetDatabase.LoadAssetAtPath<ShipData>(BASE_DATA);
        return $"{roles}; damage {ShipRoleRules.TotalDamage(own.Ship, weapons):F0}/s, MC75 " +
               $"{ShipRoleRules.TotalDamage(baseShip, weapons):F0}/s; other role changes: {string.Join("; ", changed)}";
    }

    private static IEnumerable<SerializedProperty> Rows(SerializedProperty array) =>
        Enumerable.Range(0, array.arraySize).Select(array.GetArrayElementAtIndex);

    private static void CloneRow(SerializedProperty array, int source, int target)
    {
        List<int> keys = Rows(array).Select(row => row.FindPropertyRelative("key").intValue).ToList();
        if (keys.Contains(target)) return;
        int donor = keys.IndexOf(source);
        array.InsertArrayElementAtIndex(donor);
        array.GetArrayElementAtIndex(donor + 1).FindPropertyRelative("key").intValue = target;
        array.MoveArrayElement(donor + 1, array.arraySize - 1);
    }

    private static SerializedProperty Entry(SerializedProperty array, object key)
    {
        foreach (SerializedProperty row in Rows(array))
        {
            SerializedProperty k = row.FindPropertyRelative("key");
            if (key is int n ? k.intValue == n : k.stringValue == (string)key) return row.FindPropertyRelative("value");
        }
        SerializedProperty entry = array.GetArrayElementAtIndex(array.arraySize++);
        if (key is int number) entry.FindPropertyRelative("key").intValue = number;
        else entry.FindPropertyRelative("key").stringValue = (string)key;
        return entry.FindPropertyRelative("value");
    }

    private static SerializedObject Load(string path) => new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(path));

    private static void Save(SerializedObject data)
    {
        data.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(data.targetObject);
        // DictionaryWrapper caches its dictionary; clear it so the next read sees the serialized rows.
        foreach (FieldInfo field in data.targetObject.GetType()
                     .GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            for (Type type = field.FieldType; type != null; type = type.BaseType)
                if (type.IsGenericType && type.GetGenericTypeDefinition() ==
                    typeof(Utilities.ScriptUtils.EditorSerialization.DictionaryWrapper<,>))
                    type.GetField("dictionary", BindingFlags.Instance | BindingFlags.NonPublic)
                        .SetValue(field.GetValue(data.targetObject), null);
    }
}
