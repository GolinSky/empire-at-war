using UnityEngine;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Combat
{
    public interface IWeaponFacing
    {
        /// <summary>
        /// Hull turn (degrees, + right) that brings the most firepower to bear. <paramref name="preferredTurn"/> is the
        /// facing the previous solve on the same target chose, relative to the current bow; it is kept unless another
        /// facing fires clearly more.
        /// </summary>
        float GetFiringTurnAngle(IEntity target, Vector3 pivot, float? targetBearing = null, float? preferredTurn = null);

        /// <summary>True while the guns reach a target of this class at this centre distance.</summary>
        bool IsWithinReach(float distance, float contactDistance, ShipClass targetClass);
    }
}
