using EmpireAtWar.Battle.Entities;
﻿using EmpireAtWar.Battle.Orders;

namespace EmpireAtWar.Battle.Orders
{
    public interface ISelectionFacade : IEntityFacade
    {
        SelectionType SelectionType { get; set; }

        void Select(bool isSelected);
    }
}
