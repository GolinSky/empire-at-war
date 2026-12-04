using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.Orders
{
    public sealed class MarqueeSelectionModel : Model
    {
        private MarqueePoint _start;

        public bool IsActive { get; private set; }
        public MarqueeRectangle Rectangle { get; private set; }

        public void Begin(MarqueePoint start)
        {
            _start = start;
            Rectangle = new MarqueeRectangle(start, start);
            IsActive = true;
        }

        public void Update(MarqueePoint current)
        {
            if (!IsActive)
            {
                return;
            }

            Rectangle = new MarqueeRectangle(_start, current);
        }

        public MarqueeRectangle Complete(MarqueePoint end)
        {
            Update(end);
            IsActive = false;
            return Rectangle;
        }

        public void Cancel()
        {
            IsActive = false;
        }
    }
}
