using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using System;
using System.Collections.Generic;
using UnityEngine;
using GameEntity = EmpireAtWar.Battle.Entities.IEntity;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Capture objective selection for one context builder: candidates, zone verdicts, ranking, the kept objective
    /// with its stall and unsafe-grace state, the assembly area and the staging and gather points.
    /// </summary>
    internal sealed class EnemyCapturePlanner
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private const float CAPTURE_BLOCKED_REPORT_INTERVAL = 15f;
#endif
        private const float CAPTURE_STALL_SECONDS = 20f;
        /// <summary>A hostile-strength dip must last this long before the current capture objective is dropped.</summary>
        private const float UNSAFE_GRACE_SECONDS = 3f;
        private const float LOCAL_ENGAGEMENT_RADIUS = EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS;
        /// <summary>The home gathering point is tried at 1..3 steps of this distance ahead of the station.</summary>
        private const float HOME_GATHER_STEP = 500f;
        private const int HOME_GATHER_STEPS = 3;
        // Travel-distance units, on the SATELLITE_PAD_PRIORITY scale.
        private const float ALLY_BASE_MINE_PENALTY = 600f;
        /// <summary>
        /// Inside a hostile zone the relay is taken before its pads: about one zone hop of travel.
        /// </summary>
        private const float HOSTILE_RELAY_FIRST_BONUS = 1000f;
        /// <summary>A mine's capture value in equivalent travel distance; a hostile mine counts twice.</summary>
        private const float MINE_CAPTURE_VALUE = 300f;
        /// <summary>Zone-choice bonus (travel-distance units) of a site a hostile player holds.</summary>
        private const float HOSTILE_ZONE_BONUS = 2000f;
        /// <summary>Hostile satellites come before the relay: order inside a hostile zone is satellites → relay → pads.</summary>
        private const float HOSTILE_SATELLITE_FIRST_BONUS = 2000f;
        /// <summary>A hostile repair satellite that heals other hostile structures falls before them.</summary>
        private const float HOSTILE_REPAIRER_FIRST_BONUS = 3000f;
        private static readonly Comparison<RankedCapture> RANK_CAPTURES = CompareRankedCaptures;

        private readonly PlayerSlot _owner;
        private readonly IPlayerRoster _playerRoster;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly IReinforcementZoneSource _zones;
        private readonly TeamAiPicture _teamPicture;
        private readonly IReadOnlyList<IEnemyCaptureObjectiveSource> _captureSources;
        private readonly AllyAiMarkerSource _alliedMarkers;
        private readonly HostileIntelModel _intel;
        private readonly IVisionService _vision;
        private readonly IEntityLocator _entityLocator;
        private readonly EnemyZoneObjectiveCollector _zoneObjectives;
        private readonly EnemyGroupForces _group;
        private readonly EnemyRouteSafety _routeSafety;
        private readonly EnemyTargetFinder _targets;
        private readonly EnemyZoneEvaluator _zoneEvaluator = new EnemyZoneEvaluator();
        private readonly List<EnemyZoneAssessment> _zoneAssessments = new List<EnemyZoneAssessment>();
        private readonly List<EnemyCaptureObjective> _zoneCandidates = new List<EnemyCaptureObjective>();
        private readonly List<float> _zonePriorities = new List<float>();
        private readonly Dictionary<string, EnemyZoneVerdict> _reportedVerdicts = new Dictionary<string, EnemyZoneVerdict>();
        private readonly List<EnemyCaptureObjective> _captureCandidates = new List<EnemyCaptureObjective>();
        private readonly List<RankedCapture> _rankedCaptures = new List<RankedCapture>();
        private readonly EnemyTargetCommitment _captureCommitment = new EnemyTargetCommitment();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private readonly Dictionary<string, int> _captureFilterCounts = new Dictionary<string, int>();
        private float _nextCaptureBlockedReport;
