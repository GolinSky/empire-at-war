using UnityEngine;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Combat
{
    public interface IWeaponFacing
    {
        /// <summary>
        /// Hull turn (degrees, + right) that brings the most firepower to bear. <paramref name="preferredTurn"/> is the
        /// facing the previous solve on the same target chose, relative to the current bow; it is kept, or re-aimed a
        /// little on the same side, unless another facing fires clearly more than it even with slightly shorter ranges.
        /// </summary>
        float GetFiringTurnAngle(IEntity target, Vector3 pivot, float? targetBearing = null, float? preferredTurn = null);

        /// <summary>
        /// Telemetry only: which pass and rule chose the last <see cref="GetFiringTurnAngle"/> turn, with its scores;
        /// null outside the Editor and development builds.
        /// </summary>
        string DescribeLastFacingSolve();

        /// <summary>True while the guns reach a target of this class at this center distance.</summary>
        bool IsWithinReach(float distance, float contactDistance, ShipClass targetClass);
    }
}
