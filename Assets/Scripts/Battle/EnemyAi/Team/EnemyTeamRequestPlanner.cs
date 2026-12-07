using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using static EmpireAtWar.Battle.Navigation.FormationConversion;
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Team requests and answers of one context builder: ally defense, armada response, combined zone strike, last
    /// stand, team assault and the human-ally station pressure and siege. Writes the team cooperation for these.
    /// </summary>
    internal sealed class EnemyTeamRequestPlanner
    {
        private const float LOCAL_ENGAGEMENT_RADIUS = EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS;
        private const long ARMADA_MARKER_ID = -200L;
        /// <summary>Shortest time an intercept or gather answer stands before it may flip (W37).</summary>
        private const float ARMADA_RESPONSE_HOLD_SECONDS = 15f;
        /// <summary>The intercept point follows the armada only once it moved this far: one common weapon range.</summary>
        private const float ARMADA_REPOINT_DISTANCE = 500f;
        /// <summary>An answered armada missing for less than this keeps its answer (N4).</summary>
        private const float ARMADA_LOSS_GRACE_SECONDS = 6f;
        private const long ZONE_STRIKE_MARKER_ID = -300L;
        private const long HUMAN_PUSH_MARKER_ID = -400L;
        /// <summary>Allied human ships in a fight before the AI joins it.</summary>
        private const int HUMAN_PUSH_MIN_SHIPS = 3;
        /// <summary>A taken push is kept this long even when the rating dips.</summary>
        private const float HUMAN_PUSH_HOLD_SECONDS = 20f;
        /// <summary>A human ship counts as fighting while its target stands within this multiple of its weapon range.</summary>
        private const float HUMAN_PUSH_REACH_SCALE = 1.5f;
        private const string HUMAN_PUSH_REASON = "Push: joining the human ally's fight; together the team beats it.";
        /// <summary>Team platforms this close to a station make it a last-stand station (W48).</summary>
        private const float LAST_STAND_PLATFORM_REACH = 2000f;
        /// <summary>The last-stand gather point keeps this gap from the station hull, toward the map center.</summary>
        private const float LAST_STAND_HULL_GAP = 300f;
        /// <summary>G5: staging stand-off beyond the station's own reach.</summary>
        private const float ASSAULT_STAGE_MARGIN = 400f;
        /// <summary>Turns from the point opposite the lead a flank tries, in order (<see cref="GetFlankStaging"/>).</summary>
        private static readonly float[] FLANK_STAGING_ANGLES = { 0f, 90f, -90f, 135f, -135f };

        private readonly PlayerSlot _owner;
        private readonly IPlayerRoster _playerRoster;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly IReinforcementZoneSource _zones;
        private readonly TeamAiPicture _teamPicture;
        private readonly ForceCompositionBuilder _forceBuilder;
        private readonly HostileIntelModel _intel;
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly EnemyGroupForces _group;
        private readonly EnemyNearbyForces _nearby;
        private readonly EnemyTargetFinder _targets;
        private readonly EnemyCapturePlanner _capture;
        private readonly EnemyFleetSituation _fleet;
        private readonly ForceComposition _alliedReach = new ForceComposition();
        private readonly Dictionary<PlayerId, EnemyStationPressureTracker> _humanStationPressure =
            new Dictionary<PlayerId, EnemyStationPressureTracker>();
        private readonly ForceComposition _humanStationAttackers = new ForceComposition();
        private readonly ForceComposition _humanStationDefenders = new ForceComposition();
        private readonly EnemyAllySiegeLatch _siegeLatch = new EnemyAllySiegeLatch();
        private readonly List<IEntity> _allyHumanShips = new List<IEntity>();
        private TacticalMarker _allyDefenseMarker;
        private float _allyDefenseIdleSince = float.NaN;
        private float _allyDefenseReleasedUntil = float.NegativeInfinity;
        // The allied station this main force answers; None while it answers none (F3 latch).
        private PlayerId _answeringRequester;
        private string _lastAllyDefense;
        private TacticalMarker _armadaMarker;
        private string _lastArmadaResponse;
        private float _armadaResponseSince = float.NegativeInfinity;
        // P1b: the answered armada (HostileArmada.Id, 0 = none) and its commitment; replaces N3's 15 s distance tracking.
        private readonly EnemyTargetCommitment _armadaCommitment = new EnemyTargetCommitment();
        private int _armadaId;
        private string _lastArmadaPick;
        private string _armadaPickCause;
        private float _armadaPickSince;
        private float _armadaLastSeen = float.NegativeInfinity;
        private string _armadaReason;
        private TacticalMarker _zoneStrikeMarker;
        private readonly ForceComposition _humanPushAllies = new ForceComposition();
        private readonly ForceComposition _humanPushHostiles = new ForceComposition();
        private TacticalMarker _humanPushMarker;
        private IEntity _humanPushTarget;
        private float _humanPushSince = float.NegativeInfinity;
        private float _humanPushSeen = float.NegativeInfinity;
        private Predicate<IEntity> _includeAlliedUnit;
        private Vector3 _humanStationCenter;
        private Predicate<HostileSighting> _includeHumanStationThreat;

        public EnemyTeamRequestPlanner(PlayerSlot owner, IPlayerRoster playerRoster, AiWorldSnapshot worldSnapshot,
            IReinforcementZoneSource zones, TeamAiPicture teamPicture, ForceCompositionBuilder forceBuilder,
            HostileIntelModel intel, EnemyStationPressureTracker stationPressure, EnemyGroupForces group,
            EnemyNearbyForces nearby, EnemyTargetFinder targets, EnemyCapturePlanner capture, EnemyFleetSituation fleet)
        {
            _owner = owner;
            _playerRoster = playerRoster;
            _worldSnapshot = worldSnapshot;
            _zones = zones;
            _teamPicture = teamPicture;
            _forceBuilder = forceBuilder;
            _intel = intel;
            _stationPressure = stationPressure;
            _group = group;
            _nearby = nearby;
            _targets = targets;
            _capture = capture;
            _fleet = fleet;
        }

        /// <summary>G2 telemetry: <c>siege=orders|damage|fight;humanShips=n;siegeStation=id</c>.</summary>
        internal string SiegeTelemetry => _siegeLatch.StationId == 0 ? "siege=none" :
            FormattableString.Invariant(
                $"siege={_siegeLatch.Evidence.ToString().Replace(", ", "|").ToLowerInvariant()};humanShips={_siegeLatch.HumanShips};siegeStation={_siegeLatch.StationId}");

        // W7: copy of EnemyStrategicContextBuilder.CenterPosition.
        private Vector3? CenterPosition => EnemyZoneGeometry.GetCenter(_zones.Zones)?.Center;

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
        internal TacticalMarker SelectAllyDefenseRequest(out IEntity attacker)
        {
            attacker = null;
            float now = BattleClock.CurrentElapsed;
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
            if (assigned && _stationPressure.HasPressure && !IsAllyDefenseThreatLarger(requester))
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

        /// <summary>
        /// The allied station of <paramref name="requester"/> faces at least the force this group fights where it
        /// stands: the group leaves its own fight to answer.
        /// </summary>
        internal bool IsAllyDefenseThreatLarger(PlayerId requester) =>
            _teamPicture.Cooperation.IsDefenseThreatAtLeast(requester, _group.LocalThreatForce, BattleClock.CurrentElapsed);

        /// <summary>
        /// The main force's answer to the most dangerous armada that threatens a team station or held zone (W53), rated
        /// like the fleet (W63): what each side can bring to the asset within the reach window, plus reinforcements.
        /// An Attack toward the armada only when the team's ships alone beat it by the attack ratio; else a Defend at
        /// the asset, where its platforms and stations fight too. Null under own station pressure, while hunting,
        /// assaulting, defending or retreating, or with no such armada; a null answer resets the response hold (W49).
        /// </summary>
        internal TacticalMarker SelectArmadaResponse(EnemyStrategicState planned, out string reason)
        {
            reason = null;
            float now = BattleClock.CurrentElapsed;
            EnemyAiDifficultyProfile profile = EnemyAiDifficultyProfile.Get(_owner.Difficulty);
            HostileArmada best = null;
            float bestValue = float.PositiveInfinity;
            HostileArmada current = null;
            float currentValue = 0f;
            EnemyTargetDropCause currentInvalid = _armadaId == 0 ? EnemyTargetDropCause.None : EnemyTargetDropCause.Gone;
            bool canRespond = CanRespondToArmada(planned);
            if (canRespond)
            {
                foreach (HostileArmada candidate in _teamPicture.Armadas)
                {
                    bool isCurrent = candidate.Id == _armadaId;
                    if (!IsAnswerableArmada(candidate, profile))
                    {
                        if (isCurrent)
                        {
                            currentInvalid = EnemyTargetDropCause.NoThreat;
                        }

                        continue;
                    }
                    // P1c F-d (user 2026-12-05): an answer whose way passes a hostile fleet this group does not beat is
                    // not taken (battle 145834: the group flew through the player's fleet to an ally's lost zone).
                    if (IsArmadaRouteBlocked(candidate, profile))
                    {
                        if (isCurrent)
                        {
                            currentInvalid = EnemyTargetDropCause.Blocked;
                        }

                        continue;
                    }
                    float value = RateAgainstArmada(_group.OwnForce, _group.OwnForceValue, candidate, true);
                    if (isCurrent)
                    {
                        current = candidate;
                        currentValue = value;
                        currentInvalid = EnemyTargetDropCause.Kept;
                    }
                    if (value >= bestValue)
                    {
                        continue;
                    }

                    best = candidate;
                    bestValue = value;
                }
            }
            // P1b: one armada through EnemyTargetCommitment. The weakest-rated armada was picked every cycle once the
            // 15 s hold ran out, and the answer hopped between two armadas 3,300 apart (battle 132426). Lower rating =
            // more urgent, so the rating is the cost.
            HostileArmada armada = SelectArmada(best, bestValue, current, currentValue, currentInvalid, now);
            // N4: an armada that drops below the armada test for a moment keeps its answer for a short grace;
            // the answer switched on and off every few seconds and flipped ships between orders (2026-11-26).
            if (armada == null && canRespond && _armadaMarker != null &&
                now - _armadaLastSeen < ARMADA_LOSS_GRACE_SECONDS && currentInvalid != EnemyTargetDropCause.Blocked)
            {
                reason = _armadaReason;
                return _armadaMarker;
            }
            if (armada == null)
            {
                ClearArmadaAnswer(now, "response=none");
                return null;
            }
            float advantage = armada == current ? currentValue : bestValue;
            // The platforms at the asset fight only where they stand: away from them the ships must win alone.
            float mobile = RateAgainstArmada(_group.OwnForce, _group.OwnForceValue, armada, false);
            bool wasIntercept = _armadaMarker != null && _armadaMarker.Type == TacticalMarkerType.Attack;
            bool intercept = EnemyStrikeRules.KeepsIntercept(wasIntercept, mobile, profile.RequiredAttackRatio);
            // A response is kept for ARMADA_RESPONSE_HOLD_SECONDS: gather and intercept flipped every 3–40 s (W37).
            if (_armadaMarker != null && now - _armadaResponseSince < ARMADA_RESPONSE_HOLD_SECONDS)
            {
                intercept = wasIntercept;
            }
            // A lost zone is only retaken by an intercept the ships win alone: no own platform is left to hold under.
            if (!intercept && armada.AssetKind == ArmadaAssetKind.LostZone)
            {
                ClearArmadaAnswer(now, "response=none;lostZoneOutmatched");
                return null;
            }
            // P3 step 4: a nearby fleet that threatens no asset is only intercepted; there is nothing to hold or
            // gather at (user battle 2026-12-06 12:57: "Hold … threatens its None" sent the outmatched group to it).
            if (!intercept && !armada.ThreatensAsset)
            {
                ClearArmadaAnswer(now, "response=none;noAssetOutmatched");
                return null;
            }
            TacticalMarkerType type = intercept ? TacticalMarkerType.Attack : TacticalMarkerType.Defend;
            if (_armadaMarker == null || _armadaMarker.Type != type)
            {
                _armadaResponseSince = now;
            }

            Vector3 point = intercept || !armada.ThreatensAsset ? armada.Center : armada.AssetPosition;
            bool holds = !intercept && advantage >= profile.RetreatAdvantage;
            EnemyArmadaAnswerMode answer = intercept ? EnemyArmadaAnswerMode.Intercept
                : holds ? EnemyArmadaAnswerMode.Hold : EnemyArmadaAnswerMode.Gather;
            // Each new point re-orders every ship: keep it while the armada moves less than one weapon range.
            if (_armadaMarker == null || _armadaMarker.Type != type ||
                EnemyZoneGeometry.PlanarDistance(_armadaMarker.Point, point) > ARMADA_REPOINT_DISTANCE)
            {
                _armadaMarker = new TacticalMarker(ARMADA_MARKER_ID, type, _owner.Id, _owner.Team, point, -1, now,
                    now + TeamAiCooperation.STALE_SECONDS);
            }
            _armadaLastSeen = now;
            RecordArmadaPick(armada.Id, _armadaMarker.Point, answer, mobile, advantage, now);
            reason = intercept
                ? "Intercept: the team's ships beat the armada that threatens its " + armada.AssetKind + "."
                : holds
                    ? "Hold: the team beats the armada that threatens its " + armada.AssetKind + " only under its platforms."
                    : "Gather: an armada stronger than the team threatens its " + armada.AssetKind + "; hold under its platforms.";
            _armadaReason = reason;
            RecordArmadaResponse(FormattableString.Invariant(
                $"response={EnemyArmadaAnswerModeLabels.ToLabel(answer)};asset={armada.AssetKind};assetAt=({armada.AssetPosition.x:F0} {armada.AssetPosition.z:F0});armadaShips={armada.Ships};advantage={advantage:F2};mobile={mobile:F2}"));
            return _armadaMarker;
        }

        /// <summary>An own ship of the group stands within <see cref="EnemyStrategicContextBuilder.FIGHT_RATING_RADIUS"/> of the armada.</summary>
        private bool CanRespondToArmada(EnemyStrategicState planned) =>
            !_stationPressure.HasPressure && _group.OwnShips.Count > 0 && planned is not (
                EnemyStrategicState.HuntFleet or EnemyStrategicState.AssaultBase or EnemyStrategicState.DefendBase or
                EnemyStrategicState.RetreatValue);

        private bool IsAnswerableArmada(HostileArmada candidate, EnemyAiDifficultyProfile profile) =>
            (candidate.ThreatensAsset || BeatsNearbyArmada(candidate, profile)) &&
            EnemyStrikeRules.IsArmada(candidate, CombatMatchup.Advantage(_group.OwnForce, candidate.Strength));

        private bool BeatsNearbyArmada(HostileArmada candidate, EnemyAiDifficultyProfile profile) =>
            IsNearGroup(candidate) &&
            RateAgainstArmada(_group.OwnForce, _group.OwnForceValue, candidate, false) >= profile.RequiredAttackRatio;

        private bool IsNearGroup(HostileArmada armada)
        {
            for (int i = 0; i < _group.OwnShips.Count; i++)
            {
                if (EnemyZoneGeometry.PlanarDistance(_group.OwnShips[i].WorldPosition, armada.Center) <=
                    EnemyStrategicContextBuilder.FIGHT_RATING_RADIUS)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// P1b: <paramref name="current"/> (the armada answered so far) or <paramref name="best"/> through
        /// <see cref="EnemyTargetCommitment"/>. Ratings are costs (lower = more urgent). Null when neither is left.
        /// </summary>
        private HostileArmada SelectArmada(HostileArmada best, float bestValue, HostileArmada current, float currentValue,
            EnemyTargetDropCause currentInvalid, float now)
        {
            bool currentValid = currentInvalid == EnemyTargetDropCause.Kept;
            string selected = _armadaCommitment.Select(best == null ? null : best.Id.ToString(CultureInfo.InvariantCulture),
                -bestValue, current == null ? null : current.Id.ToString(CultureInfo.InvariantCulture), -currentValue,
                currentValid, now, EnemyTargetDropCauseLabels.ToLabel(currentInvalid));
            if (_armadaCommitment.Changed)
            {
                _armadaPickCause = _armadaCommitment.LastCause;
            }

            HostileArmada armada = currentValid && current != null &&
                selected == current.Id.ToString(CultureInfo.InvariantCulture) ? current : best;
            _armadaId = armada == null ? 0 : armada.Id;
            return armada;
        }

        /// <summary>
        /// P1c F-d: another known armada the group does not beat (attack ratio) stands within
        /// <see cref="HostileArmadaTracker.LINK_RADIUS"/> of the straight way from the group to <paramref name="target"/>.
        /// </summary>
        private bool IsArmadaRouteBlocked(HostileArmada target, EnemyAiDifficultyProfile profile)
        {
            Vector3 from = _group.LocalOrigin;
            foreach (HostileArmada other in _teamPicture.Armadas)
            {
                if (other == target || CombatMatchup.Advantage(_group.OwnForce, other.Strength) >=
                    profile.RequiredAttackRatio)
                {
                    continue;
                }

                if (EnemyStrikeRules.IsRouteBlocked(from, target.Center, other.Center, HostileArmadaTracker.LINK_RADIUS))
                {
                    return true;
                }
            }
            return false;
        }

        private void ClearArmadaAnswer(float now, string response)
        {
            _armadaMarker = null;
            _armadaResponseSince = float.NegativeInfinity;
            if (_armadaId != 0)
            {
                _armadaCommitment.Select(null, 0f, null, 0f, false, now);
                RecordArmadaPick(0, Vector3.zero, EnemyArmadaAnswerMode.None, 0f, 0f, now);
            }
            _armadaId = 0;
            RecordArmadaResponse(response);
        }

        // P1b telemetry: one armadaPick row per change of armada or answer.
        private void RecordArmadaPick(int armadaId, Vector3 point, EnemyArmadaAnswerMode mode, float mobile,
            float advantage, float now)
        {
            string answer = EnemyArmadaAnswerModeLabels.ToLabel(mode);
            string key = FormattableString.Invariant($"{armadaId}/{answer}");
            if (key == _lastArmadaPick)
            {
                return;
            }

            bool armadaChanged = _lastArmadaPick == null || !_lastArmadaPick.StartsWith(armadaId + "/", StringComparison.Ordinal);
            string cause = _lastArmadaPick == null ? "new" : armadaChanged ? _armadaPickCause ?? "better" : "answer";
            float held = now - _armadaPickSince;
            _lastArmadaPick = key;
            _armadaPickSince = now;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "armadaPick", FormattableString.Invariant(
                $"group={_group.GroupId}; armada={(armadaId == 0 ? "none" : armadaId.ToString(CultureInfo.InvariantCulture))}; point=({point.x:F0} {point.z:F0}); answer={answer}; cause={cause}; heldSeconds={held:F1}; mobile={mobile:F2}; advantage={advantage:F2}"));
        }

        /// <summary>W47 AllyCombined: asks the team for a combined strike on a pool zone (see <see cref="TeamAiCooperation.RequestZoneStrike"/>).</summary>
        internal void RequestAllyZoneStrike(string zoneId, Vector3 center, Vector3 staging, ForceComposition needed,
            bool committed) =>
            _teamPicture.Cooperation.RequestZoneStrike(_owner.Id, zoneId, center, staging, needed, committed, BattleClock.CurrentElapsed);

        /// <summary>W47 AllyCombined: no zone of this player waits for an ally any more.</summary>
        internal void ClearAllyZoneStrike() => _teamPicture.Cooperation.ClearZoneStrike(_owner.Id);

        /// <summary>
        /// W47 AllyCombined, answering side: a Defend marker for the main force at an allied player's combined zone
        /// strike (its staging point, then the zone once the ally attacks). Null in the opening, under own or team
        /// station pressure (the answer is released), while the main force defends or retreats, or with no request.
        /// </summary>
        internal TacticalMarker SelectAllyZoneStrike(EnemyStrategicState planned, out string reason)
        {
            reason = null;
            float now = BattleClock.CurrentElapsed;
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

            reason = "Joining an allied combined zone strike.";
            return _zoneStrikeMarker;
        }

        /// <summary>
        /// User 2026-12-07: the AI pushes with its human ally. When at least <see cref="HUMAN_PUSH_MIN_SHIPS"/> allied
        /// human ships fight hostiles and this fleet together with the allies there beats the hostiles there (attack
        /// ratio), the main force joins that fight. The push is kept <see cref="HUMAN_PUSH_HOLD_SECONDS"/> once taken and
        /// outlives a short lull (<see cref="ARMADA_LOSS_GRACE_SECONDS"/>). Never while the own station is pressed or the
        /// fleet retreats.
        /// </summary>
        internal TacticalMarker SelectHumanAllyPush(EnemyStrategicState planned, out string reason, out IEntity target)
        {
            reason = null;
            target = null;
            float now = BattleClock.CurrentElapsed;
            // Battle 20261207_125225: blocked in DefendBase and AssaultBase too, the push never fired during the human's
            // 485–1011 s offensives. Only a pressed own station or a retreat keeps the fleet out now.
            if (_stationPressure.HasPressure || _group.OwnShips.Count == 0 || planned == EnemyStrategicState.RetreatValue)
            {
                ClearHumanPush("blocked");
                return null;
            }
            int fighting = 0;
            Vector3 sum = default;
            IEntity hostile = null;
            PlayerId human = PlayerId.None;
            IReadOnlyList<AiWorldSnapshot.Entry> units = _worldSnapshot.LivingUnits;
            for (int i = 0; i < units.Count; i++)
            {
                AiWorldSnapshot.Entry unit = units[i];
                if (unit.Owner == _owner.Id || !unit.UnitTypeId.IsShip || !_playerRoster.IsAllied(_owner.Id, unit.Owner) ||
                    _playerRoster.Get(unit.Owner).IsAi ||
                    !unit.Entity.TryGetFacade(out IUnitCombatObserverFacade combat) || combat.Target == null ||
                    combat.Target.Status.IsDestroyed || !_playerRoster.IsHostile(_owner.Id, combat.Target.Owner) ||
                    !combat.Target.TryGetFacade(out IEntityTransformFacade targetTransform) ||
                    EnemyZoneGeometry.PlanarDistance(unit.Position, targetTransform.Transform.position) >
                    combat.WeaponRange * HUMAN_PUSH_REACH_SCALE)
                {
                    continue;
                }

                fighting++;
                sum += unit.Position;
                hostile ??= combat.Target;
                human = unit.Owner;
            }
            bool held = _humanPushMarker != null && now - _humanPushSince < HUMAN_PUSH_HOLD_SECONDS;
            if (fighting < HUMAN_PUSH_MIN_SHIPS)
            {
                if (KeepsHumanPushWithoutFight(now, held))
                {
                    reason = HUMAN_PUSH_REASON;
                    target = _humanPushTarget;
                    return _humanPushMarker;
                }
                ClearHumanPush("noFight");
                return null;
            }
            Vector3 center = sum / fighting;
            _nearby.BuildOwnNear(_humanPushAllies, center, LOCAL_ENGAGEMENT_RADIUS);
            _humanPushAllies.Add(_group.OwnForce);
            _nearby.BuildHostilesNear(_humanPushHostiles, center, LOCAL_ENGAGEMENT_RADIUS);
            float advantage = _humanPushHostiles.IsEmpty ? 0f
                : CombatMatchup.Advantage(_humanPushAllies, _humanPushHostiles);
            if (advantage < EnemyAiDifficultyProfile.Get(_owner.Difficulty).RequiredAttackRatio && !held)
            {
                ClearHumanPush("outmatched");
                return null;
            }
            if (_humanPushMarker == null)
            {
                _humanPushSince = now;
            }

            if (_humanPushMarker == null ||
                EnemyZoneGeometry.PlanarDistance(_humanPushMarker.Point, center) > ARMADA_REPOINT_DISTANCE)
            {
                _humanPushMarker = new TacticalMarker(HUMAN_PUSH_MARKER_ID, TacticalMarkerType.Attack, human, _owner.Team,
                    center, -1, now, now + TeamAiCooperation.STALE_SECONDS);
                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "humanPush", FormattableString.Invariant(
                    $"event=push;human={human};humanShips={fighting};at=({center.x:F0} {center.z:F0});advantage={advantage:F2};target={(hostile == null ? 0 : hostile.Id)}"));
            }
            if (_humanPushTarget == null || _humanPushTarget.Status.IsDestroyed)
            {
                _humanPushTarget = hostile;
            }

            _humanPushSeen = now;
            reason = HUMAN_PUSH_REASON;
            target = _humanPushTarget;
            return _humanPushMarker;
        }

        private bool KeepsHumanPushWithoutFight(float now, bool held) =>
            _humanPushMarker != null && (held || now - _humanPushSeen < ARMADA_LOSS_GRACE_SECONDS) &&
            _humanPushTarget != null && !_humanPushTarget.Status.IsDestroyed;

        private void ClearHumanPush(string cause)
        {
            if (_humanPushMarker == null)
            {
                return;
            }

            _humanPushMarker = null;
            _humanPushTarget = null;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "humanPush", "event=end;cause=" + cause);
        }

        /// <summary>W47 AllyCombined: ships of an allied player (not this one) can reach the area in the reach window.</summary>
        internal bool CanAlliesReach(Vector3 area)
        {
            _alliedReach.Clear();
            _forceBuilder.AddReachable(_alliedReach, _includeAlliedUnit ??= IncludeAlliedUnit, area, LOCAL_ENGAGEMENT_RADIUS,
                EnemyFleetRating.REACH_WINDOW_SECONDS);
            return !_alliedReach.IsEmpty;
        }

        /// <summary>W48: a known hostile armada threatens a team station.</summary>
        internal bool IsArmadaThreateningTeamStation()
        {
            foreach (HostileArmada armada in _teamPicture.Armadas)
            {
                if (armada.AssetKind == ArmadaAssetKind.Station)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// W48: where a last stand gathers: beside the living team station with the most team platforms within
        /// 2000 units (ties: the nearest to <paramref name="origin"/>), on its side toward the map center and clear of its
        /// hull. False when the team has no living station.
        /// </summary>
        internal bool TryGetLastStandPoint(Vector3 origin, out Vector3 point)
        {
            point = default;
            AiWorldSnapshot.Entry best = default;
            int bestPlatforms = -1;
            float bestDistance = float.PositiveInfinity;
            IReadOnlyList<AiWorldSnapshot.Entry> bases = _worldSnapshot.Bases;
            for (int i = 0; i < bases.Count; i++)
            {
                AiWorldSnapshot.Entry station = bases[i];
                if (!_playerRoster.IsAllied(_owner.Id, station.Owner) || station.Entity.Status.IsDestroyed)
                {
                    continue;
                }

                int platforms = CountTeamPlatforms(station.Position);
                float distance = EnemyZoneGeometry.PlanarDistance(station.Position, origin);
                if (platforms < bestPlatforms || platforms == bestPlatforms && distance >= bestDistance)
                {
                    continue;
                }

                best = station;
                bestPlatforms = platforms;
                bestDistance = distance;
            }
            if (bestPlatforms < 0)
            {
                return false;
            }

            Vector3 toCenter = (CenterPosition ?? origin) - best.Position;
            toCenter.y = 0f;
            float clearance = best.Entity.GetFacade<INavigationFootprintFacade>().NavigationRadius + LAST_STAND_HULL_GAP;
            point = toCenter.sqrMagnitude < 1f ? best.Position : best.Position + toCenter.normalized * clearance;
            return true;
        }

        /// <summary>
        /// G5: joins the team assault on the context's hostile station. The lead stages on its own bearing, a flank on the
        /// opposite side (of the lead AI or of a sieging human); both hold there until the joint final leg starts.
        /// </summary>
        internal void UpdateTeamAssault(EnemyStrategicContext context, float now)
        {
            context.AssaultStaging = null;
            IEntity station = context.EnemyBaseTarget;
            if (station == null || station.Status.IsDestroyed || context.Ships.Count == 0)
            {
                LeaveTeamAssault();
                return;
            }
            Vector3 stationPosition = station.GetFacade<IEntityTransformFacade>().Transform.position;
            Vector3 approach = ToVector(EnemyStrategicContextBuilder.CalculateFleetCenter(context.Ships));
            Vector3? humanSiegeFrom = context.Snapshot.JoinsAllyAssault && _siegeLatch.StationId == station.Id
                ? GetAlliedHumanCenter(stationPosition) : null;
            TeamAiCooperation cooperation = _teamPicture.Cooperation;
            TeamAssaultRole role = cooperation.JoinAssault(_owner.Id, station.Id, stationPosition, approach,
                humanSiegeFrom, now, out Vector3 bearing);
            context.AssaultGate += $";teamAssault={role}";
            if (role == TeamAssaultRole.None)
            {
                return;
            }

            float standOff = (station.TryGetFacade(out IStationHullFacade hull) ? hull.GetHullRadius(stationPosition) : 0f) +
                GetWeaponRange(station) + ASSAULT_STAGE_MARGIN;
            Vector3 staging = role == TeamAssaultRole.Lead
                ? stationPosition + bearing * standOff
                : GetFlankStaging(stationPosition, bearing, standOff);
            // L6: a force already inside the stand-off is in the fight; it is never pulled back out to stage.
            bool staged = EnemyZoneGeometry.PlanarDistance(approach, staging) <= FleetCohesion.RADIUS ||
                EnemyZoneGeometry.PlanarDistance(approach, stationPosition) <= standOff;
            cooperation.ReportStaged(_owner.Id, station.Id, staged);
            if (!cooperation.CanStartFinalLeg(station.Id, now))
            {
                context.AssaultStaging = staging;
            }

            context.AssaultGate += $";staged={staged};finalLeg={context.AssaultStaging == null}";
        }

        /// <summary>
        /// The flank's staging point: opposite the lead's bearing, unless that lies outward of the station (farther from
        /// the center zone than the station plus half the stand-off). Battle 20261207_125225: a station near the map edge
        /// put the flank 500 outside the map; the ally waited out the 60 s timeout and attacked alone. Then the sides
        /// (±90°), then ±45° from the lead's bearing; else beside the lead.
        /// </summary>
        private Vector3 GetFlankStaging(Vector3 station, Vector3 bearing, float standOff)
        {
            if (!(CenterPosition is Vector3 center))
            {
                return station - bearing * standOff;
            }

            float limit = EnemyZoneGeometry.PlanarDistance(station, center) + standOff * 0.5f;
            foreach (float angle in FLANK_STAGING_ANGLES)
            {
                Vector3 staging = station + Quaternion.AngleAxis(angle, Vector3.up) * -bearing * standOff;
                if (EnemyZoneGeometry.PlanarDistance(staging, center) <= limit)
                {
                    return staging;
                }
            }
            return station + bearing * standOff;
        }

        internal void LeaveTeamAssault() => _teamPicture.Cooperation.LeaveAssault(_owner.Id);

        /// <summary>
        /// L4 (2026-11-30 battle): human allies never ask for help, so each AI asks the team on their behalf. A human
        /// ally's station under pressure (losing durability or a visible attacker at it) gets a team defense request
        /// keyed by its owner; the free AI main forces answer it like an AI ally's request.
        /// </summary>
        internal void AssessHumanAllyStations(float now)
        {
            IReadOnlyList<AiWorldSnapshot.Entry> bases = _worldSnapshot.Bases;
            for (int i = 0; i < bases.Count; i++)
            {
                AiWorldSnapshot.Entry station = bases[i];
                if (station.Owner == _owner.Id || !_playerRoster.IsAllied(_owner.Id, station.Owner) ||
                    _playerRoster.Get(station.Owner).IsAi)
                {
                    continue;
                }

                IHealthModelObserver health = station.Entity.Health();
                if (health.IsDestroyed)
                {
                    _teamPicture.Cooperation.ClearDefense(station.Owner);
                    continue;
                }
                if (!_humanStationPressure.TryGetValue(station.Owner, out EnemyStationPressureTracker pressure))
                {
                    _humanStationPressure.Add(station.Owner, pressure = new EnemyStationPressureTracker());
                }

                float maximum = (health.HullPercentage > 0f ? health.Hull / health.HullPercentage : 0f) +
                    (health.ShieldPercentage > 0f ? health.Shields / health.ShieldPercentage : 0f);
                IEntity attacker = _targets.FindStationAttacker(station.Position, now, out _);
                pressure.Update(station.Id, health.Hull + health.Shields, Mathf.Max(maximum, 1f), now,
                    attacker == null ? 0L : attacker.Id);
                // P2: no clear here. This tracker is one AI's view; clearing deleted the request another AI had just
                // written. The request lapses after TeamAiCooperation.STALE_SECONDS once no AI renews it.
                if (!pressure.HasPressure)
                {
                    continue;
                }
                _humanStationCenter = station.Position;
                _includeHumanStationThreat ??= sighting => _playerRoster.IsHostile(_owner.Id, sighting.Owner) &&
                    EnemyZoneGeometry.PlanarDistance(ToVector(sighting.Position), _humanStationCenter) <= LOCAL_ENGAGEMENT_RADIUS;
                _forceBuilder.BuildKnown(_humanStationAttackers, _intel, now, _includeHumanStationThreat);
                _nearby.BuildOwnNear(_humanStationDefenders, station.Position, LOCAL_ENGAGEMENT_RADIUS);
                _teamPicture.Cooperation.RequestDefense(station.Owner, station.Position, now, _humanStationAttackers,
                    _humanStationDefenders);
            }
        }

        /// <summary>
        /// G2 (2026-11-30): the hostile station allied human ships siege, nearest <paramref name="origin"/> first; null
        /// when none. Evidence: attack orders on the station, its platforms or its defenders; fire on the station or a
        /// platform; a sustained fight with defenders in front of it. Reach comes from weapon ranges, not a constant.
        /// </summary>
        internal IEntity FindAllyAssaultStation(Vector3 origin, float now)
        {
            _allyHumanShips.Clear();
            IReadOnlyList<AiWorldSnapshot.Entry> units = _worldSnapshot.LivingUnits;
            for (int i = 0; i < units.Count; i++)
            {
                AiWorldSnapshot.Entry unit = units[i];
                if (unit.Owner != _owner.Id && unit.UnitTypeId.IsShip && _playerRoster.IsAllied(_owner.Id, unit.Owner) &&
                    !_playerRoster.Get(unit.Owner).IsAi)
                {
                    _allyHumanShips.Add(unit.Entity);
                }
            }
            IEntity latched = null;
            IReadOnlyList<AiWorldSnapshot.Entry> bases = _worldSnapshot.Bases;
            for (int i = 0; i < bases.Count && _allyHumanShips.Count > 0; i++)
            {
                AiWorldSnapshot.Entry station = bases[i];
                if (!_playerRoster.IsHostile(_owner.Id, station.Owner) || station.Entity.Status.IsDestroyed)
                {
                    continue;
                }

                AllySiegeEvidence evidence = GetSiegeEvidence(station, out int humanShips);
                _siegeLatch.Observe(station.Id, evidence, humanShips, EnemyZoneGeometry.PlanarDistance(origin, station.Position), now);
                if (station.Id == _siegeLatch.StationId)
                {
                    latched = station.Entity;
                }
            }
            long siegeId = _siegeLatch.Resolve(now);
            if (siegeId == 0)
            {
                return null;
            }

            if (latched != null && latched.Id == siegeId)
            {
                return latched;
            }

            for (int i = 0; i < bases.Count; i++)
            {
                if (bases[i].Id == siegeId)
                {
                    return bases[i].Entity;
                }
            }

            return null;
        }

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

        // W7: copy of EnemyStrategicContextBuilder.RateAgainstArmada.
        private float RateAgainstArmada(ForceComposition own, float ownValue, HostileArmada armada, bool atAsset) =>
            _group.RateReachAt(own, ownValue, armada.ThreatensAsset ? armada.AssetPosition : armada.Center, atAsset);

        // One armadaResponse row per change of response or asset; ship count and advantage drift without a new row.
        private void RecordArmadaResponse(string details)
        {
            int cut = details.IndexOf(";armadaShips=", StringComparison.Ordinal);
            string key = cut < 0 ? details : details.Substring(0, cut);
            if (key == _lastArmadaResponse)
            {
                return;
            }

            bool first = _lastArmadaResponse == null;
            _lastArmadaResponse = key;
            if (first && cut < 0)
            {
                return;
            }

            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "armadaResponse", details);
        }

        private bool IncludeAlliedUnit(IEntity entity) =>
            entity.Owner != _owner.Id && _playerRoster.IsAllied(_owner.Id, entity.Owner);

        private int CountTeamPlatforms(Vector3 station)
        {
            int count = 0;
            IReadOnlyList<AiWorldSnapshot.Entry> structures = _worldSnapshot.RaidStructures;
            for (int i = 0; i < structures.Count; i++)
            {
                AiWorldSnapshot.Entry entry = structures[i];
                if (_playerRoster.IsAllied(_owner.Id, entry.Owner) && !entry.Entity.Status.IsDestroyed &&
                    entry.Entity.TryGetFacade(out IStructureKindFacade structure) &&
                    structure.Kind == StructureKind.DefendPlatform &&
                    EnemyZoneGeometry.PlanarDistance(entry.Position, station) <= LAST_STAND_PLATFORM_REACH)
                {
                    count++;
                }
            }
            return count;
        }

        /// <summary>Center of the allied human ships within two engagement radii of the station; null when none.</summary>
        private Vector3? GetAlliedHumanCenter(Vector3 station)
        {
            Vector3 sum = Vector3.zero;
            int count = 0;
            for (int i = 0; i < _allyHumanShips.Count; i++)
            {
                Vector3 position = _allyHumanShips[i].GetFacade<IEntityTransformFacade>().Transform.position;
                if (EnemyZoneGeometry.PlanarDistance(position, station) > 2f * LOCAL_ENGAGEMENT_RADIUS)
                {
                    continue;
                }

                sum += position;
                count++;
            }
            return count == 0 ? null : sum / count;
        }

        private AllySiegeEvidence GetSiegeEvidence(AiWorldSnapshot.Entry station, out int humanShips)
        {
            AllySiegeEvidence evidence = AllySiegeEvidence.None;
            humanShips = 0;
            float hullRadius = station.Entity.TryGetFacade(out IStationHullFacade hull)
                ? hull.GetHullRadius(station.Position) : 0f;
            float stationReach = GetWeaponRange(station.Entity);
            for (int i = 0; i < _allyHumanShips.Count; i++)
            {
                IEntity human = _allyHumanShips[i];
                AllySiegeEvidence shipEvidence = AllySiegeEvidence.None;
                bool hasCombat = human.TryGetFacade(out IUnitCombatObserverFacade combat);
                if (hasCombat && HasStationAttackOrderInRadar(human, combat, station, hullRadius, stationReach))
                {
                    shipEvidence |= AllySiegeEvidence.Orders;
                }

                if (hasCombat && combat.Target != null &&
                    IsStationSide(combat.Target, station, hullRadius, stationReach, out float targetDistance))
                {
                    if (IsStationOrPlatform(combat.Target, station))
                    {
                        shipEvidence |= AllySiegeEvidence.Damage;
                    }
                    else if (EnemyZoneGeometry.PlanarDistance(human.GetFacade<IEntityTransformFacade>().Transform.position,
                                 station.Position) >= targetDistance)
                    {
                        shipEvidence |= AllySiegeEvidence.Fight;
                    }
                }
                if (shipEvidence == AllySiegeEvidence.None)
                {
                    continue;
                }

                evidence |= shipEvidence;
                humanShips++;
            }
            return evidence;
        }

        /// <summary>
        /// The station itself, or a hostile unit of its owner's team inside its own or the station's weapon reach of the
        /// station hull (a platform or a defender).
        /// </summary>
        private bool HasStationAttackOrderInRadar(IEntity human, IUnitCombatObserverFacade combat,
            AiWorldSnapshot.Entry station, float hullRadius, float stationReach)
        {
            if (!human.TryGetFacade(out IUnitOrderObserverFacade orders) ||
                orders.CurrentOrder != UnitOrderType.Attack || orders.AttackTarget == null)
            {
                return false;
            }
            float distance = EnemyZoneGeometry.PlanarDistance(
                human.GetFacade<IEntityTransformFacade>().Transform.position, station.Position);
            return distance <= hullRadius + stationReach + combat.RadarRange &&
                IsStationSide(orders.AttackTarget, station, hullRadius, stationReach, out _);
        }

        private static bool IsStationOrPlatform(IEntity target, AiWorldSnapshot.Entry station) =>
            target == station.Entity ||
            target.TryGetFacade(out IStructureKindFacade kind) && kind.Kind == StructureKind.DefendPlatform;

        private bool IsStationSide(IEntity target, AiWorldSnapshot.Entry station, float hullRadius, float stationReach,
            out float distance)
        {
            distance = 0f;
            if (target == station.Entity)
            {
                return true;
            }

            if (target.Status.IsDestroyed || !_playerRoster.IsHostile(_owner.Id, target.Owner) ||
                !_playerRoster.IsAllied(station.Owner, target.Owner) ||
                !target.TryGetFacade(out IEntityTransformFacade transform))
            {
                return false;
            }

            distance = EnemyZoneGeometry.PlanarDistance(transform.Transform.position, station.Position);
            return distance <= hullRadius + Mathf.Max(stationReach, GetWeaponRange(target));
        }

        private static float GetWeaponRange(IEntity entity) =>
            entity.TryGetFacade(out IUnitCombatObserverFacade combat) ? combat.WeaponRange :
            entity.TryGetFacade(out IWeaponReachFacade reach) ? reach.WeaponRange : 0f;

    }
}
