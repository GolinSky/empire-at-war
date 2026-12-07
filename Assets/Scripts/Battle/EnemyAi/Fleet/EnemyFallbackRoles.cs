using System.Collections.Generic;
using EmpireAtWar.Battle.Entities.Ships;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// The two roles in which the reserve stops sending ships out and gathers: turtle for
    /// <see cref="EnemyShipTaskGroupPlanner.TURTLE_SECONDS"/> after an own station is lost, and the W48 last stand at a
    /// team station. One per <see cref="EnemyShipTaskGroupPlanner"/>.
    /// </summary>
    internal sealed class EnemyFallbackRoles
    {
        private readonly EnemyStrategicContextBuilder _contextBuilder;
        private readonly EnemyGatherPointPicker _gather;
        private readonly EnemyLastStandLatch _lastStand = new EnemyLastStandLatch();
        private int _stationCount = -1;
        private float _turtleUntil = float.NegativeInfinity;

        /// <param name="contextBuilder">The main builder: own stations, team station pressure; receives the last-stand point.</param>
        /// <param name="gather">Picks the team station the last stand gathers at.</param>
        internal EnemyFallbackRoles(EnemyStrategicContextBuilder contextBuilder, EnemyGatherPointPicker gather)
        {
            _contextBuilder = contextBuilder;
            _gather = gather;
        }

        /// <summary>W48: the latch that holds the last stand; tests drive it directly.</summary>
        internal EnemyLastStandLatch LastStandLatch => _lastStand;

        /// <summary>W48: the last stand holds now.</summary>
        internal bool IsLastStand => _lastStand.IsActive;

        /// <summary>The reserve's last-stand role, as decided by the last <see cref="NoteLastStand"/>.</summary>
        internal bool IsReserveLastStand { get; private set; }

        /// <summary>W48: where the last stand gathers; null outside a last stand or with no living team station.</summary>
        internal Vector3? LastStandPoint { get; private set; }

        /// <summary>
        /// True for <see cref="EnemyShipTaskGroupPlanner.TURTLE_SECONDS"/> after the count of own stations drops: the AI
        /// holds its fleet at home instead of sending what is left out piece by piece.
        /// </summary>
        internal bool NoteStationLoss(float now)
        {
            int stations = _contextBuilder.HomeFinder.CountOwnStations();
            if (_stationCount >= 0 && stations < _stationCount)
            {
                _turtleUntil = now + EnemyShipTaskGroupPlanner.TURTLE_SECONDS;
            }

            _stationCount = stations;
            return now < _turtleUntil;
        }

        /// <summary>
        /// W48: the main force's smoothed fleet advantage below <see cref="EnemyLastStandLatch.ADVANTAGE"/> while a team
        /// station is pressed, an own station was lost (<paramref name="turtle"/>) or an armada threatens a team station
        /// starts a last stand held at least <see cref="EnemyLastStandLatch.SECONDS"/>: every ship joins the reserve,
        /// which gathers beside the team station with the most platforms.
        /// </summary>
        internal bool NoteLastStand(IReadOnlyList<IShipEntity> ships, List<EnemyShipTaskGroup> groups, bool turtle,
            float now)
        {
            // User battle 2026-12-06 12:57: an armada predicted near the station (none attacking, no pressure in 102 of
            // 102 checks) held a Rebel AI in last stand 43% of the battle; every outer-zone attack was recalled. Only a
            // pressed or lost station starts it now; an armada near the station is the armada answer's job.
            bool threatened = turtle || _contextBuilder.TeamStationPressure;
            bool active = _lastStand.Update(GetMainFleetAdvantage(groups), threatened, now);
            LastStandPoint = active && _gather.TryGetLastStandPoint(EnemyShipTaskGroupPlanner.GetCenter(ships),
                out Vector3 point) ? point : (Vector3?)null;
            _contextBuilder.LastStandPoint = LastStandPoint;
            IsReserveLastStand = active;
            return active;
        }

        /// <summary>Smoothed fleet advantage of the largest rated group, the reserve first on a tie; NaN before any rating.</summary>
        private static float GetMainFleetAdvantage(List<EnemyShipTaskGroup> groups)
        {
            EnemyShipTaskGroup main = null;
            foreach (EnemyShipTaskGroup group in groups)
            {
                if (group.Context != null && (main == null || group.Ships.Count > main.Ships.Count))
                {
                    main = group;
                }
            }

            return main == null ? float.NaN : main.Context.Snapshot.FleetAdvantage;
        }
    }
}
