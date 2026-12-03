using EmpireAtWar.Battle.Orders;

namespace EmpireAtWar.Battle.Entities
{
    public interface ISelectionFacade : IEntityFacade
    {
        SelectionType SelectionType { get; set; }

        void Select(bool isSelected);
    }
}
