namespace EmpireAtWar.Battle.Orders
{
    public readonly struct MarqueePoint
    {
        public float X { get; }
        public float Y { get; }

        public MarqueePoint(float x, float y)
        {
            X = x;
            Y = y;
        }
    }
}
