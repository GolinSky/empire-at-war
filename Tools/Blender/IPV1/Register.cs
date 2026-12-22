using System;
using System.Linq;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;

/// <summary>Adds the IPV-1 to every shared registry. Reads live state and touches only its own entries; safe to rerun.</summary>
public static class RegisterIPV1
{
    const int SHIP_ID = 501;
    const int SOUND_DONOR = 301; // Corellian Corvette; CR70 has no sound entries of its own
    const string VIEW = "Assets/Prefabs/Models/Ships/Pirate/View/IPV1ShipView.prefab";
    const string DATA = "Assets/Settings/Data/Ship/Pirate/IPV1ShipData.asset";
    const string WRECK = "Assets/Prefabs/Models/Wrecks/IPV1WreckView.prefab";
    const string PREVIEW = "Assets/Prefabs/Ui/Reinforcement/IPV1ReinforcementView.prefab";
    const string ICON = "Assets/Art/Textures/Ui/Icons/ShipIcon/Pirate/IPV1Icon.png";

    public static string Main()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode required.");
        // Every faction can own the ship: generic View group, like the other views without a single faction.
        Address(VIEW, "View", "IPV1ShipView"); Address(WRECK, "View", "IPV1WreckView"); Address(PREVIEW, "View", "IPV1ReinforcementView");
        Address(DATA, "Data", "IPV1ShipData"); Address(ICON, "SharedIcons", ICON);

        var mapping = Load("Assets/Settings/AssetMappingData.asset");
        foreach (var (key, path) in new[] { ("IPV1ShipView", VIEW), ("IPV1ShipData", DATA) })
            Entry(mapping.FindProperty("assetMappings.keyValue"), k => k.stringValue == key, k => k.stringValue = key)
                .FindPropertyRelative("m_AssetGUID").stringValue = Guid(path);
        Save(mapping);

        var ships = Load("Assets/Settings/Data/Ship/Shared/ShipsData.asset");
        Entry(ships, "shipsData").FindPropertyRelative("m_AssetGUID").stringValue = Guid(DATA); Save(ships);

        var reinforcement = Load("Assets/Settings/Data/Reinforcement/ReinforcementData.asset");
        Entry(reinforcement, "spawnShipWrapper").FindPropertyRelative("m_AssetGUID").stringValue = Guid(PREVIEW); Save(reinforcement);

        var icon = AssetDatabase.LoadAssetAtPath<Sprite>(ICON);
        var ui = Load("Assets/Settings/Data/Models/ShipUi/ShipUiData.asset");
        Entry(ui, "shipIconWrapper").objectReferenceValue = icon; Save(ui);

        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(icon, out string iconGuid, out long iconId);
        string iconKey = iconGuid + ":" + iconId;
        var tooltips = Load("Assets/Settings/Data/Tooltip/TooltipIconData.asset");
        var icons = tooltips.FindProperty("icons");
        var row = Enumerable.Range(0, icons.arraySize).Select(i => icons.GetArrayElementAtIndex(i)).FirstOrDefault(r => r.FindPropertyRelative("key").stringValue == iconKey);
        if (row == null) { icons.arraySize++; row = icons.GetArrayElementAtIndex(icons.arraySize - 1); }
        row.FindPropertyRelative("key").stringValue = iconKey; row.FindPropertyRelative("sprite").objectReferenceValue = icon; Save(tooltips);

        var sounds = Load("Assets/Settings/Data/Models/Audio/ShipSfxData.asset");
        foreach (var field in new[] { "ships", "shipVoices" })
        {
            var array = sounds.FindProperty(field + ".keyValue");
            var rows = Enumerable.Range(0, array.arraySize).ToArray();
            if (rows.Any(i => array.GetArrayElementAtIndex(i).FindPropertyRelative("key").intValue == SHIP_ID)) continue;
            int donor = rows.Single(i => array.GetArrayElementAtIndex(i).FindPropertyRelative("key").intValue == SOUND_DONOR);
            array.InsertArrayElementAtIndex(donor); // duplicates the donor entry
            array.GetArrayElementAtIndex(donor + 1).FindPropertyRelative("key").intValue = SHIP_ID;
            array.MoveArrayElement(donor + 1, array.arraySize - 1);
        }
        Save(sounds);
        AssetDatabase.SaveAssets();
        return "Registered IPV-1 = " + SHIP_ID + ", icon key " + iconKey;
    }

    static void Address(string path, string groupName, string address)
    {
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        var group = settings.FindGroup(groupName);
        settings.CreateOrMoveEntry(Guid(path), group).address = address;
        EditorUtility.SetDirty(group); EditorUtility.SetDirty(settings);
    }

    static SerializedProperty Entry(SerializedObject asset, string wrapper) =>
        Entry(asset.FindProperty(wrapper + ".keyValue"), k => k.intValue == SHIP_ID, k => k.intValue = SHIP_ID);

    static SerializedProperty Entry(SerializedProperty array, Func<SerializedProperty, bool> matches, Action<SerializedProperty> assign)
    {
        for (int i = 0; i < array.arraySize; i++)
            if (matches(array.GetArrayElementAtIndex(i).FindPropertyRelative("key"))) return array.GetArrayElementAtIndex(i).FindPropertyRelative("value");
        array.arraySize++;
        var row = array.GetArrayElementAtIndex(array.arraySize - 1);
        assign(row.FindPropertyRelative("key"));
        return row.FindPropertyRelative("value");
    }

    static string Guid(string path)
    {
        string guid = AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets);
        if (string.IsNullOrEmpty(guid)) throw new InvalidOperationException("Missing asset " + path);
        return guid;
    }

    static SerializedObject Load(string path) => new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(path));
    static void Save(SerializedObject data) { data.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(data.targetObject); }
}
