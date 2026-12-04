using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.Orders
{
    public interface ISelectionQuery
    {
        bool TryFindAt(Vector2 screenPosition, out SelectionEntry selection);

        bool TryFindMarkerAt(Vector2 screenPosition, out SelectionEntry selection);

        bool IsMarkerAvailable(SelectionEntry selection);

        void CollectAt(Vector2 screenPosition, IList<SelectionEntry> results);

        void CollectSameShipType(SelectionEntry selected, ICollection<SelectionEntry> results);

        void CollectAllPlayerUnits(ICollection<SelectionEntry> results);

        void CollectVisiblePlayerUnits(ICollection<SelectionEntry> results);

        void CollectInside(MarqueeRectangle rectangle, ICollection<SelectionEntry> results);
    }
}
