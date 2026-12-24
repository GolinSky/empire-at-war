using System;
using System.IO;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using Object = UnityEngine.Object;

// Writes only the Assault Fighter's own rows in the shared registries; safe to re-run.
// unity command script run --file Tools/Blender/AssaultFighter/Register.cs --entry AssaultFighterRegister.Apply --json
public static class AssaultFighterRegister
{
    private const string STEM = "AssaultFighter";
    private const string VIEW = "Assets/Prefabs/Models/Squadrons/AssaultFighterSquadronView.prefab";
    private const string DATA = "Assets/Settings/Data/Squadron/AssaultFighterSquadronData.asset";
    private const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/AssaultFighterReinforcementView.prefab";
    private const string ICON = "Assets/Art/Textures/Ui/Icons/SquadronIcon/Underworld/AssaultFighterIcon.png";
    private const int SQUADRON = (int)KnownSquadrons.ASSAULT_FIGHTER;
    private const int SFX_DONOR = (int)KnownSquadrons.T_WING;

    public static object Apply()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode only.");
        var icon = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(icon, out string iconGuid, out long iconId);
        string iconKey = iconGuid + ":" + iconId;

        var weapons = Load("Assets/Settings/Data/Models/Weapon/WeaponsData.asset");
        var weapon = Row(weapons.FindProperty("weapons"), "weaponType", (int)EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("AssaultFighterLaser"));
        weapon.FindPropertyRelative("displayName").stringValue = "Light Fighter Laser Cannon";
        weapon.FindPropertyRelative("family").intValue = (int)EmpireAtWar.Editor.EditorWeaponCatalog.Family("FighterLaser");
        weapon.FindPropertyRelative("caliber").intValue = (int)WeaponCaliber.Light;
        weapon.FindPropertyRelative("mount").intValue = 1;
        weapon.FindPropertyRelative("scope").intValue = (int)WeaponScope.Unit;
        weapon.FindPropertyRelative("faction").intValue = (int)KnownFactions.UNDERWORLD;
        weapon.FindPropertyRelative("unit").stringValue = STEM;
        weapon.FindPropertyRelative("damageMultiplier").floatValue = 4.1f;
        weapon.FindPropertyRelative("reloadMultiplier").floatValue = 1f;
        weapon.FindPropertyRelative("rangeMultiplier").floatValue = 1f;
        weapon.FindPropertyRelative("reason").stringValue =
            "Cheap squadron layer: five craft reach the damage of the T-Wing, A-6 and Clone Z-95 squadrons. Red bolts as in the source game.";
        weapon.FindPropertyRelative("overrideVisual").boolValue = false;
        weapon.FindPropertyRelative("shotPrefab").objectReferenceValue = null;
        weapon.FindPropertyRelative("beamPrefab").objectReferenceValue = null;
        weapon.FindPropertyRelative("projectileSpeed").floatValue = 0f;
        weapon.FindPropertyRelative("size").vector3Value = Vector3.one;
        weapon.FindPropertyRelative("overrideColor").boolValue = true;
        weapon.FindPropertyRelative("color").colorValue = new Color(1f, 0.04f, 0f, 1f);
        Save(weapons);

        var mapping = Load("Assets/Settings/AssetMappingData.asset");
        foreach (string path in new[] { VIEW, DATA })
            SetReference(Row(mapping.FindProperty("assetMappings.keyValue"), Path.GetFileNameWithoutExtension(path)), path);
        Save(mapping);
        var reinforcement = Load("Assets/Settings/Data/Reinforcement/ReinforcementData.asset");
        SetReference(Row(reinforcement.FindProperty("spawnSquadronWrapper.keyValue"), "key", SQUADRON), PREVIEW);
        Save(reinforcement);
        var ui = Load("Assets/Settings/Data/Models/ShipUi/ShipUiData.asset");
        Row(ui.FindProperty("squadronIconWrapper.keyValue"), "key", SQUADRON).FindPropertyRelative("value").objectReferenceValue = icon;
        Save(ui);
        var tooltip = Load("Assets/Settings/Data/Tooltip/TooltipIconData.asset");
        Row(tooltip.FindProperty("icons"), iconKey).FindPropertyRelative("sprite").objectReferenceValue = icon;
        Save(tooltip);

