using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.Economy
{
    public interface IProductionModelObserver : IModelObserver, IFactionLevelObserver
    {
        event Action<IReadOnlyList<ProductionQueueSnapshot>> OnProductionChanged;

        event Action<UnitRequest> OnUnitCompleted;

        event Action<SelectionType> OnSelectionTypeChanged;

        SelectionType SelectionType { get; }
        /// <summary>The selected base is the second station, so its own level-up card shows instead of the main one.</summary>
        bool IsSecondStationSelected { get; }
        bool IsUnitLimitReached(UnitRequest unitRequest);
        bool CanQueueUnit(UnitRequest unitRequest);
        FactionType FactionType { get; }

        FactionData GetCurrentLevelFactionData();

        IReadOnlyList<ProductionQueueSnapshot> GetProductionQueueSnapshots();

        /// <summary>True while a pipeline builds this request. Allocation-free, unlike the snapshot list.</summary>
        bool IsQueued(string requestId);
    }
}
