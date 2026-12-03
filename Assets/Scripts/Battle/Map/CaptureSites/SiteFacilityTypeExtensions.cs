using System;
using EmpireAtWar.Battle.Entities.DefendPlatforms;

namespace EmpireAtWar.Battle.Map
{
    public static class SiteFacilityTypeExtensions
    {
        public static DefendPlatformType ToSatelliteType(this SiteFacilityType type) => type switch
        {
            SiteFacilityType.QuadLaserSatellite => DefendPlatformType.QuadLaserSatellite,
            SiteFacilityType.TurbolaserSatellite => DefendPlatformType.TurbolaserSatellite,
            SiteFacilityType.IonSatellite => DefendPlatformType.IonSatellite,
            SiteFacilityType.MassDriverSatellite => DefendPlatformType.MassDriverSatellite,
            SiteFacilityType.MissileSatellite => DefendPlatformType.MissileSatellite,
            SiteFacilityType.RepairSatellite => DefendPlatformType.RepairSatellite,
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
        };

        public static bool IsSatellite(SiteFacilityType type) => type is SiteFacilityType.QuadLaserSatellite or
            SiteFacilityType.TurbolaserSatellite or SiteFacilityType.IonSatellite or
            SiteFacilityType.MassDriverSatellite or SiteFacilityType.MissileSatellite or
            SiteFacilityType.RepairSatellite;
    }
}
