using UnityEngine;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Navigation;

namespace EmpireAtWar.Battle.Entities.Ships
{
    /// <summary>What ship behaviour (states, orders, AI) needs from movement.</summary>
    public interface IShipMovement
    {
        Vector3 CurrentPosition { get; }
        /// <summary>The hull's heading (world forward).</summary>
        Vector3 Forward { get; }
        bool IsMoving { get; }
        bool IsArriving { get; }
        float NavigationRadius { get; }
        float CurrentSpeed { get; }
        /// <summary>Own uncapped top speed for group pacing; PositiveInfinity while the ship cannot move.</summary>
        float PaceSpeed { get; }
        /// <summary>Top speed without engine damage; sets the pace cluster's straggler floor.</summary>
        float UndamagedPaceSpeed { get; }
        /// <summary>A gravity well holds the ship in place: moves are ignored, turning still works.</summary>
        bool IsAnchored { get; }

        void MoveToPosition(Vector3 targetPosition, bool preserveCourse = false);

        void LookAtTarget(IEntity target);
        void LookInDirection(Vector3 direction);

        float GetRange(Vector3 targetPosition);

        void Stop();

        /// <summary>
        /// False while another hull stands on the ship's spot or another ship flies to a slot there. A ship that flies
        /// in to fight does not stop there: it heads for <see cref="TryFindStopSpot"/> (Attack-Move, Attack).
        /// </summary>
        bool CanStopHere();

        /// <summary>The nearest spot ahead, within 45° of the bow, where <see cref="CanStopHere"/> would hold. False:
        /// none in reach.</summary>
        bool TryFindStopSpot(out Vector3 spot);

        // Combat holds allow budgeted spacing; explicit Stop never does.
        void HoldPosition(IEntity target);
        void CancelCombatHold();

        /// <summary>Limits top speed to a group pace; PositiveInfinity removes the cap.</summary>
        void SetSpeedCap(float cap);

        /// <summary>The order group of the ship's current order (<c>UnitOrderGroups</c>) and where it sent the group
        /// (T7 lanes); its own re-plans keep both.</summary>
        void JoinOrderGroup(int group, ShipGroupFormation formation);
    }
}
