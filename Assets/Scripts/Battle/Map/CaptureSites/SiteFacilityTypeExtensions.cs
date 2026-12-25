namespace EmpireAtWar.Battle.Map
{
    public static class SiteFacilityTypeExtensions
    {
        public static bool IsSatellite(SiteFacilityType type) => type is SiteFacilityType.QuadLaserSatellite or
            SiteFacilityType.TurbolaserSatellite or SiteFacilityType.IonSatellite or
            SiteFacilityType.MassDriverSatellite or SiteFacilityType.MissileSatellite or
            SiteFacilityType.RepairSatellite;
    }
}
