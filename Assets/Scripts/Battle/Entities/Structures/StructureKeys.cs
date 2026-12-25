using System.Collections.Generic;
using System.Globalization;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;

namespace EmpireAtWar.Battle.Entities.Structures
{
    /// <summary>
    /// Key of each defend platform and mining facility for request ids, telemetry, logs and labels, which have no
    /// catalog. Filled when a battle registers its data; request ids and the AI code that compares them must both read
    /// it.
    /// </summary>
    public static class StructureKeys
    {
        private static readonly Dictionary<DefendPlatformType, string> _platforms = new Dictionary<DefendPlatformType, string>();
        private static readonly Dictionary<MiningFacilityType, string> _facilities = new Dictionary<MiningFacilityType, string>();

        public static void Register(DefendPlatformCatalog platforms, MiningFacilityCatalog facilities)
        {
            foreach (DefendPlatformDefinition platform in platforms.Platforms)
            {
                _platforms[platform.PlatformType] = platform.Key;
            }

            foreach (MiningFacilityDefinition facility in facilities.Facilities)
            {
                _facilities[facility.FacilityType] = facility.Key;
            }
        }

        /// <summary>The platform's key; the plain id number when no row has it, because a log row must never stop a battle.</summary>
        public static string Get(DefendPlatformType platform) => _platforms.TryGetValue(platform, out string key)
            ? key
            : ((int)platform).ToString(CultureInfo.InvariantCulture);

        public static string Get(MiningFacilityType facility) => _facilities.TryGetValue(facility, out string key)
            ? key
            : ((int)facility).ToString(CultureInfo.InvariantCulture);
    }
}
