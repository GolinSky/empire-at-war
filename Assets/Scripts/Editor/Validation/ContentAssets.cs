using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Core;
using EmpireAtWar.Platform.Assets;
using EmpireAtWar.Platform.Audio;
using EmpireAtWar.Ui.Menu.Skirmish;
using UnityEditor;
using UnityEngine;
using UnityEngine.AddressableAssets;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Editor.Validation
{
    /// <summary>
    /// The root data assets of a game, found by type because each game keeps them in its own folders. A property is null
    /// when the project has no asset of that type, or more than one.
    /// </summary>
    public sealed class ContentAssets
    {
        private const string CONTENT_FOLDER = "Assets";
        private const int STATION_HANGAR_BAYS = 1;

        private AddressableKeys _keys;

        public UnitCatalog Units { get; set; }
        public FactionCatalog Factions { get; set; }
        public WeaponsData Weapons { get; set; }
        public DamageMatrixData DamageMatrix { get; set; }
        public PlanetCatalog Planets { get; set; }
        public PlanetGallery PlanetGallery { get; set; }
        public GameDefaultsData Defaults { get; set; }
        public GameFeaturesData Features { get; set; }
        public SpaceStationData SpaceStation { get; set; }
        public StationLevelData StationLevels { get; set; }
        public ReinforcementData Reinforcement { get; set; }
        public MiningFacilityCatalog MiningFacilities { get; set; }
        public DefendPlatformCatalog DefendPlatforms { get; set; }
        public SuperWeaponCatalog SuperWeapons { get; set; }
        public SuperWeaponData SuperWeaponProfiles { get; set; }
        public ShipAbilityCatalog ShipAbilities { get; set; }
        public CaptureSiteData CaptureSites { get; set; }
        public EconomyData Economy { get; set; }
        public InterfaceSfxData InterfaceSfx { get; set; }
        public ShipSfxData ShipSfx { get; set; }
        public MusicAudioData Music { get; set; }
        public AssetMappingData AssetMapping { get; set; }

        private AddressableKeys Keys => _keys ??= new AddressableKeys(AssetMapping);

        public static ContentAssets Load() => new ContentAssets
        {
            Units = LoadSingle<UnitCatalog>(),
            Factions = LoadSingle<FactionCatalog>(),
            Weapons = LoadSingle<WeaponsData>(),
            DamageMatrix = LoadSingle<DamageMatrixData>(),
            Planets = LoadSingle<PlanetCatalog>(),
            PlanetGallery = LoadSingle<PlanetGallery>(),
            Defaults = LoadSingle<GameDefaultsData>(),
            Features = LoadSingle<GameFeaturesData>(),
            SpaceStation = LoadSingle<SpaceStationData>(),
            StationLevels = LoadSingle<StationLevelData>(),
            Reinforcement = LoadSingle<ReinforcementData>(),
            MiningFacilities = LoadSingle<MiningFacilityCatalog>(),
            DefendPlatforms = LoadSingle<DefendPlatformCatalog>(),
            SuperWeapons = LoadSingle<SuperWeaponCatalog>(),
            SuperWeaponProfiles = LoadSingle<SuperWeaponData>(),
            ShipAbilities = LoadSingle<ShipAbilityCatalog>(),
            CaptureSites = LoadSingle<CaptureSiteData>(),
            Economy = LoadSingle<EconomyData>(),
            InterfaceSfx = LoadSingle<InterfaceSfxData>(),
            ShipSfx = LoadSingle<ShipSfxData>(),
            Music = LoadSingle<MusicAudioData>(),
            AssetMapping = LoadSingle<AssetMappingData>()
        };

        /// <summary>Every root asset with its type; the asset is null when it is missing or not the only one.</summary>
        public IEnumerable<(Type Type, Data Asset)> GetRoots()
        {
            yield return (typeof(UnitCatalog), Units);
            yield return (typeof(FactionCatalog), Factions);
            yield return (typeof(WeaponsData), Weapons);
            yield return (typeof(DamageMatrixData), DamageMatrix);
            yield return (typeof(PlanetCatalog), Planets);
            yield return (typeof(PlanetGallery), PlanetGallery);
            yield return (typeof(GameDefaultsData), Defaults);
            yield return (typeof(GameFeaturesData), Features);
            yield return (typeof(SpaceStationData), SpaceStation);
            yield return (typeof(StationLevelData), StationLevels);
            yield return (typeof(ReinforcementData), Reinforcement);
            yield return (typeof(MiningFacilityCatalog), MiningFacilities);
            yield return (typeof(DefendPlatformCatalog), DefendPlatforms);
            yield return (typeof(SuperWeaponCatalog), SuperWeapons);
            yield return (typeof(SuperWeaponData), SuperWeaponProfiles);
            yield return (typeof(ShipAbilityCatalog), ShipAbilities);
            yield return (typeof(CaptureSiteData), CaptureSites);
            yield return (typeof(EconomyData), Economy);
            yield return (typeof(InterfaceSfxData), InterfaceSfx);
            yield return (typeof(ShipSfxData), ShipSfx);
            yield return (typeof(MusicAudioData), Music);
            yield return (typeof(AssetMappingData), AssetMapping);
        }

        public static string[] FindPaths(Type type) =>
            AssetDatabase.FindAssets("t:" + type.Name, new[] { CONTENT_FOLDER })
                .Select(AssetDatabase.GUIDToAssetPath).ToArray();

        // Empty catalog rows are reported by ContentIdRule; every other rule reads the filled ones.
        public IEnumerable<ShipDefinition> GetShips() => Units.Ships.Where(ship => ship != null);

        public IEnumerable<SquadronDefinition> GetSquadrons() => Units.Squadrons.Where(squadron => squadron != null);

        public IEnumerable<FactionDefinition> GetFactions() => Factions.Factions.Where(faction => faction != null);

        public IEnumerable<PlanetDefinition> GetPlanets() => Planets.Planets.Where(planet => planet != null);

        public bool HasFeature(BattleFeatures feature) => (Features.Enabled & feature) == feature;

        public static T LoadReferenced<T>(string guid) where T : Object =>
            AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid));

        /// <summary>The component on the root of the referenced prefab; null when either is missing.</summary>
        public static T LoadComponent<T>(AssetReferenceGameObject reference) where T : Component =>
            GetRootComponent<T>(LoadReferenced<GameObject>(reference.AssetGUID));

        public bool IsAddressable(string guid) => Keys.Contains(guid);

        public SpaceStation LoadStationView(FactionDefinition faction) =>
            LoadComponentByKey<SpaceStation>(SpaceStationAssets.GetViewKey(faction));

        /// <summary>Stations of every faction plus the platforms and facilities the factions list, each once.</summary>
        public IEnumerable<StructureContent> GetStructures()
        {
            FactionDefinition[] factions = GetFactions().ToArray();
            foreach (FactionDefinition faction in factions)
            {
                yield return new StructureContent(SpaceStationAssets.GetViewKey(faction), SpaceStation,
                    SpaceStation.ComponentData, LoadStationView(faction), STATION_HANGAR_BAYS);
            }

            if (HasFeature(BattleFeatures.DefendPlatforms))
            {
                foreach (DefendPlatformType type in factions.SelectMany(faction => faction.DefendPlatforms).Distinct())
                {
                    DefendPlatformDefinition definition = DefendPlatforms.GetDefinition(type);
                    DefendPlatformData data = LoadByKey<DefendPlatformData>(definition.DataAddress);
                    yield return new StructureContent(definition.Key, data, data == null ? null : data.ComponentData,
                        LoadComponentByKey<DefendPlatform>(definition.ViewAddress), 0);
                }
            }

            if (HasFeature(BattleFeatures.MiningSites))
            {
                foreach (MiningFacilityType type in factions.SelectMany(faction => faction.MiningFacilities).Distinct())
                {
                    MiningFacilityDefinition definition = MiningFacilities.GetDefinition(type);
                    MiningFacilityData data = LoadByKey<MiningFacilityData>(definition.DataAddress);
                    yield return new StructureContent(definition.Key, data, data == null ? null : data.ComponentData,
                        LoadComponentByKey<MiningFacility>(definition.ViewAddress), 0);
                }
            }
        }

        private static T LoadSingle<T>() where T : Data
        {
            string[] paths = FindPaths(typeof(T));
            return paths.Length == 1 ? AssetDatabase.LoadAssetAtPath<T>(paths[0]) : null;
        }

        private T LoadComponentByKey<T>(string key) where T : Component => GetRootComponent<T>(LoadByKey<GameObject>(key));

        private T LoadByKey<T>(string key) where T : Object =>
            Keys.TryGetPath(key, out string path) ? AssetDatabase.LoadAssetAtPath<T>(path) : null;

        // Editor-only inspection of a prefab asset, so the lookup is required.
        private static T GetRootComponent<T>(GameObject prefab) where T : Component =>
            prefab != null && prefab.TryGetComponent(out T component) ? component : null;
    }
}
