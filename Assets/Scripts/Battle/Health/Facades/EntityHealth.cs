using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Health
{
    public static class EntityHealth
    {
        /// <summary>
        /// Full health observer through the health facade. A facade scan per call: hot readers resolve it once per
        /// target and cache it (Q7 P18).
        /// </summary>
        public static IHealthModelObserver Health(this IEntity entity) =>
            entity.GetFacade<IHealthObserverFacade>().Health;
    }
}
