using System;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// The main force answers an allied AI station under pressure: a Defend request at the station, released after an
    /// idle answer; a last-resort answer holds at the station's guns.
    /// </summary>
    internal sealed class EnemyAllyDefenseAnswer : EnemyTeamAnswer
    {
        private const string REASON = "Answering an allied station under pressure.";

        private readonly PlayerSlot _owner;
        private readonly TeamAiPicture _teamPicture;
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly EnemyGroupForces _group;
        private readonly EnemyTargetFinder _targets;
        private TacticalMarker _allyDefenseMarker;
        private float _allyDefenseIdleSince = float.NaN;
        private float _allyDefenseReleasedUntil = float.NegativeInfinity;
        // The allied station this main force answers; None while it answers none (F3 latch).
        private PlayerId _answeringRequester;
        private string _lastAllyDefense;

        public EnemyAllyDefenseAnswer(PlayerSlot owner, TeamAiPicture teamPicture,
            EnemyStationPressureTracker stationPressure, EnemyGroupForces group, EnemyTargetFinder targets)
        {
            _owner = owner;
            _teamPicture = teamPicture;
            _stationPressure = stationPressure;
            _group = group;
            _targets = targets;
        }

        public override EnemyTeamRequest Select(EnemyStrategicContext context, EnemyStrategicState planned, float now)
        {
            TacticalMarker marker = SelectAllyDefenseRequest(now, out IEntity attacker);
            return marker == null ? null : new EnemyTeamRequest(this, marker, REASON, attacker);
        }

        /// <summary>An allied station that faces at least the group's own local fight is answered anyway.</summary>
        public override bool KeepsDespiteLocalFight(EnemyTeamRequest request) => IsThreatLarger(request.Marker.Sender);

        /// <summary>An allied station is never left because the group loses a fight.</summary>
        public override bool DefersForLostFight(EnemyTeamRequest request, in EnemyStrategicSnapshot snapshot) => false;

        /// <summary>F3: the allied AI whose pressured station this main force defends.</summary>
        public override PlayerId Requester(EnemyTeamRequest request) => request.Marker.Sender;

        public override EnemyTeamAnswerKind Kind(EnemyTeamRequest request) => EnemyTeamAnswerKind.AllyDefense;

        /// <summary>
        /// The allied station of <paramref name="requester"/> faces at least the force this group fights where it
        /// stands: the group leaves its own fight to answer.
        /// </summary>
        private bool IsThreatLarger(PlayerId requester) =>
            _teamPicture.Cooperation.IsDefenseThreatAtLeast(requester, _group.LocalThreatForce, BattleClock.CurrentElapsed);

        /// <summary>
        /// A Defend request for an allied AI station under pressure when this player's main force is free (no station
        /// pressure of its own) and every answering allied main force together with the station's defenders beats the
        /// attackers (<see cref="TeamAiCooperation.TryGetDefenseAssignment"/>); recovery does not block it. Null otherwise.
        /// User 2026-12-04: a lost fight, or a fleet pressed at home while the allied station faces the larger threat,
        /// still answers as a last resort (<see cref="TeamAiCooperation.TryGetLastResortDefense"/>) and holds at the
        /// station; only an own station about to fall keeps the fleet.
        /// </summary>
        /// <remarks>
        /// S5: <paramref name="attacker"/> is the known hostile ship nearest the station (the answer attacks it); null
        /// attack-moves to the station. An answer with no known attacker and no hostile near the group for
        /// <see cref="EnemyStrategicContextBuilder.ALLY_DEFENSE_IDLE_SECONDS"/> is released for
        /// <see cref="EnemyStrategicContextBuilder.ALLY_DEFENSE_RELEASE_SECONDS"/>, so the normal decision (an assault as
        /// relief) runs.
        /// </remarks>
        private TacticalMarker SelectAllyDefenseRequest(float now, out IEntity attacker)
        {
            attacker = null;
            TeamAiCooperation cooperation = _teamPicture.Cooperation;
            PlayerId requester = PlayerId.None;
            Vector3 station = default;
            // A station about to fall keeps its fleet. Otherwise a request is answered even when the fight looks lost
            // or this fleet is pressed at home (2026-12-04 battle: 0-2 ally ships reached the sieged human station).
            bool lastResort = false;
            bool assigned = false;
            if (!_stationPressure.IsStationCritical)
            {
                assigned = CanAnswerRegularDefense(now) &&
                    cooperation.TryGetDefenseAssignment(_owner.Id, now,
                        EnemyAiDifficultyProfile.Get(_owner.Difficulty).RetreatAdvantage, out requester, out station,
                        _answeringRequester);
                // P2: the idle release holds back only the regular answer; a station that still asks gets its last resort.
                if (!assigned)
                {
                    assigned = lastResort = cooperation.TryGetLastResortDefense(_owner.Id, now, out requester, out station);
                }
            }
            // Pressed at home too: the fleet goes only when the allied station faces the larger threat.
            if (assigned && _stationPressure.HasPressure && !IsThreatLarger(requester))
            {
                assigned = false;
            }

            if (!assigned)
            {
                _allyDefenseIdleSince = float.NaN;
                _answeringRequester = PlayerId.None;
                return null;
            }

            _answeringRequester = requester;
            long id = -100L - requester.Index;
            if (_allyDefenseMarker == null || _allyDefenseMarker.Id != id ||
                (_allyDefenseMarker.Point - station).sqrMagnitude > 1f)
            {
                _allyDefenseMarker = new TacticalMarker(id, TacticalMarkerType.Defend, requester, _owner.Team, station,
                    -1, now, now + TeamAiCooperation.STALE_SECONDS);
            }

            attacker = _targets.FindStationAttacker(station, now, out float attackerDistance);
            bool idle = attacker == null && _group.LocalThreatForce.IsEmpty;
            if (!idle)
            {
                _allyDefenseIdleSince = float.NaN;
            }
            else if (float.IsNaN(_allyDefenseIdleSince))
            {
                _allyDefenseIdleSince = now;
            }

            float idleSeconds = float.IsNaN(_allyDefenseIdleSince) ? 0f : now - _allyDefenseIdleSince;
            // A last-resort answer is never released: the next cycle would take it up again.
            bool release = !lastResort && idleSeconds >= EnemyStrategicContextBuilder.ALLY_DEFENSE_IDLE_SECONDS;
            RecordAllyDefense(requester, attacker, attackerDistance, idleSeconds, release, lastResort);
            if (!release)
            {
                // A last-resort answer holds at the station under its guns; it does not flank the attackers' rear.
                // Online battle 20261206_205101: an answer at 4–9× local advantage held while the station fell from
                // 544k to 165k hull. A group that clearly beats the attackers flanks them instead.
                if (lastResort && !cooperation.OutmatchesDefenseThreat(requester, _group.OwnForce,
                        EnemyDefenseOrders.PRESS_ADVANTAGE, now))
                {
                    attacker = null;
                }

                return _allyDefenseMarker;
            }

            _allyDefenseReleasedUntil = now + EnemyStrategicContextBuilder.ALLY_DEFENSE_RELEASE_SECONDS;
            _allyDefenseIdleSince = float.NaN;
            _answeringRequester = PlayerId.None;
            attacker = null;
            return null;
        }

        private bool CanAnswerRegularDefense(float now) =>
            now >= _allyDefenseReleasedUntil && !_stationPressure.HasPressure;

        // S7: one allyDefense row per change of requester, target or release; idle seconds drift without a new row.
        private void RecordAllyDefense(PlayerId requester, IEntity attacker, float distance, float idleSeconds,
            bool release, bool lastResort)
        {
            string key = FormattableString.Invariant(
                $"requester={requester};attacker={(attacker == null ? 0 : attacker.Id)};released={release};lastResort={lastResort}");
            if (key == _lastAllyDefense)
            {
                return;
            }

            _lastAllyDefense = key;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "allyDefense", FormattableString.Invariant(
                $"responder={_owner.Id};{key};attackersKnown={attacker != null};nearestAttacker={(attacker == null ? -1f : distance):F0};idleSeconds={idleSeconds:F0}"));
        }
    }
}
