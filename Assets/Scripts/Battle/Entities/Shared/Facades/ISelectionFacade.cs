using EmpireAtWar.Services.Selection;

namespace EmpireAtWar.Battle.Entities
{
    public interface ISelectionFacade : IEntityFacade
    {
        SelectionType SelectionType { get; set; }

        void Select(bool isSelected);
    }
}
