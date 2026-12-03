using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Orders
{
    public static class OrderEntityStatus
    {
        public static bool IsAlive(IEntity entity) =>
            !entity.Status.IsDestroyed && entity.Status.HasUnits;
    }
}
