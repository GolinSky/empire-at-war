namespace EmpireAtWar.Battle.Map
{
    /// <summary>How many capture sites a Survival map has; the generator and the save check share it.</summary>
    internal static class SurvivalSiteCounts
    {
        internal const int SATELLITE_PADS_PER_POINT = 3;

        internal static int GetSiteCount(MapSizeSettings size, bool useLegacyMiningLayout) =>
            size.SurvivalMiningSiteCount * (SATELLITE_PADS_PER_POINT +
                (useLegacyMiningLayout ? SATELLITE_PADS_PER_POINT : 1));
    }
}
