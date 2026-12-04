using System;
using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.Orders
{
    public interface ISelectionModelObserver : IModelObserver
    {
        event Action<bool> OnSelected;

        bool IsSelected { get; }
    }
}
