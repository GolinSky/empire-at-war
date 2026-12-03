using EmpireAtWar.Entities.BaseEntity.Orders;

namespace EmpireAtWar.Battle.Entities
{
    public interface IUnitOrderObserverFacade : IEntityFacade
    {
        UnitOrderType CurrentOrder { get; }
        IEntity AttackTarget { get; }
    }
}
