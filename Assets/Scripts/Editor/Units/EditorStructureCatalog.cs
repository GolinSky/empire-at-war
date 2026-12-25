using System;
using System.Linq;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using UnityEditor;

namespace EmpireAtWar.Editor
{
    /// <summary>The platform and mining tables, for editor code and tool scripts that name a structure by key.</summary>
    public static class EditorStructureCatalog
    {
        private const string PLATFORMS_PATH = "Assets/Settings/Data/Factions/Shared/DefendPlatformCatalog.asset";
        private const string FACILITIES_PATH = "Assets/Settings/Data/Factions/Shared/MiningFacilityCatalog.asset";

        public static DefendPlatformCatalog LoadPlatforms() => AssetDatabase.LoadAssetAtPath<DefendPlatformCatalog>(PLATFORMS_PATH);

        public static MiningFacilityCatalog LoadFacilities() => AssetDatabase.LoadAssetAtPath<MiningFacilityCatalog>(FACILITIES_PATH);

        public static DefendPlatformType Platform(string key) =>
            LoadPlatforms().Platforms.FirstOrDefault(platform => platform.Key == key)?.PlatformType
            ?? throw new ArgumentException($"No defend platform has the key '{key}'.", nameof(key));

        public static MiningFacilityType Facility(string key) =>
            LoadFacilities().Facilities.FirstOrDefault(facility => facility.Key == key)?.FacilityType
            ?? throw new ArgumentException($"No mining facility has the key '{key}'.", nameof(key));
    }
}
