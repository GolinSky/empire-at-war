using EmpireAtWar.Battle.Flow;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// D3: a group ship fighting on its way asks for one held reinforcement to drop beside it; the group keeps going.
    /// The economy takes the request once; it lapses after <see cref="DROP_REQUEST_SECONDS"/>. One per
    /// <see cref="EnemyUnitCommander"/>.
    /// </summary>
    internal sealed class EnemyReinforcementDropRequest
    {
        /// <summary>A reinforcement drop request (D3) lapses after this long without a held ship to drop.</summary>
        private const float DROP_REQUEST_SECONDS = 15f;

        private readonly EnemyGroupRecorder _recorder;
        private Vector3 _dropRequest;
        private float _dropRequestUntil = float.NegativeInfinity;

        internal EnemyReinforcementDropRequest(EnemyGroupRecorder recorder) => _recorder = recorder;

        /// <summary>
        /// One request per group per <see cref="EnemyShipTaskGroup.DROP_REQUEST_INTERVAL"/>; none during a last stand,
        /// which lands every ship at its gather point instead.
        /// </summary>
        internal void Request(EnemyShipTaskGroup group, bool isLastStand)
        {
            if (isLastStand || !group.TryRequestReinforcementDrop(BattleClock.CurrentElapsed, out Vector3 point))
            {
                return;
            }

            _dropRequest = point;
            _dropRequestUntil = BattleClock.CurrentElapsed + DROP_REQUEST_SECONDS;
            _recorder.ReinforcementDrop(group, point);
        }

        internal bool TryTake(out Vector3 point)
        {
            point = _dropRequest;
            if (BattleClock.CurrentElapsed >= _dropRequestUntil)
            {
                return false;
            }

            _dropRequestUntil = float.NegativeInfinity;
            return true;
        }
    }
}
