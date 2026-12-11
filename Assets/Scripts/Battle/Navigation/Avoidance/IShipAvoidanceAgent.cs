using UnityEngine;

namespace EmpireAtWar.Battle.Navigation
{
    /// <summary>
    /// A ship that takes part in avoidance while moving (plan Ship_Height_Avoidance, A1): it reports its flight state
    /// each snapshot and receives a bend heading or its drop.
    /// </summary>
    public interface IShipAvoidanceAgent : IShipNavigationAgent
    {
        /// <summary>The ship's flight state now. False: in hyperspace arrival or not placed; others ignore it.</summary>
        bool TryGetAvoidanceState(out ShipAvoidanceState state);

        /// <summary>
        /// Steers to <paramref name="heading"/> (planar, normalized) until the route changes, or drops the bend when
        /// null. Ignored when <paramref name="revision"/> is not the revision the state was read with.
        /// </summary>
        void SetAvoidanceBend(int revision, Vector3? heading);
    }
}
