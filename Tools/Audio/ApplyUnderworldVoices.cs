using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Platform.Audio;
using UnityEditor;
using UnityEngine;

// Underworld speech from UnderworldVoiceManifest.json. Re-runnable, touches only Underworld rows.
// Apply: import settings of the clips, then ShipSfxData and InterfaceSfxData rows. Verify: checks the saved assets.
public static class UnderworldVoices
{
    private const string MANIFEST = "Tools/Audio/UnderworldVoiceManifest.json";
    private const string SHIP_SFX = "Assets/Settings/Data/Models/Audio/ShipSfxData.asset";
    private const string INTERFACE_SFX = "Assets/Settings/Data/Models/Audio/InterfaceSfxData.asset";
    private const string VOICE_PEER = "Assets/Audio/Voices/UnitDialogue/Rebellion/Corvette/U000_COR0101_ENG.wav";
    private const string ENGINE_PEER = "Assets/Audio/SFX/Engines/Y/EGL_Y_WING_1.WAV";
    private const int UNDERWORLD = 4;
    private const string UNDERWORLD_KEY = "Underworld";
    private const int STAR_VIPER = 400;
    // Same loudness as the Y-Wing engine loop (0.24) after comparing the RMS of the two recordings.
    private const float STAR_VIPER_ENGINE_VOLUME = 0.21f;
    private static readonly string[] ACTIONS = { "selection", "move", "attack", "alarm" };

