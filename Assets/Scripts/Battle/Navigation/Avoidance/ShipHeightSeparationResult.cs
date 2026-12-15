namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>One ship's height decision for a planning tick (<see cref="ShipHeightSeparation.Results"/>).</summary>
    internal readonly struct ShipHeightSeparationResult
    {
        /// <summary>The height offset target from now on (signed; 0 = base height).</summary>
        public float Target { get; }
        public ShipHeightOutcome Outcome { get; }
        /// <summary>Index of the decisive partner in the call's ship list; -1 = none.</summary>
        public int PartnerIndex { get; }
        /// <summary>Seconds until the hulls first meet (0 = touching now).</summary>
        public float Lead { get; }

        public ShipHeightSeparationResult(float target, ShipHeightOutcome outcome, int partnerIndex, float lead)
        {
            Target = target;
            Outcome = outcome;
            PartnerIndex = partnerIndex;
            Lead = lead;
        }
    }
}
