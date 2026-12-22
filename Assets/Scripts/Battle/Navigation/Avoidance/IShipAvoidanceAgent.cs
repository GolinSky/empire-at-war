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

        /// <summary>Every height the hull can occupy while it climbs or returns: base, current and target height.</summary>
        ShipHullSpan SweptHullSpan { get; }

        /// <summary>Units per second the hull changes height while it climbs to or returns from a height offset; 0 while it
        /// cannot change height (ion-disabled, anchored).</summary>
        float ClimbRate { get; }

        /// <summary>The height offset the hull slides to or holds; not 0 at registration when a save restored it.</summary>
        float HeightOffsetTarget { get; }

        /// <summary>Plan Ship_Height_Separation: the height offset (from base height) the hull slides to; 0 returns it to
        /// base height. Only the host's avoidance coordinator sets it.</summary>
        void SetHeightOffsetTarget(float target);

        /// <summary>Same for every ship of one order (<c>UnitOrderGroups</c>), kept through the ship's own re-plans; 0 =
        /// none. A route goes round ships of the same order too, except a mate still waiting for its queued plan (T0) and
        /// mates when both fly lanes of one group path (T7); speed planning skips mates only on such lanes.</summary>
        int OrderGroup { get; }

        /// <summary>The entity id the order log writes; telemetry joins the avoidance logs to it.</summary>
        long EntityId { get; }

        /// <summary>T7: where the ship's group order sent the group (unset for single-ship orders); its ships fly the
        /// group's center path shifted by their slot offsets.</summary>
        ShipGroupFormation OrderFormation { get; }

        /// <summary>
        /// Flies <paramref name="profile"/> (times from now) along the current route until the route changes; null drops
        /// it. Ignored when <paramref name="revision"/> is not the revision the state was read with.
        /// </summary>
        void SetSpeedPlan(int revision, ShipSpeedProfile profile);

        /// <summary>
        /// T6: rebuilds the route to the same destination (same order), now round what parked on it. Ignored when
        /// <paramref name="revision"/> is not the current route's.
        /// </summary>
        void Reroute(int revision);
    }
}