        var audio = Load("Assets/Settings/Data/Models/Audio/ShipSfxData.asset");
        var sounds = audio.FindProperty("squadrons.keyValue");
        if (Find(sounds, "key", SQUADRON) < 0)
        {
            int donor = Find(sounds, "key", SFX_DONOR);
            sounds.InsertArrayElementAtIndex(donor);
            sounds.GetArrayElementAtIndex(donor + 1).FindPropertyRelative("key").intValue = SQUADRON;
            sounds.MoveArrayElement(donor + 1, sounds.arraySize - 1);
        }
        Save(audio);

        var faction = Load("Assets/Settings/Data/Factions/Underworld/UnderworldFaction.asset");
        var unit = Row(faction.FindProperty("squadrons.keyValue"), "key", SQUADRON).FindPropertyRelative("value");
        unit.FindPropertyRelative("displayName").stringValue = "Assault Fighter";
        unit.FindPropertyRelative("description").stringValue = "";
        unit.FindPropertyRelative("role").stringValue = "Fighter / Budget early fighter";
        unit.FindPropertyRelative("iconKey").stringValue = iconKey;
        unit.FindPropertyRelative("isHero").boolValue = false;
        unit.FindPropertyRelative("isUnique").boolValue = false;
        unit.FindPropertyRelative("<Name>k__BackingField").stringValue = "Black Sun Assault Fighter Squadron";
        unit.FindPropertyRelative("<Icon>k__BackingField").objectReferenceValue = icon;
        foreach (var (name, value) in new[] { ("MaxCount", 10), ("AvailableLevel", 1), ("Price", 300), ("BuildTime", 8), ("UnitCapacity", 1) })
        {
            var field = unit.FindPropertyRelative("<" + name + ">k__BackingField");
            if (field.propertyType == SerializedPropertyType.Float) field.floatValue = value; else field.intValue = value;
        }
        Save(faction);

        // The enemy AI buys only units its job list names: the cheap fighter below the StarViper.
        var jobs = Load("Assets/Settings/Data/AI/FleetJobs/UnderworldFleetJobs.asset");
        var job = Row(jobs.FindProperty("entries"), "squadron", SQUADRON);
        job.FindPropertyRelative("job").intValue = (int)EmpireAtWar.Battle.EnemyAi.FleetJob.FighterCover;
        job.FindPropertyRelative("grade").intValue = (int)EmpireAtWar.Battle.EnemyAi.FleetJobGrade.Cheap;
        job.FindPropertyRelative("ship").intValue = 0;
        Save(jobs);

        var settings = AddressableAssetSettingsDefaultObject.Settings;
        foreach (var (path, group, address) in new[] {
            (VIEW, "UnderworldUnitViews", STEM + "SquadronView"), (PREVIEW, "UnderworldUnitViews", STEM + "ReinforcementView"),
            (DATA, "Data", STEM + "SquadronData"), (ICON, "SharedIcons", ICON) })
        {
            var entry = settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(path), settings.FindGroup(group));
            entry.address = address;
            EditorUtility.SetDirty(entry.parentGroup);
        }
        AssetDatabase.SaveAssets();
        return "Registered squadron " + SQUADRON + " with weapon " + (int)EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("AssaultFighterLaser");
    }

    private static void SetReference(SerializedProperty row, string path) =>
        row.FindPropertyRelative("value.m_AssetGUID").stringValue = AssetDatabase.AssetPathToGUID(path);

    private static int Find(SerializedProperty array, string field, int key) =>
        Enumerable.Range(0, array.arraySize).Where(i => array.GetArrayElementAtIndex(i).FindPropertyRelative(field).intValue == key)
            .DefaultIfEmpty(-1).First();

    private static SerializedProperty Row(SerializedProperty array, string field, int key)
    {
        int index = Find(array, field, key);
        if (index < 0) { index = array.arraySize; array.arraySize++; }
        var row = array.GetArrayElementAtIndex(index);
        row.FindPropertyRelative(field).intValue = key;
        return row;
    }

    private static SerializedProperty Row(SerializedProperty array, string key)
    {
        int index = Enumerable.Range(0, array.arraySize)
            .Where(i => array.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue == key).DefaultIfEmpty(-1).First();
        if (index < 0) { index = array.arraySize; array.arraySize++; }
        var row = array.GetArrayElementAtIndex(index);
        row.FindPropertyRelative("key").stringValue = key;
        return row;
    }

    private static SerializedObject Load(string path) => new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(path));
    private static void Save(SerializedObject data) { data.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(data.targetObject); }
}
