using System.Collections.Generic;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.Entities.Units;

namespace EmpireAtWar.Services.Battle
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