    [Serializable] public class Set
    {
        public string name, kind, ready;
        public int key;
        public string[] selection, move, attack, alarm;
        public string[] Clips(string action) => action switch
        {
            "selection" => selection, "move" => move, "attack" => attack, "alarm" => alarm,
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, null)
        };
    }
    [Serializable] public class Slot { public string field; public string[] clips; }
    [Serializable] public class ClipEntry { public string asset, @event, source, sha256, subtitle; }
    [Serializable] public class Manifest { public Set[] sets; public Slot[] announcer; public string menu, starViperEngine; public ClipEntry[] clips; }

    public static string Apply()
    {
        Manifest manifest = Read();
        AssetDatabase.Refresh();
        AssetDatabase.StartAssetEditing();
        try
        {
            foreach (ClipEntry entry in manifest.clips) CopySettings(entry.asset, Peer(manifest, entry.asset));
        }
        finally { AssetDatabase.StopAssetEditing(); }

        var ships = new SerializedObject(AssetDatabase.LoadMainAssetAtPath(SHIP_SFX));
        foreach (Set set in manifest.sets)
        {
            SerializedProperty voices = Row(ships.FindProperty(VoiceRows(set)), set.key, true).FindPropertyRelative("value");
            foreach (string action in ACTIONS) SetArray(voices.FindPropertyRelative(action + ".array"), set.Clips(action));
            if (set.kind != "faction")
                Row(ships.FindProperty(UnitRows(set)), set.key, false).FindPropertyRelative("value.ready").objectReferenceValue = Clip(set.ready);
        }
        SerializedProperty engine = Row(ships.FindProperty("squadrons.keyValue"), STAR_VIPER, false).FindPropertyRelative("value.engine");
        engine.FindPropertyRelative("clip").objectReferenceValue = Clip(manifest.starViperEngine);
        engine.FindPropertyRelative("clips.array").arraySize = 0;
        engine.FindPropertyRelative("volume").floatValue = STAR_VIPER_ENGINE_VOLUME;
        Save(ships);

        var hud = new SerializedObject(AssetDatabase.LoadMainAssetAtPath(INTERFACE_SFX));
        SerializedProperty announcer = Row(hud.FindProperty("factionAnnouncers.keyValue"), UNDERWORLD, false).FindPropertyRelative("value");
        foreach (Slot slot in manifest.announcer)
        {
            SerializedProperty field = announcer.FindPropertyRelative(slot.field);
            if (field.propertyType == SerializedPropertyType.ObjectReference) field.objectReferenceValue = Clip(slot.clips.Single());
            else SetArray(field.FindPropertyRelative("array"), slot.clips);
        }
        MenuSelectionClip(hud).objectReferenceValue = Clip(manifest.menu);
        Save(hud);
        AssetDatabase.SaveAssets();
        return $"applied {manifest.sets.Length} voice sets, {manifest.announcer.Length} announcer slots, {manifest.clips.Length} clips";
    }

    public static string Verify()
    {
        Manifest manifest = Read();
        var errors = new List<string>();
        void Check(bool ok, string message) { if (!ok) errors.Add(message); }
        var known = new HashSet<string>(manifest.clips.Select(c => c.asset));

        foreach (ClipEntry entry in manifest.clips)
        {
            Check(AssetDatabase.LoadAssetAtPath<AudioClip>(entry.asset) != null, "no clip " + entry.asset);
            using (var sha = System.Security.Cryptography.SHA256.Create())
            using (FileStream file = File.OpenRead(entry.asset))
                Check(BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant() == entry.sha256, "source hash " + entry.asset);
            Check(SameSettings(entry.asset, Peer(manifest, entry.asset)), "import settings " + entry.asset);
        }

        void CheckClips(SerializedProperty array, string[] expected, string slot)
        {
            Check(expected.Length > 0, slot + " is empty in the manifest");
            string[] saved = Enumerable.Range(0, array.arraySize)
                .Select(i => AssetDatabase.GetAssetPath(array.GetArrayElementAtIndex(i).objectReferenceValue)).ToArray();
            Check(saved.SequenceEqual(expected), slot + " differs from the manifest");
            Check(saved.All(path => path.Contains("/Underworld/") && known.Contains(path)), slot + " has a clip of another faction");
        }

        var ships = new SerializedObject(AssetDatabase.LoadMainAssetAtPath(SHIP_SFX));
        foreach (Set set in manifest.sets)
        {
            Check(Count(ships.FindProperty(VoiceRows(set)), set.key) == 1, set.name + " voice row count");
            SerializedProperty voices = Row(ships.FindProperty(VoiceRows(set)), set.key, false).FindPropertyRelative("value");
            foreach (string action in ACTIONS) CheckClips(voices.FindPropertyRelative(action + ".array"), set.Clips(action), set.name + "." + action);
            if (set.kind == "faction") continue;
            string ready = AssetDatabase.GetAssetPath(Row(ships.FindProperty(UnitRows(set)), set.key, false).FindPropertyRelative("value.ready").objectReferenceValue);
            Check(ready == set.ready && ready.Contains("/Underworld/"), set.name + ".ready");
        }

        var roster = new SerializedObject(AssetDatabase.LoadMainAssetAtPath("Assets/Settings/Data/Factions/Underworld/UnderworldFaction.asset"));
        foreach (string kind in new[] { "ship", "squadron" })
        {
            SerializedProperty units = roster.FindProperty(kind + "Roster");
            Check(units.arraySize > 0, "empty roster " + kind);
            for (int i = 0; i < units.arraySize; i++)
            {
                int key = ((UnitDefinition)units.GetArrayElementAtIndex(i).FindPropertyRelative("unit").objectReferenceValue).Id;
                Check(Count(ships.FindProperty(kind + "Voices.keyValue"), key) == 1, $"roster {kind} {key} has no voice row");
            }
        }

        var hud = new SerializedObject(AssetDatabase.LoadMainAssetAtPath(INTERFACE_SFX));
        SerializedProperty announcer = Row(hud.FindProperty("factionAnnouncers.keyValue"), UNDERWORLD, false).FindPropertyRelative("value");
        var slots = manifest.announcer.ToDictionary(s => s.field);
        foreach (var field in typeof(FactionAnnouncerSet).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic))
        {
            if (!slots.TryGetValue(field.Name, out Slot slot)) { Check(false, "announcer slot not mapped: " + field.Name); continue; }
            SerializedProperty saved = announcer.FindPropertyRelative(field.Name);
            if (field.FieldType != typeof(AudioClip)) CheckClips(saved.FindPropertyRelative("array"), slot.clips, field.Name);
            else Check(AssetDatabase.GetAssetPath(saved.objectReferenceValue) == slot.clips.Single() && slot.clips[0].Contains("/Underworld/"), "announcer " + field.Name);
        }
        string menu = AssetDatabase.GetAssetPath(MenuSelectionClip(hud).objectReferenceValue);
        Check(menu == manifest.menu && menu.Contains("/Underworld/"), "menu faction sound");
        return errors.Count == 0 ? $"OK: {manifest.clips.Length} clips, {manifest.sets.Length} voice sets, {slots.Count} announcer slots, menu sound"
            : "FAILED:\n" + string.Join("\n", errors);
    }

    private static Manifest Read() => Newtonsoft.Json.JsonConvert.DeserializeObject<Manifest>(File.ReadAllText(MANIFEST));
    private static string Peer(Manifest manifest, string asset) => asset == manifest.starViperEngine ? ENGINE_PEER : VOICE_PEER;
    private static string VoiceRows(Set set) => set.kind == "faction" ? "voices.keyValue" : set.kind + "Voices.keyValue";
    private static string UnitRows(Set set) => set.kind + "s.keyValue";
    private static AudioClip Clip(string path) => AssetDatabase.LoadAssetAtPath<AudioClip>(path)
        ? AssetDatabase.LoadAssetAtPath<AudioClip>(path) : throw new FileNotFoundException(path);

    private static void CopySettings(string asset, string peer)
    {
        var target = (AudioImporter)AssetImporter.GetAtPath(asset);
        var source = (AudioImporter)AssetImporter.GetAtPath(peer);
        if (SameSettings(asset, peer)) return;
        target.defaultSampleSettings = source.defaultSampleSettings;
        target.forceToMono = source.forceToMono;
        target.loadInBackground = source.loadInBackground;
        target.ambisonic = source.ambisonic;
        target.SaveAndReimport();
    }

    private static bool SameSettings(string asset, string peer)
    {
        var a = (AudioImporter)AssetImporter.GetAtPath(asset);
        var b = (AudioImporter)AssetImporter.GetAtPath(peer);
        return a.defaultSampleSettings.Equals(b.defaultSampleSettings) && a.forceToMono == b.forceToMono
            && a.loadInBackground == b.loadInBackground && a.ambisonic == b.ambisonic;
    }

    private static SerializedProperty MenuSelectionClip(SerializedObject hud)
    {
        SerializedProperty rows = hud.FindProperty("factionSelections");
        return Enumerable.Range(0, rows.arraySize).Select(rows.GetArrayElementAtIndex)
            .Single(row => row.FindPropertyRelative("factionKey").stringValue == UNDERWORLD_KEY).FindPropertyRelative("clip");
    }

    private static int Count(SerializedProperty rows, int key) => Enumerable.Range(0, rows.arraySize)
        .Count(i => rows.GetArrayElementAtIndex(i).FindPropertyRelative("key").intValue == key);

    private static SerializedProperty Row(SerializedProperty rows, int key, bool create)
    {
        for (int i = 0; i < rows.arraySize; i++)
            if (rows.GetArrayElementAtIndex(i).FindPropertyRelative("key").intValue == key) return rows.GetArrayElementAtIndex(i);
        if (!create) throw new InvalidOperationException($"No row {key} in {rows.propertyPath}");
        rows.arraySize++;
        SerializedProperty row = rows.GetArrayElementAtIndex(rows.arraySize - 1);
        row.FindPropertyRelative("key").intValue = key;
        return row;
    }

    private static void SetArray(SerializedProperty array, string[] clips)
    {
        array.arraySize = clips.Length;
        for (int i = 0; i < clips.Length; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = Clip(clips[i]);
    }

    private static void Save(SerializedObject asset)
    {
        asset.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(asset.targetObject);
    }
}
