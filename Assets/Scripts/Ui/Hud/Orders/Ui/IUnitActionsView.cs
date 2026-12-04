using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Ui.Base.Tooltip;
using System;

namespace EmpireAtWar.Ui.Hud.Orders
{
    public interface IUnitActionsView
    {
        TooltipHoverView TooltipHover { get; }
        event Action<UnitOrderAction> ActionPressed;

        void Initialize();

        void Dispose();

        void SetVisible(bool visible);

        void SetAvailable(UnitOrderAction action, bool available);

        void SetPending(UnitOrderAction? action);
    }
}
