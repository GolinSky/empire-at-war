using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Orders
{
    public interface ISelectionService : INotifier<ISelectionSubject>
    {
        ISelectionContext PlayerSelectionContext { get; }
        ISelectionContext OtherSelectionContext { get; }

        void RemoveSelectable(ISelectionContext selectionContext);

        void SelectEntity(IEntity entity);

        void SelectEntities(IReadOnlyList<IEntity> entities);

        void SelectCurrentUnitsByType(UnitTypeId unitTypeId);
    }
}
