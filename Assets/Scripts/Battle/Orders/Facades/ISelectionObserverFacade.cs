using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Orders;

namespace EmpireAtWar.Battle.Orders
{
    /// <summary>Read-only selection state of an entity for views that appear only while it is selected.</summary>
    public interface ISelectionObserverFacade : IEntityFacade
    {
        ISelectionModelObserver Selection { get; }
    }
}
