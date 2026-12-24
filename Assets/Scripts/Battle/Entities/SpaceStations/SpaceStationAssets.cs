using EmpireAtWar.Battle.Economy;

namespace EmpireAtWar.Battle.Entities.SpaceStations
{
    public static class SpaceStationAssets
    {
        private const string VIEW_SUFFIX = "SpaceStationView";

        public static string GetViewKey(FactionDefinition faction) => faction.Key + VIEW_SUFFIX;
    }
}