#endif
        private ISet<string> _reservedCaptureObjectives;
        // Area the group gathers for when no zone is a Go; -1 when it has a capture objective or nothing to take.
        private int _assembleArea = -1;
        private int _selectedArea = -1;
        private bool _behindOnZones;
        private EnemyCaptureObjective _captureObjective;
        private float _captureDistance;
        private float _captureProgress;
        private float _captureStallSeconds;
        private float _captureUnsafeSince = -1f;
        private float _captureEvaluatedAt;
        private bool _captureIsExecuting;
        private string _rejectedCaptureId;
        private float _captureRetryAt;

        public EnemyCapturePlanner(PlayerSlot owner, IPlayerRoster playerRoster, AiWorldSnapshot worldSnapshot,
            IReinforcementZoneSource zones, TeamAiPicture teamPicture,
            IReadOnlyList<IEnemyCaptureObjectiveSource> captureSources, AllyAiMarkerSource alliedMarkers,
            HostileIntelModel intel, IVisionService vision, IEntityLocator entityLocator,
            EnemyZoneObjectiveCollector zoneObjectives, EnemyGroupForces group, EnemyRouteSafety routeSafety,
            EnemyTargetFinder targets)
        {
            _owner = owner;
            _playerRoster = playerRoster;
            _worldSnapshot = worldSnapshot;
            _zones = zones;
            _teamPicture = teamPicture;
            _captureSources = captureSources;
            _alliedMarkers = alliedMarkers;
            _intel = intel;
            _vision = vision;
            _entityLocator = entityLocator;
            _zoneObjectives = zoneObjectives;
            _group = group;
            _routeSafety = routeSafety;
            _targets = targets;
        }

        internal bool CaptureReservedByOtherGroup { get; private set; }

        /// <summary>Objectives other groups of this player hold; null for none.</summary>
        internal ISet<string> ReservedCaptureObjectives
        {
            get => _reservedCaptureObjectives;
            set => _reservedCaptureObjectives = value;
        }

        internal bool BehindOnZones
        {
            get => _behindOnZones;
            set => _behindOnZones = value;
        }

        internal int AssembleArea => _assembleArea;

        /// <summary>The candidates of the last <see cref="CollectCaptureObjectives"/>.</summary>
        internal IReadOnlyList<EnemyCaptureObjective> CaptureCandidates => _captureCandidates;

        internal string RejectedCaptureId
        {
            get => _rejectedCaptureId;
            set => _rejectedCaptureId = value;
        }

        internal float CaptureRetryAt
        {
            get => _captureRetryAt;
            set => _captureRetryAt = value;
        }

        internal void CollectCaptureObjectives()
        {
            _captureCandidates.Clear();
            IReadOnlyList<EnemyCaptureObjective> cachedZones = _teamPicture.BaseCaptureObjectives;
            for (int i = 0; i < cachedZones.Count; i++)
            {
                _captureCandidates.Add(cachedZones[i]);
            }
            foreach (IEnemyCaptureObjectiveSource source in _captureSources)
            {
                if (!(source is AllyAiMarkerSource))
                {
                    source.AddStrategicObjectives(_captureCandidates, _intel);
                }
            }

            if (_alliedMarkers != null)
            {
                _alliedMarkers.AddStrategicObjectives(_captureCandidates, _intel);
            }
        }

        internal EnemyCaptureObjective SelectCaptureObjective(Vector3 origin, float now, bool unbuiltMinesOnly)
        {
            _teamPicture.EnsureRefreshed(now);
            CaptureReservedByOtherGroup = false;
            _assembleArea = -1;
            _selectedArea = -1;
            if (_group.IsReserve)
            {
                // The allocator sends forces from the reserve; the reserve itself only gathers.
                _captureObjective = null;
                _captureIsExecuting = false;
                _group.CaptureReason = "Reserve: zones are assigned by the allocator.";
                return null;
            }
            _group.CaptureReason = "Ranking zone objectives.";
            CollectCaptureObjectives();

            EnemyCaptureObjective best = null;
            EnemyCaptureObjective retained = null;
            float bestScore = float.NegativeInfinity;
            float retainedScore = 0f;
            string invalidReason = "ownedOrRemoved";
            _rankedCaptures.Clear();
            _zoneCandidates.Clear();
            _zonePriorities.Clear();
            for (int i = 0; i < _captureCandidates.Count; i++)
            {
                EnemyCaptureObjective candidate = _captureCandidates[i];
                if (unbuiltMinesOnly && (!candidate.IsMine || candidate.BlockingFacilityId.HasValue))
                {
                    continue;
                }

                if (_targets.IsNearHostileBase(candidate.Position) && !candidate.IsThreatened)
                {
                    CountCaptureFilter("nearHostileBase");
                    continue;
                }
                if (IsBesideAlliedAiBase(candidate))
                {
                    CountCaptureFilter("allyHome");
                    continue;
                }
                bool isCurrent = IsCurrentCapture(candidate);
                if (IsCaptureReserved(candidate.Id))
                {
                    CaptureReservedByOtherGroup = true;
                    if (isCurrent)
                    {
                        invalidReason = "reserved";
                    }

                    CountCaptureFilter("reservedByOtherGroup");
                    continue;
                }
                if (candidate.Id == _rejectedCaptureId && now < _captureRetryAt)
                {
                    if (isCurrent)
                    {
                        invalidReason = "stalled";
                    }

                    CountCaptureFilter("stalledRetry");
                    continue;
                }
                float priority = -GetCaptureScore(origin, candidate);
                bool hostileRelay = candidate.Kind == EnemyCaptureObjectiveType.ReinforcementZone &&
                    !candidate.Owner.IsNone && _playerRoster.IsHostile(_owner.Id, candidate.Owner);
                bool hostileSatellite = candidate.BlockingFacilityId.HasValue && !candidate.IsMine;
                bool hostileRepairer = hostileSatellite && IsRepairerCoveringHostileStructure(candidate.BlockingFacilityId.Value);
                _rankedCaptures.Add(new RankedCapture(candidate,
                    hostileRepairer ? priority + HOSTILE_REPAIRER_FIRST_BONUS :
                    hostileSatellite ? priority + HOSTILE_SATELLITE_FIRST_BONUS :
                    hostileRelay ? priority + HOSTILE_RELAY_FIRST_BONUS : priority, i));
                _zoneCandidates.Add(candidate);
                // Battle 20261207_152659: the human's outer zone, guarded only by 5 satellites, rated Go at 5–6× but
                // lost every time to nearer zones (travel 150–220 s against 100 s). Hostile income is a target: an
                // enemy-held site gets HOSTILE_ZONE_BONUS in the zone choice; the evaluator still decides if it is won.
                // Battle 20261207_171735: the bonus also sent 5–8 ships at a hostile AI's home relay (11 platforms) again
                // and again. Sites in a hostile home relay zone keep their plain priority.
                bool hostileSite = !candidate.Owner.IsNone && _playerRoster.IsHostile(_owner.Id, candidate.Owner) &&
                                   !IsInHostileHome(candidate.Position);
                _zonePriorities.Add(hostileSite ? priority + HOSTILE_ZONE_BONUS : priority);
            }
            float commit = EnemyZoneEvaluator.COMMIT_ADVANTAGE;
            _zoneObjectives.Collect(_zoneCandidates, _zonePriorities, origin, GetGroupSpeed(), _targets.IsNearHostileBaseCheck);
            bool strongEconomy = HasStrongEconomy();
            _selectedArea = _zoneEvaluator.Select(_zoneObjectives.Objectives, _group.AssessedForce, commit, _behindOnZones,
                _zoneAssessments, strongEconomy);
            // A group the allocator sent takes sites only in its own zone.
            if (_group.AssignedZoneId != null)
            {
                _selectedArea = FindZoneArea(_group.AssignedZoneId);
            }

            RecordZoneEvaluations();
            int selectedTier = _selectedArea < 0 ? -1 : EnemyZoneRules.GetTier(
                _zoneObjectives.Objectives[_selectedArea], _zoneAssessments[_selectedArea].Verdict, _behindOnZones,
                strongEconomy);
            _rankedCaptures.Sort(RANK_CAPTURES);
            foreach (RankedCapture ranked in _rankedCaptures)
            {
                EnemyCaptureObjective candidate = ranked.Candidate;
                bool isCurrent = IsCurrentCapture(candidate);
                if (best != null && !isCurrent)
                {
                    continue;
                }

                int area = _zoneObjectives.GetArea(candidate);
                if (_group.AssignedZoneId != null && area != _selectedArea)
                {
                    CountCaptureFilter("otherZone");
                    continue;
                }
                EnemyZoneAssessment zone = _zoneAssessments[area];
                bool center = IsCenterObjective(candidate.Position);
                // A site is taken only in a Go zone of the chosen tier (the chosen zone first by rank, the next when
                // its sites are unreachable), as a threatened own site or as the kept objective. The kept objective
                // survives a short dip and a margin below the commit line.
                // A group the allocator sent commits to its zone; its own local fight decides when it withdraws.
                bool viable = _group.AssignedZoneId != null || zone.Verdict == EnemyZoneVerdict.Go && (candidate.IsThreatened || isCurrent ||
                              EnemyZoneRules.GetTier(_zoneObjectives.Objectives[area], zone.Verdict,
                                  _behindOnZones) == selectedTier) ||
                              isCurrent && zone.Verdict == EnemyZoneVerdict.Assemble &&
                              zone.Advantage >= commit * EnemyZoneEvaluator.RETAIN_SCALE;
                if (!viable && isCurrent && zone.Verdict == EnemyZoneVerdict.Assemble)
                {
                    if (_captureUnsafeSince < 0f)
                    {
                        _captureUnsafeSince = now;
                    }

                    if (now - _captureUnsafeSince < UNSAFE_GRACE_SECONDS)
                    {
                        viable = true;
                        _group.AppendCaptureReason(FormattableString.Invariant(
                            $"Kept {candidate.Id} through unsafe grace: zone advantage {zone.Advantage:F2}."));
                    }
                    else
                    {
                        invalidReason = center ? "blockedApproach" : "unsafe";
                    }
                }
                else if (viable && isCurrent)
                {
                    _captureUnsafeSince = -1f;
                }

                if (!viable)
                {
                    CountCaptureFilter(zone.Verdict == EnemyZoneVerdict.Go ? "otherZone" : "zone" + zone.Verdict);
                    continue;
                }
                if (!_routeSafety.IsDestinationReachable(origin, candidate.Position, candidate.Radius))
                {
                    if (isCurrent)
                    {
                        invalidReason = "unreachable";
                    }

                    _group.AppendCaptureReason($"Rejected {candidate.Id}: {_routeSafety.ObjectiveSafetyReason}");
                    CountCaptureFilter(GetSafetyReasonKey(_routeSafety.ObjectiveSafetyReason));
                    continue;
                }
                if (isCurrent)
                {
                    float distance = CaptureDistance(candidate);
                    if (_captureIsExecuting)
                    {
                        _captureStallSeconds += Mathf.Max(0f, now - _captureEvaluatedAt);
                    }

                    if (distance + 1f < _captureDistance || Mathf.Abs(candidate.Progress - _captureProgress) > 0.001f)
                    {
                        _captureDistance = distance;
                        _captureProgress = candidate.Progress;
                        _captureStallSeconds = 0f;
                    }
                    if (_captureStallSeconds >= CAPTURE_STALL_SECONDS)
                    {
                        _rejectedCaptureId = candidate.Id;
                        _captureRetryAt = now + CAPTURE_STALL_SECONDS;
                        invalidReason = "stalled";
                        continue;
                    }
                }
                float score = ranked.Score;
                if (best == null)
                {
                    best = candidate;
                    bestScore = score;
                }
                if (isCurrent) { retained = candidate; retainedScore = score; }
            }
            bool defensePreemptsCapture = best != null && best.IsThreatened &&
                retained != null && !retained.IsThreatened;
            if (defensePreemptsCapture)
            {
                invalidReason = "threatenedSite";
            }

            if (retained != null && !defensePreemptsCapture && IsCenterObjective(retained.Position))
            {
                best = retained;
                bestScore = retainedScore;
            }
            string selected = _captureCommitment.Select(best == null ? null : best.Id, bestScore,
                _captureObjective == null ? null : _captureObjective.Id, retainedScore,
                retained != null && !defensePreemptsCapture, now, invalidReason);
            EnemyCaptureObjective next = retained != null && retained.Id == selected ? retained : best;
            if (_captureCommitment.Changed)
            {
                RecordStabilityEvent("objectiveSwitch", FormattableString.Invariant(
                    $"domain=capture; fromId={_captureCommitment.LastFromId ?? "none"}; toId={selected ?? "none"}; fromScore={retainedScore:F3}; toScore={_captureCommitment.LastToScore:F3}; margin={EnemyTargetCommitment.SWITCH_MARGIN:F2}; heldSeconds={_captureCommitment.LastHeldSeconds:F1}; cause={_captureCommitment.LastCause}"));
                _captureStallSeconds = 0f;
                _captureUnsafeSince = -1f;
                _captureIsExecuting = false;
                _captureDistance = next == null ? 0f : CaptureDistance(next);
                _captureProgress = next == null ? 0f : next.Progress;
            }
            _captureEvaluatedAt = now;
            _captureObjective = next;
            CaptureReservedByOtherGroup &= next == null;
            if (next == null && _selectedArea >= 0 &&
                _zoneAssessments[_selectedArea].Verdict == EnemyZoneVerdict.Assemble)
            {
                // Too weak for every zone: gather for the cheapest one instead of standing idle.
                _assembleArea = _selectedArea;
            }
            _group.CaptureReason += next != null ? $" Selected {next.Id}." : _assembleArea >= 0
                ? FormattableString.Invariant(
                    $" Assemble for {_zoneObjectives.Objectives[_assembleArea].Id}: needs {_zoneAssessments[_assembleArea].RequiredScale:F2}x this force.")
                : " NoViableObjective: no zone to take.";
            RecordCaptureBlocked(next == null && _assembleArea < 0, now);
            return next;
        }

        internal void ReportCaptureExecution(EnemyCaptureObjective objective, float now)
        {
            _captureIsExecuting = objective != null && _captureObjective != null &&
                objective.Id == _captureObjective.Id && objective.Kind == _captureObjective.Kind &&
                objective.Owner == _captureObjective.Owner;
            _captureEvaluatedAt = now;
        }

        internal int FindZoneArea(string zoneId)
        {
            IReadOnlyList<EnemyZoneObjective> zones = _zoneObjectives.Objectives;
            for (int i = 0; i < zones.Count; i++)
            {
                if (zones[i].Id == zoneId)
                {
                    return i;
                }
            }

            return -1;
        }

        internal bool IsCaptureReserved(string objectiveId) =>
            _reservedCaptureObjectives != null && _reservedCaptureObjectives.Contains(objectiveId) ||
            _teamPicture.Cooperation.IsReservedByAlly(_owner.Id, objectiveId);

        internal float GetCaptureScore(Vector3 origin, EnemyCaptureObjective candidate)
        {
            // Value is measured in equivalent travel distance. Relays open deployment lanes; mines fund production.
            // User 2026-12-07: a hostile mine counts twice - taking it adds own income and cuts the enemy's.
            float value = candidate.Kind == EnemyCaptureObjectiveType.ReinforcementZone
                ? Mathf.Max(0f, 400f - EnemyZoneGeometry.PlanarDistance(_group.StrategicCenter, candidate.Position) * 0.25f)
                : candidate.IsMine
                    ? !candidate.Owner.IsNone && _playerRoster.IsHostile(_owner.Id, candidate.Owner)
                        ? 2f * MINE_CAPTURE_VALUE : MINE_CAPTURE_VALUE
                    : 0f;
            if (IsLowPriorityAllyMine(candidate))
            {
                value -= ALLY_BASE_MINE_PENALTY;
            }

            return GetTravelCost(origin, candidate.Position) - value - candidate.PriorityBonus;
        }

        /// <summary>
        /// L4: a site beside an allied AI's station is that AI's to take. In the 21:20 log one AI's only opening ship
        /// crossed the map to its ally's home mine while its own home mine waited until 131 s.
        /// </summary>
        internal bool IsBesideAlliedAiBase(EnemyCaptureObjective candidate)
        {
            if (candidate.Kind != EnemyCaptureObjectiveType.Facility)
            {
                return false;
            }

            foreach (AiWorldSnapshot.Entry station in _worldSnapshot.Bases)
            {
                if (station.Owner != _owner.Id && _playerRoster.IsAllied(_owner.Id, station.Owner) &&
                    _playerRoster.Get(station.Owner).IsAi &&
                    EnemyZoneGeometry.PlanarDistance(station.Position, candidate.Position) <= EnemySquadronCommander.ALLIED_BASE_SITE_RADIUS)
                {
                    return true;
                }
            }

            return false;
        }


        /// <summary>Inside a hostile player's home relay zone (not the center, not capturable).</summary>
        private bool IsInHostileHome(Vector3 position)
        {
            foreach (ReinforcementZone zone in _zones.Zones)
            {
                if (!zone.IsMain && !zone.IsCapturable && !zone.Owner.IsNone &&
                    _playerRoster.IsHostile(_owner.Id, zone.Owner) && EnemyZoneGeometry.IsInZone(zone, position))
                {
                    return true;
                }
            }

            return false;
        }

        internal bool HoldsOuterZone()
        {
            foreach (ReinforcementZone zone in _zones.Zones)
            {
                if (zone.IsCapturable && !zone.IsMain && !zone.IsContested && !zone.Owner.IsNone &&
                    _playerRoster.IsAllied(_owner.Id, zone.Owner))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Economy stands: an outer zone held and at least one own mine running.</summary>
        internal bool HasStrongEconomy()
        {
            if (!HoldsOuterZone())
            {
                return false;
            }

            IReadOnlyList<AiWorldSnapshot.Entry> structures = _worldSnapshot.RaidStructures;
            for (int i = 0; i < structures.Count; i++)
            {
                if (structures[i].IsMiningFacility && structures[i].Owner == _owner.Id &&
                    !structures[i].Entity.Status.IsDestroyed)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The nearest safe team-held zone to the area, otherwise a point ahead of home toward it. Never the
        /// station itself: a fleet parked on the station blocks its own deployment.
        /// </summary>
        internal Vector3 GetStagingPoint(int area, Vector3 home)
        {
            Vector3 staging = _zoneObjectives.GetStagingPoint(area, home);
            return staging == home ? GetHomeGatherPoint(home, _zoneObjectives.GetCenter(area)) : staging;
        }

        internal Vector3 GetHomeGatherPoint(Vector3 home, Vector3 target)
        {
            Vector3 direction = target - home;
            direction.y = 0f;
            if (direction.sqrMagnitude < 1f)
            {
                return home;
            }

            direction.Normalize();
            Vector3 point = home;
            for (int step = 1; step <= HOME_GATHER_STEPS; step++)
            {
                point = home + direction * (HOME_GATHER_STEP * step);
                if (!IsInOwnDeploymentZone(point))
                {
                    return point;
                }
            }
            return point;
        }

        private bool IsInOwnDeploymentZone(Vector3 point)
        {
            foreach (ReinforcementZone zone in _zones.Zones)
            {
                if (!zone.IsCapturable && zone.Owner == _owner.Id && EnemyZoneGeometry.IsInZone(zone, point))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The facility is a working hostile repairer with another hostile armed structure inside its radius.</summary>
        private bool IsRepairerCoveringHostileStructure(long facilityId)
        {
            if (!_entityLocator.TryGetEntity(facilityId, out GameEntity facility) ||
                !facility.TryGetFacade(out IRepairSourceFacade repairer) || !repairer.CanRepair)
            {
                return false;
            }

            IReadOnlyList<AiWorldSnapshot.Entry> structures = _worldSnapshot.RaidStructures;
            for (int i = 0; i < structures.Count; i++)
            {
                AiWorldSnapshot.Entry entry = structures[i];
                if (entry.Id != facilityId &&
                    EnemyStructureScan.IsArmedHostileStructure(entry, _playerRoster, _vision, _owner.Id) &&
                    EnemyZoneGeometry.PlanarDistance(entry.Position, repairer.Position) <= repairer.Profile.Radius)
                {
                    return true;
                }
            }
            return false;
        }

        private float GetGroupSpeed()
        {
            float speed = float.PositiveInfinity;
            foreach (IShipEntity ship in _group.OwnShips)
            {
                if (ship.NavigationSpeed > 0f)
                {
                    speed = Mathf.Min(speed, ship.NavigationSpeed);
                }
            }

            return float.IsPositiveInfinity(speed) ? 1f : speed;
        }

        /// <summary>One <c>zoneEval</c> row per zone whenever its verdict for this group changes.</summary>
        private void RecordZoneEvaluations()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            IReadOnlyList<EnemyZoneObjective> zones = _zoneObjectives.Objectives;
            for (int i = 0; i < zones.Count; i++)
            {
                EnemyZoneObjective zone = zones[i];
                EnemyZoneAssessment assessment = _zoneAssessments[i];
                if (_reportedVerdicts.TryGetValue(zone.Id, out EnemyZoneVerdict last) && last == assessment.Verdict)
                {
                    continue;
                }

                _reportedVerdicts[zone.Id] = assessment.Verdict;
                Vector3 staging = assessment.Verdict == EnemyZoneVerdict.Assemble
                    ? GetStagingPoint(i, _group.Home) : _zoneObjectives.GetCenter(i);
                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "zoneEval", FormattableString.Invariant(
                    $"group={_group.GroupId};zone={zone.Id};verdict={assessment.Verdict};selected={i == _selectedArea};required={assessment.RequiredScale:F2};advantage={assessment.Advantage:F2};assigned={_group.OwnShips.Count};defenders={zone.Defenders.UnitCount};statics={zone.StaticDefenders};eta={zone.TravelSeconds:F1};score={assessment.Score:F0};priority={zone.Priority:F0};staging=({staging.x:F0} {staging.z:F0});mainForce={_group.PreferStrategicObjectives};assignedZone={_group.AssignedZoneId ?? "none"};behind={_behindOnZones};reason={assessment.Reason};battleTime={BattleClock.CurrentElapsed:F1}"));
            }
#endif
        }

        private void CountCaptureFilter(string reason)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _captureFilterCounts.TryGetValue(reason, out int count);
            _captureFilterCounts[reason] = count + 1;
#endif
        }

        // Safety reasons embed the measured numbers; the text before the first digit names the rule.
        private static string GetSafetyReasonKey(string reason)
        {
            int end = 0;
            while (end < reason.Length && !char.IsDigit(reason[end]))
            {
                end++;
            }

            return reason.Substring(0, end).Trim();
        }

        /// <summary>
        /// Every rule that removed a capture candidate from this group, with counts, when no objective is left.
        /// The decision reason is cut at 512 characters and omits the silent filters.
        /// </summary>
        private void RecordCaptureBlocked(bool blocked, float now)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (blocked && _group.OwnShips.Count > 0 && now >= _nextCaptureBlockedReport)
            {
                _nextCaptureBlockedReport = now + CAPTURE_BLOCKED_REPORT_INTERVAL;
                var text = new System.Text.StringBuilder();
                text.Append(FormattableString.Invariant(
                    $"ships={_group.OwnShips.Count};mainForce={_group.PreferStrategicObjectives};assignedZone={_group.AssignedZoneId ?? "none"};candidates={_captureCandidates.Count};ranked={_rankedCaptures.Count}"));
                foreach (KeyValuePair<string, int> pair in _captureFilterCounts)
                {
                    text.Append(';').Append(pair.Key).Append('=').Append(pair.Value);
                }

                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "captureBlocked", text.ToString());
            }
            _captureFilterCounts.Clear();
#endif
        }

        private bool IsCurrentCapture(EnemyCaptureObjective candidate) =>
            _captureObjective != null && candidate.Id == _captureObjective.Id &&
            candidate.Owner == _captureObjective.Owner;

        /// <summary>Threatened first, then higher score, then original order: the order the old linear scan preferred.</summary>
        private static int CompareRankedCaptures(RankedCapture left, RankedCapture right)
        {
            if (left.Candidate.IsThreatened != right.Candidate.IsThreatened)
            {
                return left.Candidate.IsThreatened ? -1 : 1;
            }

            int score = right.Score.CompareTo(left.Score);
            return score != 0 ? score : left.Index.CompareTo(right.Index);
        }

        // W7: copy of EnemyStrategicContextBuilder.RecordStabilityEvent.
        private void RecordStabilityEvent(string kind, string details) =>
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, kind, details);

        private bool IsCenterObjective(Vector3 position)
        {
            ReinforcementZone center = EnemyZoneGeometry.GetCenter(_zones.Zones);
            return center != null && EnemyZoneGeometry.IsInZone(center, position);
        }

        private float GetTravelCost(Vector3 origin, Vector3 position)
        {
            // User 2026-12-07: captures stay as they are in hazards: plain travel distance (the ion term read 0 since
            // hazards stopped costing path).
            return EnemyZoneGeometry.PlanarDistance(origin, position);
        }

        private float CaptureDistance(EnemyCaptureObjective objective)
        {
            float distance = float.MaxValue;
            foreach (IShipEntity ship in _group.OwnShips)
            {
                distance = Mathf.Min(distance, Mathf.Max(0f, EnemyZoneGeometry.PlanarDistance(ship.WorldPosition, objective.Position) - objective.Radius));
            }

            return distance;
        }

        // Income is shared with allies, so a free mine beside an ally's station is taken after other free mines.
        private bool IsLowPriorityAllyMine(EnemyCaptureObjective candidate)
        {
            if (!candidate.IsMine || candidate.IsThreatened || candidate.BlockingFacilityId.HasValue)
            {
                return false;
            }

            foreach (AiWorldSnapshot.Entry station in _worldSnapshot.Bases)
            {
                if (station.Owner != _owner.Id && _playerRoster.IsAllied(_owner.Id, station.Owner) &&
                    EnemyZoneGeometry.PlanarDistance(candidate.Position, station.Position) <= LOCAL_ENGAGEMENT_RADIUS)
                {
                    return true;
                }
            }

            return false;
        }


        private readonly struct RankedCapture
        {
            public readonly EnemyCaptureObjective Candidate;
            public readonly float Score;
            public readonly int Index;

            public RankedCapture(EnemyCaptureObjective candidate, float score, int index)
            {
                Candidate = candidate;
                Score = score;
                Index = index;
            }
        }
    }
}
