using EmpireAtWar.Models.Selection;

namespace EmpireAtWar.Battle.Entities
{
    /// <summary>Read-only selection state of an entity for views that appear only while it is selected.</summary>
    public interface ISelectionObserverFacade : IEntityFacade
    {
        ISelectionModelObserver Selection { get; }
    }
}
