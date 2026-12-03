
namespace EmpireAtWar.Battle.Orders
{
    public interface ISelectionSubject
    {
        ISelectionContext PlayerSelectionContext { get; }
        ISelectionContext OtherSelectionContext { get; }
        SelectionScope UpdatedScope { get; }
        bool IsPruningSelection { get; }
    }
}
