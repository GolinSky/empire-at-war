using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Platform.Assets;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Editor.Balance
{
    public static class BalanceStructureAdapter
    {
        public static void Register(BalanceRegistration registry)
        {
            AssetMappingData mapping = registry.Resolve<AssetMappingData>();
            foreach (FactionDefinition faction in registry.Resolve<FactionCatalog>().Factions)
            {
                Structure(registry, faction, registry.Resolve<SpaceStationData>(), "Station", "Space station", faction.Key + "SpaceStationView", mapping);
                foreach (MiningFacilityType id in faction.MiningFacilities)
                    Buildable(registry, faction, registry.Resolve<MiningFacilityCatalog>(), (int)id,
                        BalanceAssetResolver.Load<MiningFacilityData>(mapping.GetAssetKey(nameof(MiningFacilityData))), "Mining facility", "MiningFacilityView", mapping);
                DefendPlatformCatalog platforms = registry.Resolve<DefendPlatformCatalog>();
                foreach (DefendPlatformType id in faction.DefendPlatforms)
                {
                    DefendPlatformDefinition platform = platforms.GetDefinition(id);
                    Buildable(registry, faction, platforms, (int)id,
                        BalanceAssetResolver.Load<DefendPlatformData>(mapping.GetAssetKey(platform.DataAddress)), "Defense platform",
                        platform.ViewAddress, mapping);
                }


                CaptureSiteData sites = registry.Resolve<CaptureSiteData>();
                foreach (SiteFacilityType type in sites.GetAllowedFacilities(CaptureSiteKind.Satellite))
                {
                    DefendPlatformType platformType = sites.GetCost(type).DefendPlatform;
                    string key = platforms.GetDefinition(platformType).Key;
                    BalanceUnit satellite = Structure(registry, faction,
                        BalanceAssetResolver.Load<DefendPlatformData>(mapping.GetAssetKey(key + "Data")), key,
                        sites.GetCost(type).Name, key + "View", mapping);
                    satellite.Icon = registry.Resolve<DefendPlatformCatalog>().Get(platformType).Icon;
                    using (SerializedObject serialized = new SerializedObject(sites))
                    {
                        SerializedProperty value = BalanceRegistration.Keyed(serialized, "facilityCosts.keyValue")
                            .Single(row => row.FindPropertyRelative("key").intValue == (int)type).FindPropertyRelative("value");
                        registry.AutoFields(sites, value.propertyPath + ".", "satellite/" + type + "/",
                            "Price BuildTime", BalanceFieldGroup.GlobalData, sites.GetCost(type).Name,
                            BalanceFieldOwner.SharedProfile, true, new[] { satellite });
                    }
                }
                foreach (SuperWeaponType id in faction.SuperWeapons)
                    Buildable(registry, faction, registry.Resolve<SuperWeaponCatalog>(), (int)id, registry.Resolve<SuperWeaponData>(), "Super weapon", "", mapping);
            }
            StationLevels(registry);
            SuperWeapons(registry);
        }

        private static BalanceUnit Structure(BalanceRegistration registry, FactionDefinition faction, Object data, string id,
            string name, string prefabKey, AssetMappingData mapping)
        {
            BalanceUnit unit = new BalanceUnit { Id = faction.Key + "/" + id, Name = name, Faction = faction.Key,
                Class = "Structure", Kind = BalanceUnitKind.Structure, Data = data };
            registry.Units.Add(unit);
            if (prefabKey.Length != 0)
            {
                unit.Prefab = BalanceAssetResolver.Load<GameObject>(mapping.GetAssetKey(prefabKey));
                if (unit.Prefab == null) throw new MissingReferenceException($"Unmapped structure prefab: {prefabKey}");
                BalancePrefabBindings.Register(registry, unit);
                string prefix = BalanceRegistration.Auto("ComponentData") + ".";
                registry.AutoFields(data, prefix, "", "Hull Shields ShieldRegenerateValue ShieldRegenerateDelay Range Delay VisionRange SpawnBlockRadius",
                    BalanceFieldGroup.Combat, name, BalanceFieldOwner.SharedProfile, true, new[] { unit });
                using (SerializedObject serialized = new SerializedObject(data))
                    BalanceUnitAdapter.Health(registry, data, serialized.FindProperty(prefix + "hardPointHealth"), "hardPointHealth", unit);
            }
            if (data is MiningFacilityData)
                registry.AutoFields(data, "", "", "Income", BalanceFieldGroup.GlobalData, name, BalanceFieldOwner.SharedProfile, true, new[] { unit });
            foreach (BalanceField field in registry.FieldsFor(data)) unit.Fields[field.Stat] = field.Key;
            return unit;
        }

        private static void Buildable(BalanceRegistration registry, FactionDefinition faction, Object catalog, int id,
            Object data, string name, string prefabKey, AssetMappingData mapping)
        {
            using (SerializedObject serialized = new SerializedObject(catalog))
            {
                SerializedProperty entry = BalanceRegistration.Keyed(serialized, "entries.keyValue").Single(row => row.FindPropertyRelative("key").intValue == id);
                SerializedProperty value = entry.FindPropertyRelative("value");
                BalanceUnit unit = Structure(registry, faction, data, catalog.GetType().Name + "/" + id,
                    value.FindPropertyRelative(BalanceRegistration.Auto("Name")).stringValue, prefabKey, mapping);
                unit.Icon = (Sprite)value.FindPropertyRelative(BalanceRegistration.Auto("Icon")).objectReferenceValue;
                BalanceUnitAdapter.Economy(registry, serialized, value.propertyPath + ".", "entry/" + id + "/", unit, true);
            }
        }

        private static void StationLevels(BalanceRegistration registry)
        {
            Object levels = registry.Resolve<StationLevelData>();
            SpaceStationData station = registry.Resolve<SpaceStationData>();
            List<BalanceUnit> users = registry.Units.Where(unit => unit.Data == station).ToList();
            foreach (BalanceUnit unit in users)
                registry.AutoFields(station, "", "", "HangarInitialDelay HangarLaunchInterval", BalanceFieldGroup.Hangar, "Station hangar",
                    BalanceFieldOwner.SharedProfile, true, new[] { unit });
            using (SerializedObject serialized = new SerializedObject(levels))
            {
                SerializedProperty entries = serialized.FindProperty("levels");
                for (int level = 1; level <= entries.arraySize; level++)
                    foreach (string name in new[] { "Price", "BuildTime", "UnitCapacity", "MaxCount", "AvailableLevel" })
                        registry.Add(levels, "level/" + level + "/" + name, entries.GetArrayElementAtIndex(level - 1).propertyPath + "." + BalanceRegistration.Auto(name),
                            BalanceFieldGroup.GlobalData, "Station upgrade " + level, BalanceFieldOwner.SharedProfile, true, users);
            }
            using (SerializedObject serialized = new SerializedObject(station))
            {
                SerializedProperty stats = serialized.FindProperty("levelStats");
                for (int level = 1; level <= stats.arraySize; level++)
                    foreach (string name in new[] { "hullMultiplier", "shieldsMultiplier", "shieldRegenerateMultiplier" })
                        registry.Add(station, "level/" + level + "/" + name, stats.GetArrayElementAtIndex(level - 1).propertyPath + "." + name,
                            BalanceFieldGroup.GlobalData, "Station level " + level, BalanceFieldOwner.SharedProfile, true, users, positive: true);
                foreach (SerializedProperty bay in BalanceRegistration.Keyed(serialized, "hangarBays.keyValue"))
                {
                    int faction = bay.FindPropertyRelative("key").intValue;
                    string factionKey = registry.Resolve<FactionCatalog>().Get((FactionType)faction).Key;
                    foreach (string name in new[] { "squadronType", "reserve", "maxActive" })
                        registry.Add(station, "hangar/" + faction + "/" + name, bay.propertyPath + ".value." + name, BalanceFieldGroup.Hangar, "Station " + factionKey,
                            BalanceFieldOwner.FactionEntry, false, users.Where(unit => unit.Faction == factionKey),
                            name == "squadronType" ? typeof(SquadronType) : null);
                }
            }
        }

        private static void SuperWeapons(BalanceRegistration registry)
        {
            SuperWeaponData data = registry.Resolve<SuperWeaponData>();
            using (SerializedObject serialized = new SerializedObject(data))
                foreach (SerializedProperty entry in BalanceRegistration.Keyed(serialized, "profiles.keyValue"))
                {
                    int id = entry.FindPropertyRelative("key").intValue;
                    List<BalanceUnit> users = registry.Units.Where(unit => unit.Id.EndsWith("SuperWeaponCatalog/" + id)).ToList();
                    string key = "super/" + id + "/";
                    SerializedProperty value = entry.FindPropertyRelative("value");
                    BalanceWeaponAdapter.Profile(registry, data, value.FindPropertyRelative("weapon"), key + "weapon/", BalanceFieldGroup.Weapons, registry.Resolve<SuperWeaponCatalog>().GetDefinition((SuperWeaponType)id).Key, users);
                    foreach (string name in new[] { "firingDelay", "stunDuration", "areaDamage", "areaRadius" })
                        registry.Add(data, key + name, value.propertyPath + "." + name, BalanceFieldGroup.GlobalData,
                            registry.Resolve<SuperWeaponCatalog>().GetDefinition((SuperWeaponType)id).Key, BalanceFieldOwner.SharedProfile, true, users);
                }
        }
    }
}
