namespace EmpireAtWar.Battle.Entities.SpaceStations
{
    public static class SpaceStationRoles
    {
        public static bool IsPlayerBase(this IEntity entity) => entity.TryGetFacade(out IPlayerBaseFacade _);
    }
}
