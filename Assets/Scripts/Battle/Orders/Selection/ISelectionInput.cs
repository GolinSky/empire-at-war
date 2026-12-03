using System;

namespace EmpireAtWar.Battle.Orders
{
    public interface ISelectionInput
    {
        event Action SelectVisibleRequested;

        event Action SelectAllRequested;

        event Action<bool> SelectSquadronsRequested;

        event Action<bool> SelectShipsRequested;

        bool IsAddToSelectionHeld { get; }
    }
}
