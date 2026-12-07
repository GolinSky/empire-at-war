namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// The local and fleet ratings of one <see cref="EnemyStrategicContextBuilder.Build"/>, both with the loss-exchange
    /// correction, and the parts they were made from.
    /// </summary>
    internal readonly struct EnemyContextRatings
    {
        public EnemyContextRatings(float localRaw, float fleetRaw, float visibleAdvantage, float unseenInvestment,
            bool hasFleetThreat, float tradeCorrection)
        {
            LocalRaw = localRaw;
            FleetRaw = fleetRaw;
            VisibleAdvantage = visibleAdvantage;
            UnseenInvestment = unseenInvestment;
            HasFleetThreat = hasFleetThreat;
            TradeCorrection = tradeCorrection;
        }

        public float LocalRaw { get; }
        public float FleetRaw { get; }
        /// <summary>The fleet rating against the hostiles that can be seen, before the unseen estimate and correction.</summary>
        public float VisibleAdvantage { get; }
        public float UnseenInvestment { get; }
        public bool HasFleetThreat { get; }
        /// <summary>W67: the loss-exchange correction against the focus enemy.</summary>
        public float TradeCorrection { get; }
    }
}
