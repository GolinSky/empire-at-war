using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Core;
using EmpireAtWar.Editor.Validation;
using UnityEditor;
using UnityEditor.AddressableAssets.Settings;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Editor.ContentCreation
{
    /// <summary>
    /// A ship or squadron: definition and data asset, a row in the unit catalog and one in its faction's roster. View,
    /// preview, icon and price stay empty.
    /// </summary>
    public static class UnitCreation
    {
        private const string SHIP_ROSTER_FIELD = "shipRoster";
        private const string SQUADRON_ROSTER_FIELD = "squadronRoster";
        private const string ROSTER_UNIT_FIELD = "unit";
        private const string HEIGHT_TIERS_FIELD = "heightTiers";
        private const string SHIELD_REGEN_TIERS_FIELD = "shieldRegenTiers";

        public static CreatedContent CreateShip(ContentAssets content, AddressableAssetSettings addressables, string name,
            FactionDefinition owner, ShipClass shipClass, string folder)
        {
            ShieldRegenTier shieldRegenTier = GetShieldRegenTier(shipClass);
            ShipDefinition[] roster = GetRoster(owner, content.GetShips()).ToArray();
            ShipData[] siblings = (roster.Length > 0 ? roster : content.GetShips())
                .Select(ship => ContentAssets.LoadReferenced<ShipData>(ship.Data.AssetGUID))
                .Where(data => data != null).ToArray();
            ShipHeightTiersData heightTiers = GetSharedTable<ShipHeightTiersData>(siblings, HEIGHT_TIERS_FIELD);
            ShipShieldRegenTiersData shieldRegenTiers = GetSharedTable<ShipShieldRegenTiersData>(siblings, SHIELD_REGEN_TIERS_FIELD);

            return Create<ShipDefinition, ShipData>(content, addressables, name, owner, folder, content.GetShips(),
                content.GetShips().Select(ship => ship.Data.AssetGUID), "ships", SHIP_ROSTER_FIELD, data =>
                {
                    data.FindProperty(BackingField(nameof(ShipData.ShipClass))).intValue = (int)shipClass;
                    data.FindProperty(BackingField(nameof(ShipData.ShieldRegenTier))).intValue = (int)shieldRegenTier;
                    data.FindProperty(HEIGHT_TIERS_FIELD).objectReferenceValue = heightTiers;
                    data.FindProperty(SHIELD_REGEN_TIERS_FIELD).objectReferenceValue = shieldRegenTiers;
                });
        }

        /// <summary>A fighter squadron with the stats a new <see cref="SquadronData"/> starts with.</summary>
        public static CreatedContent CreateSquadron(ContentAssets content, AddressableAssetSettings addressables, string name,
            FactionDefinition owner, string folder) =>
            Create<SquadronDefinition, SquadronData>(content, addressables, name, owner, folder, content.GetSquadrons(),
                content.GetSquadrons().Select(squadron => squadron.Data.AssetGUID), "squadrons", SQUADRON_ROSTER_FIELD, _ => { });

        internal static IEnumerable<ShipDefinition> GetRoster(FactionDefinition owner, IEnumerable<ShipDefinition> catalog) =>
            catalog.Intersect(SerializedRows.References<ShipDefinition>(owner, SHIP_ROSTER_FIELD, ROSTER_UNIT_FIELD));

        internal static IEnumerable<SquadronDefinition> GetRoster(FactionDefinition owner, IEnumerable<SquadronDefinition> catalog) =>
            catalog.Intersect(SerializedRows.References<SquadronDefinition>(owner, SQUADRON_ROSTER_FIELD, ROSTER_UNIT_FIELD));

        private static CreatedContent Create<TDefinition, TData>(ContentAssets content, AddressableAssetSettings addressables,
            string name, FactionDefinition owner, string folder, IEnumerable<TDefinition> siblings, IEnumerable<string> siblingData,
            string catalogField, string rosterField, Action<SerializedObject> fillData)
            where TDefinition : UnitDefinition where TData : Data
        {
            // Ids are unique inside a category, keys over ships and squadrons.
            ContentIdentity identity = ContentIdentity.Create("unit", name, siblings.Select(unit => unit.Id),
                content.GetShips().Concat<UnitDefinition>(content.GetSquadrons()).Select(unit => unit.Key));
            string definitionPath = ContentAssetWriter.GetFreePath(folder, identity.Key + typeof(TDefinition).Name);
            string dataPath = ContentAssetWriter.GetFreePath(folder, identity.Key + typeof(TData).Name);
            AddressableAssetGroup group = GetDataGroup(addressables, siblingData);

            TData data = ContentAssetWriter.Create<TData>(dataPath, fillData);
            string dataGuid = AssetDatabase.AssetPathToGUID(dataPath);
            addressables.CreateOrMoveEntry(dataGuid, group).SetAddress(data.name);
            EditorUtility.SetDirty(group);

            TDefinition definition = ContentAssetWriter.Create<TDefinition>(definitionPath, asset =>
            {
                asset.FindProperty("id").intValue = identity.Id;
                asset.FindProperty("key").stringValue = identity.Key;
                asset.FindProperty("data.m_AssetGUID").stringValue = dataGuid;
            });
            ContentAssetWriter.AppendRow(content.Units, catalogField, row => row.objectReferenceValue = definition);
            ContentAssetWriter.AppendRow(owner, rosterField, row =>
            {
                row.FindPropertyRelative(ROSTER_UNIT_FIELD).objectReferenceValue = definition;
                SerializedProperty faction = row.FindPropertyRelative("data");
                faction.boxedValue = new FactionData();
                faction.FindPropertyRelative("displayName").stringValue = identity.DisplayName;
                faction.FindPropertyRelative(BackingField(nameof(FactionData.Name))).stringValue = identity.DisplayName;
                faction.FindPropertyRelative(BackingField(nameof(FactionData.MaxCount))).intValue = 1;
                faction.FindPropertyRelative(BackingField(nameof(FactionData.AvailableLevel))).intValue = 1;
            });
            return new CreatedContent(identity, definition, data);
        }

        // The definition loads its data by reference, so the data needs an Addressables entry; the definition does not.
        private static AddressableAssetGroup GetDataGroup(AddressableAssetSettings addressables, IEnumerable<string> siblingData)
        {
            AddressableAssetGroup group = ContentSiblings.GetMostCommon(siblingData.Select(guid => addressables.FindAssetEntry(guid))
                .Where(entry => entry != null).Select(entry => entry.parentGroup));
            return group != null ? group : addressables.DefaultGroup;
        }

        private static T GetSharedTable<T>(IEnumerable<ShipData> siblings, string field) where T : Object =>
            ContentSiblings.GetSharedAsset(siblings.Select(data => SerializedRows.Reference<T>(data, field)));

        private static ShieldRegenTier GetShieldRegenTier(ShipClass shipClass) => shipClass switch
        {
            ShipClass.Corvette => ShieldRegenTier.Corvette,
            ShipClass.Frigate => ShieldRegenTier.Frigate,
            ShipClass.Cruiser => ShieldRegenTier.Cruiser,
            ShipClass.HeavyCruiser => ShieldRegenTier.HeavyCruiser,
            ShipClass.Capital => ShieldRegenTier.Capital,
            ShipClass.BattleCruiser => ShieldRegenTier.BattleCruiser,
            ShipClass.Dreadnought => ShieldRegenTier.Dreadnought,
            _ => throw new ContentCreationException($"{shipClass} is not a ship size class.")
        };

        private static string BackingField(string property) => $"<{property}>k__BackingField";
    }
}
