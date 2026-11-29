using UnityEngine;

namespace EmpireAtWar.Components.Squadrons.Icon
{
    /// <summary>
    /// Keeps the icon clickable: it drifts slowly after the fighter centroid while the squadron loiters or
    /// dogfights, and keeps pace only once the centroid pulls a leash length away.
    /// </summary>
    internal sealed class SquadronMarkerAnchor
    {
        internal const float SMOOTH_TIME = 0.4f;
        internal const float LEASH_DISTANCE = 35f;
        internal const float DRIFT_SPEED = 15f;
        private const float TELEPORT_DISTANCE = 150f;
        private Vector3 _lastCentroid;
        private Vector3 _goal;
        private Vector3 _velocity;

        public Vector3 Position { get; private set; }

        public void Reset(Vector3 centroid)
        {
            Position = centroid;
            _goal = centroid;
            _lastCentroid = centroid;
            _velocity = Vector3.zero;
        }

        /// <returns>True when the centroid teleported (spawn, respawn, replica snap) and the anchor was reset.</returns>
        public bool Advance(Vector3 centroid, float deltaTime)
        {
            if ((centroid - _lastCentroid).sqrMagnitude > TELEPORT_DISTANCE * TELEPORT_DISTANCE)
            {
                Reset(centroid);
                return true;
            }

            _lastCentroid = centroid;
            _goal = Vector3.MoveTowards(_goal, centroid, DRIFT_SPEED * deltaTime);
            Vector3 offset = centroid - _goal;
            float distance = offset.magnitude;
            if (distance > LEASH_DISTANCE) _goal += offset * ((distance - LEASH_DISTANCE) / distance);
            Position = Vector3.SmoothDamp(Position, _goal, ref _velocity,
                SMOOTH_TIME, Mathf.Infinity, deltaTime);
            return false;
        }
    }
}
