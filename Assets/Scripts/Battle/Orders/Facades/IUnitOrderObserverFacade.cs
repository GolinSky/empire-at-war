using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Orders;

namespace EmpireAtWar.Battle.Orders
{
    public interface IUnitOrderObserverFacade : IEntityFacade
    {
        UnitOrderType CurrentOrder { get; }
        IEntity AttackTarget { get; }
    }
}
