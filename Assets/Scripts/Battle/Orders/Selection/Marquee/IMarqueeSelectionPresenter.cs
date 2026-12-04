using System;

namespace EmpireAtWar.Battle.Orders
{
    public interface IMarqueeSelectionPresenter
    {
        event Action<MarqueeRectangle> Completed;
    }
}
