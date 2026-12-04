using System;

namespace EmpireAtWar.Battle.Orders
{
    public readonly struct MarqueeRectangle
    {
        public float MinX { get; }
        public float MinY { get; }
        public float MaxX { get; }
        public float MaxY { get; }
        public float Width => MaxX - MinX;
        public float Height => MaxY - MinY;

        public MarqueeRectangle(MarqueePoint first, MarqueePoint second)
        {
            MinX = Math.Min(first.X, second.X);
            MinY = Math.Min(first.Y, second.Y);
            MaxX = Math.Max(first.X, second.X);
            MaxY = Math.Max(first.Y, second.Y);
        }

        public bool Contains(MarqueePoint point)
        {
            return point.X >= MinX && point.X <= MaxX &&
                   point.Y >= MinY && point.Y <= MaxY;
        }
    }
}
