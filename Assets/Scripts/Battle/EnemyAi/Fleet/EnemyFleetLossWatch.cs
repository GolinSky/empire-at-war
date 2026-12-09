using System;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// The fleet emergency: the main force dies within the emergency time of the difficulty while the whole fleet is
    /// weaker than the enemy's (fleet advantage below <see cref="EnemyStrategicDecisionModel.EVEN_FIGHT"/>), and its reinforcements head
    /// for its safe point or its ships. A cycle's result counts once the cycle finishes. One per
    /// <see cref="EnemyUnitCommander"/>.
    /// </summary>
    internal sealed class EnemyFleetLossWatch
    {
        /// <summary>
        /// Plan Step 4b (D7): the main force's loss must hold this long before the emergency turns on, and be clear this
        /// long before it turns off.
        /// </summary>
        internal const float EMERGENCY_HOLD_SECONDS = 30f;

        private readonly EnemyHitAndRunTuning _hitAndRun;
        private readonly PlayerSlot _owner;
        // The main force's time-to-loss in the last finished cycle, and where its reinforcements gather.
        private float _fleetTimeToLoss = float.PositiveInfinity;
        private Vector3 _fleetLossPoint;
        private float _cycleFleetTimeToLoss = float.PositiveInfinity;
        private Vector3 _cycleFleetLossPoint;
        private float _cycleFleetAdvantage = float.NaN;
        // The raw condition (main force dies within the emergency time while the fleet is weaker overall), since when it
        // holds, and the held emergency.
        private bool _dying;
        private float _dyingChangedAt;
        private bool _active;

        internal EnemyFleetLossWatch(EnemyHitAndRunTuning hitAndRun, PlayerSlot owner)
        {
            _hitAndRun = hitAndRun;
            _owner = owner;
        }

        internal void BeginCycle()
        {
            _cycleFleetTimeToLoss = float.PositiveInfinity;
            _cycleFleetAdvantage = float.NaN;
        }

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

            // The smoothed fleet advantage the group's states and the decision row's fleetAdvantage read.
            float fleetAdvantage = group.Context.Snapshot.FleetAdvantage;
            if (group.StrikeCycle.SafePoint is Vector3 safePoint)
            {
                NoteMainForce(timeToLoss, fleetAdvantage, safePoint);
                return;
            }
            Vector3 center = Vector3.zero;
            foreach (IShipEntity ship in group.Ships)
            {
                center += ship.WorldPosition;
            }

            NoteMainForce(timeToLoss, fleetAdvantage, center / group.Ships.Count);
        }

        /// <summary>The main force's time-to-loss this cycle and where its reinforcements gather.</summary>
        internal void NoteMainForce(float timeToLoss, float fleetAdvantage, Vector3 point)
        {
            if (timeToLoss >= _cycleFleetTimeToLoss)
            {
                return;
            }

            _cycleFleetTimeToLoss = timeToLoss;
            _cycleFleetAdvantage = fleetAdvantage;
            _cycleFleetLossPoint = point;
        }

        /// <summary>
        /// Ends the cycle at battle time <paramref name="now"/>. Rule 8 (every switch gets a hold): the emergency turns on
        /// only after the main force's time-to-loss stayed under the emergency time with the fleet advantage below
        /// <see cref="EnemyStrategicDecisionModel.EVEN_FIGHT"/> for <see cref="EMERGENCY_HOLD_SECONDS"/>, and off only after
        /// that combined condition stayed clear as long. While it holds off, readers
        /// keep the last time-to-loss and point of the dying fleet. Each switch writes one <c>fleetEmergency</c> row.
        /// </summary>
        internal void FinishCycle(float now)
        {
            // Run H (user 2026-12-09): a strong fleet losing one local fight is no emergency. Battle 20261209_223547:
            // the Empire was in emergency 54 % of the battle while its fleet advantage read 1.8–2.8.
            bool dying = _cycleFleetTimeToLoss < _hitAndRun.FleetEmergencySeconds &&
                         _cycleFleetAdvantage < EnemyStrategicDecisionModel.EVEN_FIGHT;
            if (dying != _dying)
            {
                _dying = dying;
                _dyingChangedAt = now;
            }

            if (dying || !_active)
            {
                _fleetTimeToLoss = _cycleFleetTimeToLoss;
                _fleetLossPoint = _cycleFleetLossPoint;
            }

            if (dying == _active || now - _dyingChangedAt < EMERGENCY_HOLD_SECONDS)
            {
                return;
            }

            _active = dying;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "fleetEmergency",
                FormattableString.Invariant(
                    $"state={(dying ? "on" : "off")};cause=mainForce;timeToLoss={_fleetTimeToLoss:F1};limit={_hitAndRun.FleetEmergencySeconds:F0};heldSeconds={now - _dyingChangedAt:F1};fleetAdvantage={_cycleFleetAdvantage:F2}"));
        }

        /// <param name="stationPressure">The cycle found station pressure: the station answer covers it, no emergency.</param>
        /// <param name="stationPressure">The cycle found station pressure: the station answer covers it, no emergency.</param>
        internal bool TryGet(bool stationPressure, out float timeToLossSeconds, out Vector3 point)
        {
            timeToLossSeconds = _fleetTimeToLoss;
            point = _fleetLossPoint;
            return !stationPressure && _active;
        }
    }
}
