using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Platform.Assets;
using EmpireAtWar.Ui.Hud.ShipSelection;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Editor
{
    /// <summary>
    /// Writes one definition asset per <see cref="ShipType"/> and <see cref="SquadronType"/> member from the enum-keyed
    /// registries, then the <see cref="UnitCatalog"/> lists. Temporary: delete it together with the two enums.
    /// </summary>
    [EditorToolInfo("Create or update every unit definition and the unit catalog from the ship and squadron enums.")]
    public static class UnitDefinitionSync
    {
        private const string MENU_PATH = "Tools/Units/Sync Unit Definitions From Enums";
        private const string SHIPS_DATA_PATH = "Assets/Settings/Data/Ship/Shared/ShipsData.asset";
        private const string REINFORCEMENT_DATA_PATH = "Assets/Settings/Data/Reinforcement/ReinforcementData.asset";
        private const string SHIP_UI_DATA_PATH = "Assets/Settings/Data/Models/ShipUi/ShipUiData.asset";
        private const string ASSET_MAPPING_PATH = "Assets/Settings/AssetMappingData.asset";
        private const string CATALOG_PATH = "Assets/Settings/Data/Units/UnitCatalog.asset";
        private const string ASSET_EXTENSION = ".asset";

        private const string ID_FIELD = "id";
        private const string KEY_FIELD = "key";
        private const string ICON_FIELD = "icon";
        private const string VIEW_FIELD = "view";
        private const string PREVIEW_FIELD = "reinforcementPreview";
        private const string DATA_FIELD = "data";
        private const string PRELOAD_VIEW_FIELD = "preloadView";
        private const string SHIPS_FIELD = "ships";
        private const string SQUADRONS_FIELD = "squadrons";
        private const string ASSET_GUID_FIELD = "m_AssetGUID";

        // Their packed first-spawn waits exceeded a frame; other ship views load in the paced warmup.
        private static readonly ShipType[] PRELOADED_SHIP_VIEWS = { KnownShips.CR70, KnownShips.PROVIDENCE };

        [MenuItem(MENU_PATH)]
        public static void SyncFromMenu()
        {
            Debug.Log(Sync());
        }

        /// <summary>Safe to run again: unchanged assets are not written. Returns the created and changed counts.</summary>
        public static string Sync()
        {
            // Every source is read and checked before the first write, so a missing one leaves no partial definition.
            List<UnitSource> ships;
            List<UnitSource> squadrons;
            using (RegistryCopies registries = new RegistryCopies())
            {
                ships = ReadShips(registries);
                squadrons = ReadSquadrons(registries);
            }

            int created = 0;
            int changed = 0;
            ShipDefinition[] shipDefinitions = ships
                .Select(source => Write<ShipDefinition>(source.DefinitionPath, definition => Apply(definition, source),
                    ref created, ref changed))
                .ToArray();
            SquadronDefinition[] squadronDefinitions = squadrons
                .Select(source => Write<SquadronDefinition>(source.DefinitionPath,
                    definition => Apply(definition, source), ref created, ref changed))
                .ToArray();
            Write<UnitCatalog>(CATALOG_PATH, catalog =>
            {
                SetList(catalog.FindProperty(SHIPS_FIELD), shipDefinitions);
                SetList(catalog.FindProperty(SQUADRONS_FIELD), squadronDefinitions);
            }, ref created, ref changed);

            return $"Unit definitions: {ships.Count} ships, {squadrons.Count} squadrons, 1 catalog; " +
                   $"{created} created, {changed} changed.";
        }

        private static List<UnitSource> ReadShips(RegistryCopies registries) =>
            Enum.GetValues(typeof(ShipType)).Cast<ShipType>().OrderBy(type => (int)type)
                .Select(type => ReadSource<ShipData>(type.ToString(), (int)type, nameof(ShipDefinition),
                    () => registries.Ships.GetShipDataPath(type),
                    () => ResolveAddress(registries.Mapping, ShipAssets.GetViewKey(type)),
                    () => registries.Previews.GetSpawnPrefabKey(type), () => registries.Icons.GetShipIcon(type),
                    PRELOADED_SHIP_VIEWS.Contains(type)))
                .ToList();

        private static List<UnitSource> ReadSquadrons(RegistryCopies registries) =>
            Enum.GetValues(typeof(SquadronType)).Cast<SquadronType>().OrderBy(type => (int)type)
                .Select(type => ReadSource<SquadronData>(type.ToString(), (int)type, nameof(SquadronDefinition),
                    () => ResolveAddress(registries.Mapping, SquadronAssets.GetDataKey(type)),
                    () => ResolveAddress(registries.Mapping, SquadronAssets.GetViewKey(type)),
                    () => registries.Previews.GetSpawnPrefabKey(type), () => registries.Icons.GetSquadronIcon(type),
                    false))
                .ToList();

        private static UnitSource ReadSource<TData>(string unit, int id, string definitionSuffix, Func<string> readData,
            Func<string> readView, Func<string> readPreview, Func<Sprite> readIcon, bool preloadView)
            where TData : Object
        {
            string dataGuid = ReadGuid<TData>(unit, DATA_FIELD, readData);
            string dataPath = AssetDatabase.GUIDToAssetPath(dataGuid);
            string folder = dataPath.Substring(0, dataPath.LastIndexOf('/') + 1);
            Sprite icon = Read(unit, ICON_FIELD, readIcon);
            if (icon == null)
            {
                throw new InvalidOperationException($"{unit}: no {ICON_FIELD}.");
            }

            return new UnitSource(folder + unit + definitionSuffix + ASSET_EXTENSION, id, unit, icon, dataGuid,
                ReadGuid<GameObject>(unit, VIEW_FIELD, readView),
                ReadGuid<GameObject>(unit, PREVIEW_FIELD, readPreview), preloadView);
        }

        private static string ReadGuid<TAsset>(string unit, string field, Func<string> read) where TAsset : Object
        {
            string guid = Read(unit, field, read);
            if (AssetDatabase.LoadAssetAtPath<TAsset>(AssetDatabase.GUIDToAssetPath(guid)) == null)
            {
                throw new InvalidOperationException($"{unit}: {field} GUID '{guid}' is not a {typeof(TAsset).Name}.");
            }

            return guid;
        }

        private static T Read<T>(string unit, string field, Func<T> read)
        {
            try
            {
                return read();
            }
            catch (KeyNotFoundException exception)
            {
                // Rethrown with the unit name; the registries only report the missing key.
                throw new InvalidOperationException($"{unit}: no {field} source.", exception);
            }
        }

        // Same order as the runtime: AssetMappingData override first, then the Addressables address.
        private static string ResolveAddress(AssetMappingData mapping, string address)
        {
            string resolved = mapping.GetAssetKey(address);
            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
            if (settings.FindAssetEntry(resolved) != null)
            {
                return resolved;
            }

            AddressableAssetEntry[] entries = settings.groups
                .Where(group => group != null)
                .SelectMany(group => group.entries)
                .Where(entry => entry.address == resolved)
                .ToArray();
            if (entries.Length != 1)
            {
                throw new KeyNotFoundException($"{entries.Length} Addressables entries for '{address}' ({resolved}).");
            }

            return entries[0].guid;
        }

        private static void Apply(SerializedObject definition, UnitSource source)
        {
            definition.FindProperty(ID_FIELD).intValue = source.Id;
            definition.FindProperty(KEY_FIELD).stringValue = source.Key;
            definition.FindProperty(ICON_FIELD).objectReferenceValue = source.Icon;
            SetGuid(definition, DATA_FIELD, source.DataGuid);
            SetGuid(definition, VIEW_FIELD, source.ViewGuid);
            SetGuid(definition, PREVIEW_FIELD, source.PreviewGuid);
            if (definition.targetObject is ShipDefinition)
            {
                definition.FindProperty(PRELOAD_VIEW_FIELD).boolValue = source.PreloadView;
            }
        }

        private static void SetGuid(SerializedObject definition, string field, string guid)
        {
            definition.FindProperty(field).FindPropertyRelative(ASSET_GUID_FIELD).stringValue = guid;
        }

        private static void SetList(SerializedProperty list, IReadOnlyList<UnitDefinition> definitions)
        {
            list.arraySize = definitions.Count;
            for (int i = 0; i < definitions.Count; i++)
            {
                list.GetArrayElementAtIndex(i).objectReferenceValue = definitions[i];
            }
        }

        // Saves only its own asset: a project-wide SaveAssets would also write unrelated dirty assets.
        private static TAsset Write<TAsset>(string path, Action<SerializedObject> apply, ref int created,
            ref int changed) where TAsset : ScriptableObject
        {
            TAsset asset = AssetDatabase.LoadAssetAtPath<TAsset>(path);
            bool isNew = asset == null;
            if (isNew)
            {
                asset = ScriptableObject.CreateInstance<TAsset>();
            }

            SerializedObject serialized = new SerializedObject(asset);
            apply(serialized);
            bool isModified = serialized.ApplyModifiedPropertiesWithoutUndo();
            if (isNew)
            {
                AssetDatabase.CreateAsset(asset, path);
                created++;
            }
            else if (isModified)
            {
                changed++;
            }
            else
            {
                return asset;
            }

            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
            return asset;
        }

        private static TAsset LoadRequired<TAsset>(string path) where TAsset : Object
        {
            TAsset asset = AssetDatabase.LoadAssetAtPath<TAsset>(path);
            return asset != null ? asset : throw new InvalidOperationException($"No {typeof(TAsset).Name} at {path}.");
        }

        // A registry builds its lookup on first read and keeps it, so rows an import tool wrote afterwards stay hidden.
        // A copy starts without that lookup and sees them.
        private sealed class RegistryCopies : IDisposable
        {
            public ShipsData Ships { get; } = Object.Instantiate(LoadRequired<ShipsData>(SHIPS_DATA_PATH));
            public ReinforcementData Previews { get; } =
                Object.Instantiate(LoadRequired<ReinforcementData>(REINFORCEMENT_DATA_PATH));
            public ShipUiData Icons { get; } = Object.Instantiate(LoadRequired<ShipUiData>(SHIP_UI_DATA_PATH));
            public AssetMappingData Mapping { get; } =
                Object.Instantiate(LoadRequired<AssetMappingData>(ASSET_MAPPING_PATH));

            public void Dispose()
            {
                Object.DestroyImmediate(Ships);
                Object.DestroyImmediate(Previews);
                Object.DestroyImmediate(Icons);
                Object.DestroyImmediate(Mapping);
            }
        }

        private readonly struct UnitSource
        {
            public string DefinitionPath { get; }
            public int Id { get; }
            public string Key { get; }
            public Sprite Icon { get; }
            public string DataGuid { get; }
            public string ViewGuid { get; }
            public string PreviewGuid { get; }
            public bool PreloadView { get; }

            public UnitSource(string definitionPath, int id, string key, Sprite icon, string dataGuid, string viewGuid,
                string previewGuid, bool preloadView)
            {
                DefinitionPath = definitionPath;
                Id = id;
                Key = key;
                Icon = icon;
                DataGuid = dataGuid;
                ViewGuid = viewGuid;
                PreviewGuid = previewGuid;
                PreloadView = preloadView;
            }
        }
    }
}
