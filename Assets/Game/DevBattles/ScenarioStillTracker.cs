#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Game.DevBattles
{
    /// <summary>Game seconds each ship has stood still (moved less than 2.5 u/s between two polls).</summary>
    public sealed class ScenarioStillTracker
    {
        private const float STILL_STEP_PER_GAME_SECOND = 2.5f;
        private const float MIN_POLL_GAME_SECONDS = 0.01f;

        private readonly Dictionary<long, Vector3> _last = new Dictionary<long, Vector3>();
        private readonly Dictionary<long, float> _stillSince = new Dictionary<long, float>();
        private readonly Dictionary<long, float> _lastTime = new Dictionary<long, float>();

        public float Update(long id, Vector3 position, float now)
        {
            bool moved = !_last.TryGetValue(id, out Vector3 last) ||
                new Vector2(position.x - last.x, position.z - last.z).magnitude >
                STILL_STEP_PER_GAME_SECOND * Mathf.Max(now - _lastTime[id], MIN_POLL_GAME_SECONDS);
            _last[id] = position;
            _lastTime[id] = now;
            if (moved)
            {
                _stillSince[id] = now;
            }

            return now - _stillSince[id];
        }
    }
}
#endif
