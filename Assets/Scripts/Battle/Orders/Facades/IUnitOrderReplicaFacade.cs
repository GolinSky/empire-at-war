using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Orders;

namespace EmpireAtWar.Battle.Orders
{
    /// <summary>
    /// Online: the host's current order of a unit, shown on clients, which do not run most orders themselves.
    /// <see cref="OrderRevision"/> changes with every new order, even one of the same type. Not used by gameplay.
    /// </summary>
    public interface IUnitOrderReplicaFacade : IEntityFacade
    {
        UnitOrderType CurrentOrder { get; }
        /// <summary>Host: the attack-order target sent with the order (automatic abilities on clients read it).</summary>
        IEntity AttackTarget { get; }
        int OrderRevision { get; }

        /// <summary>Client: the host's order and attack target; <paramref name="isNewOrder"/> when it was just given
        /// (voice lines).</summary>
        void ApplyReplicaOrder(UnitOrderType order, IEntity attackTarget, bool isNewOrder);
    }
}
