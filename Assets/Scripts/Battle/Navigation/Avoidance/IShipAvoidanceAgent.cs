namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// A ship that takes part in speed planning (plan Ship_Speed_Planning_SIPP): it reports its flight state each
    /// planning tick and flies the speed profile it gets back along its route.
    /// </summary>
    public interface IShipAvoidanceAgent : IShipNavigationAgent
    {
        /// <summary>The ship's flight state now. False: in hyperspace arrival or not placed; others ignore it.</summary>
        bool TryGetAvoidanceState(out ShipAvoidanceState state);

        /// <summary>Baked hull half-length (along the heading) and half-width: the box others plan around.</summary>
        float HullHalfLength { get; }
        float HullHalfWidth { get; }

        /// <summary>Same for every ship of one order (<c>UnitOrderGroups</c>), kept through the ship's own re-plans; 0 =
        /// none. Ships of one order never route or plan around each other: their slots are assigned so their ways do
        /// not cross (R1, T0).</summary>
        int OrderGroup { get; }

        /// <summary>
        /// Flies <paramref name="profile"/> (times from now) along the current route until the route changes; null drops
        /// it. Ignored when <paramref name="revision"/> is not the revision the state was read with.
        /// </summary>
        void SetSpeedPlan(int revision, ShipSpeedProfile profile);

        /// <summary>
        /// Side lane (P4): flies <paramref name="lane"/> instead of the current route, same order and destination.
        /// Returns the new revision; -1 when refused (older revision, braking, pivoting).
        /// </summary>
        int FlySideLane(int revision, ShipRoute lane);
    }
}
