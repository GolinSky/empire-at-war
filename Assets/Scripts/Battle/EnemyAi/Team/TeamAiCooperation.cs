using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Per-team cooperation state shared by allied AI commanders: capture reservations, main-force strike
    /// strength, the shared focus enemy, station-defense requests and combined zone strikes (W47 AllyCombined).
    /// Human allies never publish here.
    /// </summary>
    public sealed class TeamAiCooperation
    {
        /// <summary>Published data older than this is ignored: twice the slowest decision interval (4 s) plus slack.</summary>
        public const float STALE_SECONDS = 10f;
        /// <summary>A combined zone strike request lapses this long after it was first made for its zone.</summary>
        public const float ZONE_STRIKE_SECONDS = 90f;

        private readonly Dictionary<PlayerId, HashSet<string>> _reservations = new Dictionary<PlayerId, HashSet<string>>();
        private readonly Dictionary<PlayerId, Strike> _strikes = new Dictionary<PlayerId, Strike>();
        private readonly Dictionary<PlayerId, DefenseRequest> _defenseRequests = new Dictionary<PlayerId, DefenseRequest>();
        private readonly Dictionary<PlayerId, ZoneStrike> _zoneStrikes = new Dictionary<PlayerId, ZoneStrike>();
        // Responder → the requester whose zone strike it answers: one at a time.
        private readonly Dictionary<PlayerId, PlayerId> _zoneStrikeAnswers = new Dictionary<PlayerId, PlayerId>();
        private readonly ForceComposition _combined = new ForceComposition();
        /// <summary>G5: one team assault per hostile station id.</summary>
        private readonly Dictionary<long, TeamAssault> _assaults = new Dictionary<long, TeamAssault>();
        private readonly List<long> _staleAssaults = new List<long>();
        /// <summary>A flank or lead waits at its staging point at most this long for the other side.</summary>
        public const float ASSAULT_STAGE_TIMEOUT_SECONDS = 60f;
        /// <summary>
        /// G2: a team assault keeps its staging clock, its coordination and its started final leg while a member joined
        /// it within this time; a leave, a lead swap or an empty assault shorter than this restarts nothing. Battle
        /// 20261210_134157: a 56 s leave restarted the 60 s wait, and a 7 s leave of the lead sent both fleets back to
        /// staging while they fired on the station.
        /// </summary>
        public const float ASSAULT_REJOIN_SECONDS = 120f;
        /// <summary>Why the staging clock last started (team assault gate text <c>stageStart=</c>): a new assault.</summary>
        internal const string STAGE_START_NEW = "new";
        /// <summary>The assault became a team assault (first time within <see cref="ASSAULT_REJOIN_SECONDS"/>).</summary>
        internal const string STAGE_START_COORDINATED = "coordinated";
        /// <summary>A lapsed human lead handed over to an AI lead.</summary>
        internal const string STAGE_START_LEAD = "lead";
        /// <summary>A rejoin or a lead swap within <see cref="ASSAULT_REJOIN_SECONDS"/> kept the running clock.</summary>
        internal const string STAGE_START_KEPT = "kept";

        public PlayerId FocusEnemy { get; set; }

        public void PublishReservations(PlayerId player, IEnumerable<string> objectiveIds)
        {
            HashSet<string> reserved = GetReservations(player);
            reserved.Clear();
            reserved.UnionWith(objectiveIds);
        }

        public void AddReservations(PlayerId player, IEnumerable<string> objectiveIds) =>
            GetReservations(player).UnionWith(objectiveIds);

        /// <summary>
        /// True when an ally holds <paramref name="objectiveId"/>. When both hold it, the lower player index keeps it,
        /// so a simultaneous claim resolves to one owner instead of both releasing.
        /// </summary>
        public bool IsReservedByAlly(PlayerId player, string objectiveId)
        {
            bool heldBySelf = _reservations.TryGetValue(player, out HashSet<string> own) && own.Contains(objectiveId);
            foreach (KeyValuePair<PlayerId, HashSet<string>> pair in _reservations)
            {
                if (pair.Key == player || !pair.Value.Contains(objectiveId))
                {
                    continue;
                }

                if (!heldBySelf || pair.Key.Index < player.Index)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// True when <paramref name="player"/> itself holds <paramref name="objectiveId"/> from its last publish, e.g. an
        /// <c>expansion:</c> zone it sent a force to.
        /// </summary>
        public bool IsReservedBy(PlayerId player, string objectiveId) =>
            _reservations.TryGetValue(player, out HashSet<string> own) && own.Contains(objectiveId);

        /// <param name="available">False under station pressure and while the force retreats or recovers.</param>
        /// <param name="speed">Speed of the force's slowest ship: allies count it only where it arrives in time.</param>
        public void PublishStrike(PlayerId player, ForceComposition force, PlayerId focusEnemy, Vector3 center,
            bool available, float now, float speed = float.PositiveInfinity)
        {
            if (!_strikes.TryGetValue(player, out Strike strike))
            {
                strike = new Strike();
                _strikes.Add(player, strike);
            }
            strike.Force.CopyFrom(force);
            strike.FocusEnemy = focusEnemy;
            strike.Center = center;
            strike.Available = available;
            strike.PublishedAt = now;
            strike.Speed = speed;
        }

        /// <summary>
        /// Adds every other ally's fresh, available main force aimed at the same focus enemy that reaches
        /// <paramref name="area"/> within the reach window.
        /// </summary>
        public void AddAlliedStrikeStrength(ForceComposition target, PlayerId player, PlayerId focusEnemy,
            Vector3 area, float now)
        {
            if (focusEnemy.IsNone)
            {
                return;
            }

            foreach (KeyValuePair<PlayerId, Strike> pair in _strikes)
            {
                Strike strike = pair.Value;
                if (pair.Key == player || strike.FocusEnemy != focusEnemy || !IsAvailable(strike, now) ||
                    !CanArrive(strike, area))
                {
                    continue;
                }

                target.Add(strike.Force);
            }
        }

        /// <summary>
        /// Adds every other ally's fresh, available main force whatever its focus that reaches <paramref name="area"/>
        /// within the reach window: they meet an armada together.
        /// </summary>
        public void AddAvailableAlliedStrength(ForceComposition target, PlayerId player, Vector3 area, float now)
        {
            foreach (KeyValuePair<PlayerId, Strike> pair in _strikes)
            {
                if (pair.Key != player && IsAvailable(pair.Value, now) && CanArrive(pair.Value, area))
                {
                    target.Add(pair.Value.Force);
                }
            }
        }

        /// <summary>
        /// P2 (audit C6): an ally's force helps only where it can be within the reach window
        /// (<see cref="EnemyFleetRating.REACH_WINDOW_SECONDS"/>); before, a far force counted everywhere.
        /// </summary>
        private static bool CanArrive(Strike strike, Vector3 area)
        {
            Vector3 offset = area - strike.Center;
            offset.y = 0f;
            float reach = strike.Speed * EnemyFleetRating.REACH_WINDOW_SECONDS +
                EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS;
            return offset.sqrMagnitude <= reach * reach;
        }

        /// <summary>
        /// Asks the team for help at <paramref name="station"/>: sent from the first station pressure on.
        /// <paramref name="attackers"/> are the known hostiles at the station, <paramref name="defenders"/> the team's
        /// units and armed structures already there; null counts as none.
        /// </summary>
        public void RequestDefense(PlayerId owner, Vector3 station, float now, ForceComposition attackers = null,
            ForceComposition defenders = null)
        {
            if (!_defenseRequests.TryGetValue(owner, out DefenseRequest request))
            {
                request = new DefenseRequest();
                _defenseRequests.Add(owner, request);
            }
            request.Station = station;
            request.RequestedAt = now;
            request.Attackers.Clear();
            request.Defenders.Clear();
            if (attackers != null)
            {
                request.Attackers.CopyFrom(attackers);
            }

            if (defenders != null)
            {
                request.Defenders.CopyFrom(defenders);
            }
        }

        public void ClearDefense(PlayerId owner) => _defenseRequests.Remove(owner);

        /// <summary>True while any ally has a fresh defense request: a team station is under pressure.</summary>
        public bool HasDefenseRequest(float now)
        {
            foreach (KeyValuePair<PlayerId, DefenseRequest> request in _defenseRequests)
            {
                if (now - request.Value.RequestedAt <= STALE_SECONDS)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// True when <paramref name="responder"/> has a fresh, available main force and a fresh request from another
        /// ally can be won by everyone who answers: the defenders at the station plus every available allied main
        /// force reach <paramref name="minimumAdvantage"/> over the attackers. Every such main force answers, so two
        /// weak fleets go together instead of one staying away. The request <paramref name="answering"/> already
        /// answers stays its assignment while it is fresh, won or not: 2026-11-29 F3 an answer dropped 20 s before the
        /// allied station fell.
        /// </summary>
        public bool TryGetDefenseAssignment(PlayerId responder, float now, float minimumAdvantage,
            out PlayerId requester, out Vector3 station, PlayerId answering = default)
        {
            if (_strikes.TryGetValue(responder, out Strike own) && IsAvailable(own, now))
            {
                if (!answering.IsNone && answering != responder &&
                    _defenseRequests.TryGetValue(answering, out DefenseRequest current) &&
                    now - current.RequestedAt <= STALE_SECONDS)
                {
                    requester = answering;
                    station = current.Station;
                    return true;
                }
                return TrySelectMostUrgentRequest(responder, now, true, minimumAdvantage, out requester, out station);
            }
            requester = PlayerId.None;
            station = default;
            return false;
        }

        /// <summary>
        /// User 2026-12-04: an allied station is not left alone because the fight looks lost or the responder has
        /// trouble of its own. A fresh request from another ally for a responder with a fresh main force, winnable or
        /// not; the caller holds such an answer beside the station's guns and decides whether its own threat is larger
        /// (<see cref="IsDefenseThreatAtLeast"/>).
        /// </summary>
        public bool TryGetLastResortDefense(PlayerId responder, float now, out PlayerId requester, out Vector3 station)
        {
            if (_strikes.TryGetValue(responder, out Strike own) && !own.Force.IsEmpty &&
                now - own.PublishedAt <= STALE_SECONDS)
            {
                return TrySelectMostUrgentRequest(responder, now, false, 0f, out requester, out station);
            }

            requester = PlayerId.None;
            station = default;
            return false;
        }

        /// <summary>
        /// P2: the fresh request of another ally whose attackers most outmatch the defenders at its station; a tie
        /// goes to the lower player index. With <paramref name="mustWin"/> only requests the team can win count.
        /// </summary>
        private bool TrySelectMostUrgentRequest(PlayerId responder, float now, bool mustWin, float minimumAdvantage,
            out PlayerId requester, out Vector3 station)
        {
            requester = PlayerId.None;
            station = default;
            float bestUrgency = float.NegativeInfinity;
            foreach (KeyValuePair<PlayerId, DefenseRequest> request in _defenseRequests)
            {
                if (request.Key == responder || now - request.Value.RequestedAt > STALE_SECONDS ||
                    mustWin && !CanWin(request.Key, request.Value, now, minimumAdvantage))
                {
                    continue;
                }
                float urgency = GetUrgency(request.Value);
                if (!requester.IsNone &&
                    (urgency < bestUrgency || urgency == bestUrgency && request.Key.Index > requester.Index))
                {
                    continue;
                }
                requester = request.Key;
                station = request.Value.Station;
                bestUrgency = urgency;
            }
            return !requester.IsNone;
        }

        /// <summary>
        /// How far the attackers outmatch the defenders at the station. Unknown attackers are the most urgent, as in
        /// <see cref="IsDefenseThreatAtLeast"/>: the station loses durability to something nobody sees.
        /// </summary>
        private static float GetUrgency(DefenseRequest request) =>
            request.Attackers.IsEmpty ? float.PositiveInfinity : CombatMatchup.Advantage(request.Attackers, request.Defenders);

        /// <summary>
        /// True when the known attackers at <paramref name="requester"/>'s station are at least as strong as
        /// <paramref name="other"/> (what the responder faces where it stands). Unknown attackers count as the larger
        /// threat: the station is losing durability to something the responder cannot see. A missing or stale request
        /// is no threat.
        /// </summary>
        public bool IsDefenseThreatAtLeast(PlayerId requester, ForceComposition other, float now) =>
            _defenseRequests.TryGetValue(requester, out DefenseRequest request) &&
            now - request.RequestedAt <= STALE_SECONDS &&
            (other.IsEmpty || request.Attackers.IsEmpty || CombatMatchup.Advantage(request.Attackers, other) >= 1f);

        /// <summary>
        /// <paramref name="force"/> beats the known attackers at <paramref name="requester"/>'s station by at least
        /// <paramref name="ratio"/>. Unknown attackers or a missing or stale request: false.
        /// </summary>
        public bool OutmatchesDefenseThreat(PlayerId requester, ForceComposition force, float ratio, float now) =>
            _defenseRequests.TryGetValue(requester, out DefenseRequest request) &&
            now - request.RequestedAt <= STALE_SECONDS && !request.Attackers.IsEmpty && !force.IsEmpty &&
            CombatMatchup.Advantage(force, request.Attackers) >= ratio;

        /// <summary>
        /// W47 AllyCombined: <paramref name="requester"/> wants to take <paramref name="zoneId"/> only together with an
        /// ally. Its ships wait near the zone; an answering ally gathers at <paramref name="staging"/> and, once
        /// <paramref name="committed"/>, attacks the zone center. Repeating the request for the same zone keeps its first
        /// time, so it lapses <see cref="ZONE_STRIKE_SECONDS"/> after it was first made.
        /// </summary>
        /// <param name="needed">The zone's known defenders: what the combined force must beat.</param>
        public void RequestZoneStrike(PlayerId requester, string zoneId, Vector3 center, Vector3 staging,
            ForceComposition needed, bool committed, float now)
        {
            if (!_zoneStrikes.TryGetValue(requester, out ZoneStrike strike))
            {
                strike = new ZoneStrike();
                _zoneStrikes.Add(requester, strike);
            }
            if (strike.ZoneId != zoneId)
            {
                strike.ZoneId = zoneId;
                strike.RequestedAt = now;
            }
            strike.Center = center;
            strike.Staging = staging;
            strike.Committed = committed;
            strike.Needed.CopyFrom(needed);
        }

        /// <summary>The zone is owned, abandoned or no longer planned with an ally: its request ends.</summary>
        public void ClearZoneStrike(PlayerId requester) => _zoneStrikes.Remove(requester);

        /// <summary>
        /// The live zone strike <paramref name="responder"/> answers: the one it already answers, else the oldest live
        /// request of another player. Only a responder whose main force is fresh and available (no own station
        /// pressure) answers, and only one request at a time. <paramref name="point"/> is the staging point until the
        /// requester commits, then the zone center.
        /// </summary>
        public bool TryGetZoneStrikeAssignment(PlayerId responder, float now, out PlayerId requester,
            out Vector3 point)
        {
            requester = PlayerId.None;
            point = default;
            if (!_strikes.TryGetValue(responder, out Strike own) || !IsAvailable(own, now))
            {
                _zoneStrikeAnswers.Remove(responder);
                return false;
            }
            if (_zoneStrikeAnswers.TryGetValue(responder, out PlayerId answered) &&
                (!_zoneStrikes.TryGetValue(answered, out ZoneStrike held) || !IsLive(held, now)))
            {
                _zoneStrikeAnswers.Remove(responder);
            }

            if (!_zoneStrikeAnswers.TryGetValue(responder, out requester))
            {
                float oldest = float.PositiveInfinity;
                foreach (KeyValuePair<PlayerId, ZoneStrike> pair in _zoneStrikes)
                {
                    if (pair.Key == responder || !IsLive(pair.Value, now) || pair.Value.RequestedAt >= oldest)
                    {
                        continue;
                    }

                    requester = pair.Key;
                    oldest = pair.Value.RequestedAt;
                }
                if (requester.IsNone)
                {
                    return false;
                }

                _zoneStrikeAnswers[responder] = requester;
            }
            ZoneStrike strike = _zoneStrikes[requester];
            point = strike.Committed ? strike.Center : strike.Staging;
            return true;
        }

        /// <summary>The responder has a higher-priority task: it stops answering its zone strike.</summary>
        public void ReleaseZoneStrike(PlayerId responder) => _zoneStrikeAnswers.Remove(responder);

        /// <summary>
        /// G5: <paramref name="player"/> assaults the hostile station <paramref name="stationId"/> from
        /// <paramref name="approach"/>. The first fresh AI is the lead; a later one flanks from the opposite side. A
        /// human siege (<paramref name="humanSiegeFrom"/>) is the lead: every AI flanks it while any fresh member reported
        /// the siege within <see cref="STALE_SECONDS"/>. <paramref name="bearing"/> is
        /// the unit direction from the station toward the lead; the role is <see cref="TeamAssaultRole.None"/> while
        /// the AI assaults alone.
        /// </summary>
        public TeamAssaultRole JoinAssault(PlayerId player, long stationId, Vector3 station, Vector3 approach,
            Vector3? humanSiegeFrom, float now, out Vector3 bearing)
        {
            ForgetLapsedAssaults(now);
            if (!_assaults.TryGetValue(stationId, out TeamAssault assault))
            {
                assault = new TeamAssault { StartedAt = now, StageStart = STAGE_START_NEW };
                _assaults.Add(stationId, assault);
            }
            assault.LastJoinedAt = now;
            PruneMembers(assault, now);
            // P2: the human siege is a team fact. A member keeps its last siege report, so an ally that does not see
            // the siege no longer flips the lead, final leg and staging clock every cycle.
            float siegeReportedAt = humanSiegeFrom.HasValue ? now :
                assault.Members.TryGetValue(player, out AssaultMember previous) ? previous.SiegeReportedAt :
                float.NegativeInfinity;
            assault.Members[player] = new AssaultMember
            {
                PublishedAt = now, Staged = IsStaged(assault, player), SiegeReportedAt = siegeReportedAt
            };
            if (humanSiegeFrom.HasValue)
            {
                assault.Lead = PlayerId.None;
                assault.HumanLead = true;
                assault.Bearing = Planar(humanSiegeFrom.Value - station, approach - station);
            }
            else if (!HasFreshSiegeReport(assault, now))
            {
                if (assault.HumanLead || assault.Lead.IsNone || !assault.Members.ContainsKey(assault.Lead))
                {
                    // G2: an AI lead that left is replaced and keeps the running clock; only a lapsed human lead
                    // restarts it (its bearing is gone).
                    if (assault.HumanLead)
                    {
                        assault.FinalLegStarted = false;
                        assault.StartedAt = now;
                        assault.StageStart = STAGE_START_LEAD;
                    }
                    else if (!assault.Lead.IsNone)
                    {
                        assault.StageStart = STAGE_START_KEPT;
                    }

                    assault.HumanLead = false;
                    assault.Lead = player;
                }
                if (assault.Lead == player)
                {
                    assault.Bearing = Planar(approach - station, Vector3.forward);
                }
            }
            bearing = assault.Bearing;
            // L6 (2026-11-30 battle): the staging clock starts when the assault becomes a team assault, not when the
            // first AI attacked alone (its old start had already used up the timeout, so nobody staged). G2: an
            // assault coordinated within ASSAULT_REJOIN_SECONDS keeps its clock and final leg when a member returns.
            bool coordinated = assault.HumanLead || assault.Members.Count >= 2;
            if (coordinated && !assault.Coordinated)
            {
                if (now - assault.CoordinatedAt <= ASSAULT_REJOIN_SECONDS)
                {
                    assault.StageStart = STAGE_START_KEPT;
                }
                else
                {
                    assault.StartedAt = now;
                    assault.FinalLegStarted = false;
                    assault.StageStart = STAGE_START_COORDINATED;
                }
            }
            assault.Coordinated = coordinated;
            if (coordinated)
            {
                assault.CoordinatedAt = now;
            }

            if (assault.HumanLead)
            {
                return TeamAssaultRole.Flank;
            }

            if (!coordinated)
            {
                return TeamAssaultRole.None;
            }

            return assault.Lead == player ? TeamAssaultRole.Lead : TeamAssaultRole.Flank;
        }

        /// <summary>A fresh member reported the human siege within <see cref="STALE_SECONDS"/>.</summary>
        private static bool HasFreshSiegeReport(TeamAssault assault, float now)
        {
            foreach (KeyValuePair<PlayerId, AssaultMember> member in assault.Members)
            {
                if (now - member.Value.SiegeReportedAt <= STALE_SECONDS)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>The AI reached (or left) its staging point for the assault on <paramref name="stationId"/>.</summary>
        public void ReportStaged(PlayerId player, long stationId, bool staged)
        {
            if (!_assaults.TryGetValue(stationId, out TeamAssault assault) ||
                !assault.Members.TryGetValue(player, out AssaultMember member))
            {
                return;
            }

            member.Staged = staged;
            assault.Members[player] = member;
        }

        /// <summary>
        /// G5: the final leg starts together: once every fresh AI of the assault is staged, a human lead is already in
        /// the fight (<paramref name="humanLeadInFight"/>: fire on the station or a fight with its defenders, not orders
        /// alone), or <see cref="ASSAULT_STAGE_TIMEOUT_SECONDS"/> passed. It stays started for the assault's life, short
        /// leaves within <see cref="ASSAULT_REJOIN_SECONDS"/> included (G2).
        /// Battle 20261210_113402: 117 of 148 AssaultBase samples held at the staging point while the human already
        /// fought at the station.
        /// </summary>
        public bool CanStartFinalLeg(long stationId, float now, bool humanLeadInFight)
        {
            if (!_assaults.TryGetValue(stationId, out TeamAssault assault))
            {
                return true;
            }

            if (assault.FinalLegStarted)
            {
                return true;
            }

            bool allStaged = true;
            foreach (KeyValuePair<PlayerId, AssaultMember> member in assault.Members)
            {
                if (now - member.Value.PublishedAt <= STALE_SECONDS)
                {
                    allStaged &= member.Value.Staged;
                }
            }

            assault.FinalLegStarted = allStaged || assault.HumanLead && humanLeadInFight ||
                now - assault.StartedAt >= ASSAULT_STAGE_TIMEOUT_SECONDS;
            return assault.FinalLegStarted;
        }


        /// <summary>
        /// G2 telemetry: why the staging clock of the assault on <paramref name="stationId"/> last started
        /// (<see cref="STAGE_START_NEW"/>, <see cref="STAGE_START_COORDINATED"/>, <see cref="STAGE_START_LEAD"/>) or that
        /// a rejoin kept it (<see cref="STAGE_START_KEPT"/>); <paramref name="age"/> is the clock's age. Called after
        /// <see cref="JoinAssault"/> for that station.
        /// </summary>
        public string GetStageStart(long stationId, float now, out float age)
        {
            TeamAssault assault = _assaults[stationId];
            age = now - assault.StartedAt;
            return assault.StageStart;
        }

        /// <summary>
        /// The AI no longer assaults a station: it leaves every team assault. G2: the assault itself stays for
        /// <see cref="ASSAULT_REJOIN_SECONDS"/> after its last join, so a short leave restarts nothing.
        /// </summary>
        public void LeaveAssault(PlayerId player)
        {
            foreach (KeyValuePair<long, TeamAssault> pair in _assaults)
            {
                pair.Value.Members.Remove(player);
            }
        }

        /// <summary>
        /// G2: an assault nobody joined within <see cref="ASSAULT_REJOIN_SECONDS"/> is forgotten; the next join starts a
        /// new one with a new staging wait.
        /// </summary>
        private void ForgetLapsedAssaults(float now)
        {
            _staleAssaults.Clear();
            foreach (KeyValuePair<long, TeamAssault> pair in _assaults)
            {
                if (now - pair.Value.LastJoinedAt > ASSAULT_REJOIN_SECONDS)
                {
                    _staleAssaults.Add(pair.Key);
                }
            }
            foreach (long id in _staleAssaults)
            {
                _assaults.Remove(id);
            }
        }

        private static bool IsStaged(TeamAssault assault, PlayerId player) =>
            assault.Members.TryGetValue(player, out AssaultMember member) && member.Staged;

        private readonly List<PlayerId> _staleMembers = new List<PlayerId>();

        private void PruneMembers(TeamAssault assault, float now)
        {
            _staleMembers.Clear();
            foreach (KeyValuePair<PlayerId, AssaultMember> member in assault.Members)
            {
                if (now - member.Value.PublishedAt > STALE_SECONDS)
                {
                    _staleMembers.Add(member.Key);
                }
            }

            foreach (PlayerId player in _staleMembers)
            {
                assault.Members.Remove(player);
            }
        }

        private static Vector3 Planar(Vector3 direction, Vector3 fallback)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude > 1e-4f)
            {
                return direction.normalized;
            }

            fallback.y = 0f;
            return fallback.sqrMagnitude > 1e-4f ? fallback.normalized : Vector3.forward;
        }

        public void RemovePlayer(PlayerId player)
        {
            LeaveAssault(player);
            _reservations.Remove(player);
            _strikes.Remove(player);
            _defenseRequests.Remove(player);
            _zoneStrikes.Remove(player);
            _zoneStrikeAnswers.Remove(player);
        }

        private static bool IsLive(ZoneStrike strike, float now) => now - strike.RequestedAt <= ZONE_STRIKE_SECONDS;

        private bool CanWin(PlayerId requester, DefenseRequest request, float now, float minimumAdvantage)
        {
            if (request.Attackers.IsEmpty)
            {
                return true;
            }

            _combined.CopyFrom(request.Defenders);
            foreach (KeyValuePair<PlayerId, Strike> pair in _strikes)
            {
                if (pair.Key != requester && IsAvailable(pair.Value, now) && CanArrive(pair.Value, request.Station))
                {
                    _combined.Add(pair.Value.Force);
                }
            }

            return CombatMatchup.Advantage(_combined, request.Attackers) >= minimumAdvantage;
        }

        private static bool IsAvailable(Strike strike, float now) =>
            strike.Available && !strike.Force.IsEmpty && now - strike.PublishedAt <= STALE_SECONDS;

        private HashSet<string> GetReservations(PlayerId player)
        {
            if (!_reservations.TryGetValue(player, out HashSet<string> reserved))
            {
                reserved = new HashSet<string>();
                _reservations.Add(player, reserved);
            }
            return reserved;
        }

        private sealed class Strike
        {
            public readonly ForceComposition Force = new ForceComposition();
            public PlayerId FocusEnemy;
            public Vector3 Center;
            public bool Available;
            public float PublishedAt;
            public float Speed = float.PositiveInfinity;
        }

        private sealed class TeamAssault
        {
            public readonly Dictionary<PlayerId, AssaultMember> Members = new Dictionary<PlayerId, AssaultMember>();
            public PlayerId Lead;
            public bool HumanLead;
            public Vector3 Bearing = Vector3.forward;
            public float StartedAt;
            /// <summary>Why <see cref="StartedAt"/> was last set, or that a rejoin kept it (STAGE_START_*).</summary>
            public string StageStart;
            public bool FinalLegStarted;
            public bool Coordinated;
            /// <summary>Last join at which the assault was coordinated; negative infinity when never.</summary>
            public float CoordinatedAt = float.NegativeInfinity;
            /// <summary>Last join by any member (G2 rejoin window).</summary>
            public float LastJoinedAt;
        }

        private struct AssaultMember
        {
            public float PublishedAt;
            public bool Staged;
            /// <summary>Last time this member reported a human siege; negative infinity when never.</summary>
            public float SiegeReportedAt;
        }

        private sealed class ZoneStrike
        {
            public readonly ForceComposition Needed = new ForceComposition();
            public string ZoneId;
            public Vector3 Center;
            public Vector3 Staging;
            public bool Committed;
            public float RequestedAt;
        }

        private sealed class DefenseRequest
        {
            public readonly ForceComposition Attackers = new ForceComposition();
            public readonly ForceComposition Defenders = new ForceComposition();
            public Vector3 Station;
            public float RequestedAt;
        }
    }
}
