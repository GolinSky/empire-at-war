using EmpireAtWar.Battle.Entities.Ships;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// The fleet emergency: the main force dies within the emergency time of the difficulty, and its reinforcements head
    /// for its safe point or its ships. A cycle's result counts once the cycle finishes. One per
    /// <see cref="EnemyUnitCommander"/>.
    /// </summary>
    internal sealed class EnemyFleetLossWatch
    {
        private readonly EnemyHitAndRunTuning _hitAndRun;
        // The main force's time-to-loss in the last finished cycle, and where its reinforcements gather.
        private float _fleetTimeToLoss = float.PositiveInfinity;
        private Vector3 _fleetLossPoint;
        private float _cycleFleetTimeToLoss = float.PositiveInfinity;
        private Vector3 _cycleFleetLossPoint;

        internal EnemyFleetLossWatch(EnemyHitAndRunTuning hitAndRun) => _hitAndRun = hitAndRun;

        internal void BeginCycle() => _cycleFleetTimeToLoss = float.PositiveInfinity;

        // Plan Step 4b (D7, user 2026-12-09): only the main force sets the fleet emergency. Zone, capture and other small
        // groups lose ships without the whole fleet dying (spectator 20261208_144937: emergency on for 26–66 % of
        // purchases, from any group). Its reinforcements head for its safe point or its ships.
        internal void Note(EnemyShipTaskGroup group)
        {
            if (!group.IsMainForce || group.Ships.Count == 0)
            {
                return;
            }

            float timeToLoss = group.ContextBuilder.LocalTimeToLossSeconds;
            if (timeToLoss >= _cycleFleetTimeToLoss)
            {
                return;
            }

            if (group.StrikeCycle.SafePoint is Vector3 safePoint)
            {
                NoteMainForce(timeToLoss, safePoint);
                return;
            }
            Vector3 center = Vector3.zero;
            foreach (IShipEntity ship in group.Ships)
            {
                center += ship.WorldPosition;
            }

            NoteMainForce(timeToLoss, center / group.Ships.Count);
        }

        /// <summary>The main force's time-to-loss this cycle and where its reinforcements gather.</summary>
        internal void NoteMainForce(float timeToLoss, Vector3 point)
        {
            if (timeToLoss >= _cycleFleetTimeToLoss)
            {
                return;
            }

            _cycleFleetTimeToLoss = timeToLoss;
            _cycleFleetLossPoint = point;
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
