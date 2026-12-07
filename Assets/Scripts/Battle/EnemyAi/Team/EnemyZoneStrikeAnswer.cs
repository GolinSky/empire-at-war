using System;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// W47 AllyCombined, both sides: asks the team for a combined strike on a pool zone, and answers an allied
    /// player's combined zone strike with the main force.
    /// </summary>
    internal sealed class EnemyZoneStrikeAnswer : EnemyTeamAnswer
    {
        private const float LOCAL_ENGAGEMENT_RADIUS = EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS;
        private const long ZONE_STRIKE_MARKER_ID = -300L;
        private const string REASON = "Joining an allied combined zone strike.";

        private readonly PlayerSlot _owner;
        private readonly IPlayerRoster _playerRoster;
        private readonly TeamAiPicture _teamPicture;
        private readonly ForceCompositionBuilder _forceBuilder;
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly EnemyCapturePlanner _capture;
        private readonly EnemyFleetSituation _fleet;
        private readonly ForceComposition _alliedReach = new ForceComposition();
        private TacticalMarker _zoneStrikeMarker;
        private Predicate<IEntity> _includeAlliedUnit;

        public EnemyZoneStrikeAnswer(PlayerSlot owner, IPlayerRoster playerRoster, TeamAiPicture teamPicture,
            ForceCompositionBuilder forceBuilder, EnemyStationPressureTracker stationPressure, EnemyCapturePlanner capture,
            EnemyFleetSituation fleet)
        {
            _owner = owner;
            _playerRoster = playerRoster;
            _teamPicture = teamPicture;
            _forceBuilder = forceBuilder;
            _stationPressure = stationPressure;
            _capture = capture;
            _fleet = fleet;
        }

        /// <summary>
        /// W47 AllyCombined, answering side: a Defend request for the main force at an allied player's combined zone
        /// strike (its staging point, then the zone once the ally attacks). Null in the opening, under own or team
        /// station pressure (the answer is released), while the main force defends or retreats, or with no request.
        /// </summary>
        public override EnemyTeamRequest Select(EnemyStrategicContext context, EnemyStrategicState planned, float now)
        {
            if (_stationPressure.HasPressure || _fleet.TeamStationPressure)
            {
                _teamPicture.Cooperation.ReleaseZoneStrike(_owner.Id);
                return null;
            }
            if (!_capture.HoldsOuterZone() || planned is EnemyStrategicState.DefendBase or EnemyStrategicState.RetreatValue ||
                !_teamPicture.Cooperation.TryGetZoneStrikeAssignment(_owner.Id, now, out PlayerId requester,
                    out Vector3 point))
            {
                return null;
            }

            long id = ZONE_STRIKE_MARKER_ID - requester.Index;
            if (_zoneStrikeMarker == null || _zoneStrikeMarker.Id != id || (_zoneStrikeMarker.Point - point).sqrMagnitude > 1f)
            {
                _zoneStrikeMarker = new TacticalMarker(id, TacticalMarkerType.Defend, requester, _owner.Team, point, -1, now,
                    now + TeamAiCooperation.STALE_SECONDS);
            }

            return new EnemyTeamRequest(this, _zoneStrikeMarker, REASON, null);
        }

        /// <summary>W47 AllyCombined: asks the team for a combined strike on a pool zone (see <see cref="TeamAiCooperation.RequestZoneStrike"/>).</summary>
        internal void RequestStrike(string zoneId, Vector3 center, Vector3 staging, ForceComposition needed,
            bool committed) =>
            _teamPicture.Cooperation.RequestZoneStrike(_owner.Id, zoneId, center, staging, needed, committed, BattleClock.CurrentElapsed);

        /// <summary>W47 AllyCombined: no zone of this player waits for an ally any more.</summary>
        internal void ClearRequest() => _teamPicture.Cooperation.ClearZoneStrike(_owner.Id);

        /// <summary>W47 AllyCombined: ships of an allied player (not this one) can reach the area in the reach window.</summary>
        internal bool CanAlliesReach(Vector3 area)
        {
            _alliedReach.Clear();
            _forceBuilder.AddReachable(_alliedReach, _includeAlliedUnit ??= IncludeAlliedUnit, area, LOCAL_ENGAGEMENT_RADIUS,
                EnemyFleetRating.REACH_WINDOW_SECONDS);
            return !_alliedReach.IsEmpty;
        }

        private bool IncludeAlliedUnit(IEntity entity) =>
            entity.Owner != _owner.Id && _playerRoster.IsAllied(_owner.Id, entity.Owner);
    }
}
