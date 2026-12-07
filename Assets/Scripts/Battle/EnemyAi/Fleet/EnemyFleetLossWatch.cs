using EmpireAtWar.Battle.Entities.Ships;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// The fleet emergency: the group that dies fastest in a decision cycle sets it, and its reinforcements head for its
    /// safe point or its ships. A cycle's result counts once the cycle finishes. One per <see cref="EnemyUnitCommander"/>.
    /// </summary>
    internal sealed class EnemyFleetLossWatch
    {
        private readonly EnemyHitAndRunTuning _hitAndRun;
        // Shortest time-to-loss among the groups of the last finished cycle, and where its reinforcements gather.
        private float _fleetTimeToLoss = float.PositiveInfinity;
        private Vector3 _fleetLossPoint;
        private float _cycleFleetTimeToLoss = float.PositiveInfinity;
        private Vector3 _cycleFleetLossPoint;

        internal EnemyFleetLossWatch(EnemyHitAndRunTuning hitAndRun) => _hitAndRun = hitAndRun;

        internal void BeginCycle() => _cycleFleetTimeToLoss = float.PositiveInfinity;

        // The group that dies fastest sets the fleet emergency; its reinforcements head for its safe point or its ships.
        internal void Note(EnemyShipTaskGroup group)
        {
            float timeToLoss = group.ContextBuilder.LocalTimeToLossSeconds;
            if (group.Ships.Count == 0 || timeToLoss >= _cycleFleetTimeToLoss)
            {
                return;
            }

            _cycleFleetTimeToLoss = timeToLoss;
            if (group.StrikeCycle.SafePoint is Vector3 safePoint)
            {
                _cycleFleetLossPoint = safePoint;
                return;
            }
            Vector3 center = Vector3.zero;
            foreach (IShipEntity ship in group.Ships)
            {
                center += ship.WorldPosition;
            }

            _cycleFleetLossPoint = center / group.Ships.Count;
        }

        internal void FinishCycle()
        {
            _fleetTimeToLoss = _cycleFleetTimeToLoss;
            _fleetLossPoint = _cycleFleetLossPoint;
        }

        /// <param name="stationPressure">The cycle found station pressure: the station answer covers it, no emergency.</param>
        internal bool TryGet(bool stationPressure, out float timeToLossSeconds, out Vector3 point)
        {
            timeToLossSeconds = _fleetTimeToLoss;
            point = _fleetLossPoint;
            return !stationPressure && _fleetTimeToLoss < _hitAndRun.FleetEmergencySeconds;
        }
    }
}
