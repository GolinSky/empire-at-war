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
        /// Flies the planar safe <paramref name="velocity"/>: its direction as heading, its length as speed cap, until
        /// the route changes; null drops both. Ignored when <paramref name="revision"/> is not the revision the state
        /// was read with.
        /// </summary>
        void SetAvoidanceVelocity(int revision, Vector3? velocity);
    }
}
