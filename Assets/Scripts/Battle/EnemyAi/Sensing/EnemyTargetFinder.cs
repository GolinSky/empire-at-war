using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Health;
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
    /// Target picks for one context builder: local threat, last-stand target, raid target, closest known ship, assault
    /// target, station attacker and the focus enemy. Owns the sticky targets that stay picked while still valid.
    /// </summary>
    internal sealed class EnemyTargetFinder
    {
        private const float LOCAL_ENGAGEMENT_RADIUS = EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS;
        private const float BASE_EXCLUSION_MARGIN = 900f;
        private const float RAID_CONTEST_RADIUS = 2500f;
        private const float RAID_CONTESTED_SCORE_FACTOR = 4f;
        /// <summary>P3: a fleet ship's squared-distance cost share (0.25 = a fleet twice as far ties with a lone ship).</summary>
        internal const float HUNT_FLEET_COST_SCALE = 0.25f;
        internal const float HUNT_FLEET_RADIUS = LOCAL_ENGAGEMENT_RADIUS;
        internal const int HUNT_FLEET_MIN_SHIPS = 3;

        private readonly PlayerSlot _owner;
        private readonly IPlayerRoster _playerRoster;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly TeamAiPicture _teamPicture;
        private readonly HostileIntelModel _intel;
        private readonly IVisionService _vision;
        // P3: armada ids whose last known center was seen empty; skipped by the out-of-vision hunt until resighted.
        private readonly HashSet<int> _emptyFleetIds = new HashSet<int>();
        private EnemyHuntMemoryOutcome? _lastHuntMemory;
        private readonly IEntityLocator _entityLocator;
        private readonly EnemyGroupForces _group;
        private readonly EnemyRouteSafety _routeSafety;
        private readonly ForceCompositionBuilder _forceBuilder;
        /// <summary>A hostile ship at or below this share of its full hull + shields counts as damaged.</summary>
        private const float DAMAGED_SHARE = 0.6f;
        /// <summary>How much a damaged ship's missing durability raises its priority while finishing.</summary>
        private const float FINISH_WEIGHT = 3f;
        private const float MIN_DPS_RATIO = 0.25f;
        private const float MAX_DPS_RATIO = 4f;
        // Per FindLocalThreat call: mean damage of the local hostile ships against the group's main class, and
        // whether one of them is damaged (then finishing damaged ships goes first).
        private float _localMeanDps;
        private bool _localFinishing;
        private ShipClass _localOwnClass;
        private readonly EnemyTargetCommitment _huntCommitment = new EnemyTargetCommitment();
        private readonly EnemyTargetCommitment _raidCommitment = new EnemyTargetCommitment();
        private readonly EnemyTargetCommitment _lastStandCommitment = new EnemyTargetCommitment();
        private readonly EnemyTargetCommitment _assaultCommitment = new EnemyTargetCommitment();
        // The ship last picked by FindLastStandTarget / FindAssaultTarget, kept by its commitment.
        private IEntity _lastStandShip;
        private long _localSwitchId;
        private float _localSwitchAt;
        private IEntity _assaultShip;

        public EnemyTargetFinder(PlayerSlot owner, IPlayerRoster playerRoster, AiWorldSnapshot worldSnapshot,
            TeamAiPicture teamPicture, HostileIntelModel intel, IVisionService vision, IEntityLocator entityLocator,
            EnemyGroupForces group, EnemyRouteSafety routeSafety, ForceCompositionBuilder forceBuilder)
        {
            _forceBuilder = forceBuilder;
            _owner = owner;
            _playerRoster = playerRoster;
            _worldSnapshot = worldSnapshot;
            _teamPicture = teamPicture;
            _intel = intel;
            _vision = vision;
            _entityLocator = entityLocator;
            _group = group;
            _routeSafety = routeSafety;
            IsNearHostileBaseCheck = IsNearHostileBase;
        }

        // Targets stay picked while still valid: a new pick re-orders every committed ship, and each order makes
        // the ship's weapons re-sort their candidates.
        internal IEntity LocalThreat { get; set; }

        /// <summary>
        /// Multi-target focus fire (user 2026-12-07): the next visible hostile ships of the last
        /// <see cref="FindLocalThreat"/> in pick order (distance² ÷ priority²), the picked one left out; at most
        /// <see cref="LOCAL_FOCUS_QUEUE"/>.
        /// </summary>
        internal IReadOnlyList<IEntity> LocalFocusQueue => _focusQueue;

        internal const int LOCAL_FOCUS_QUEUE = 4;
        private readonly List<IEntity> _focusQueue = new List<IEntity>();
        private readonly List<(IEntity Entity, float Score)> _focusCandidates = new List<(IEntity, float)>();
        internal IEntity RaidTarget { get; set; }
        internal IEntity FleetTarget { get; set; }

        /// <summary>Cached <see cref="IsNearHostileBase"/> for the zone collector.</summary>
        internal Func<Vector3, bool> IsNearHostileBaseCheck { get; }

        /// <summary>
        /// The closest visible hostile within <see cref="LOCAL_ENGAGEMENT_RADIUS"/>; ships win over squadrons.
        /// The previous pick stays while visible in range and no ship replaces a squadron pick.
        /// </summary>
        internal IEntity FindLocalThreat(Vector3 origin, float now)
        {
            IEntity closest = null;
            bool closestIsShip = false;
            bool keepsPrevious = false;
            bool previousIsShip = false;
            float closestDistance = float.MaxValue;
            float radiusSquared = LOCAL_ENGAGEMENT_RADIUS * LOCAL_ENGAGEMENT_RADIUS;
            // P1c: the previous pick stays while it is inside the fight; the rating origin moving to a death spot and
            // back re-picked the target every cycle (battle 145834: 110 group retargets in EngageLocal).
            const float KEEP_RADIUS_SQUARED = EnemyStrategicContextBuilder.FIGHT_RATING_RADIUS *
                EnemyStrategicContextBuilder.FIGHT_RATING_RADIUS;
            // Telemetry: why the previous pick was not kept (domain=local rows).
            EnemyTargetDropCause previousDrop = LocalThreat == null ? EnemyTargetDropCause.None : EnemyTargetDropCause.Removed;
            bool insideHostileBase = IsNearHostileBase(origin);
            PrepareLocalPriority(origin, now);
            _focusCandidates.Clear();
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                // User 2026-12-07 (battle 20261207_171735): squadrons and heroes are never the group's target. 121 of
                // 297 Rebel local switches went to squadrons (23 to Boba Fett): every non-escort ship attack-moved after
                // a fast wing and turned with it. Anti-strikecraft escorts and wings deal with squadrons on their own.
                if (sighting.UnitTypeId.IsSquadron)
                {
                    continue;
                }

                Vector3 position = ToVector(sighting.Position);
                bool isPrevious = LocalThreat != null && sighting.EntityId == LocalThreat.Id;
                if (!insideHostileBase && IsNearHostileBase(position))
                {
                    if (isPrevious)
                    {
                        previousDrop = EnemyTargetDropCause.NearBase;
                    }

                    continue;
                }
                Vector3 offset = position - origin;
                offset.y = 0f;
                float distance = offset.sqrMagnitude;
                bool isShip = sighting.UnitTypeId.IsShip;
                float score = GetTargetScore(origin, ToVector(sighting.Position));
                // User 2026-12-07: ships are picked by priority as well as distance (see GetLocalPriority).
                if (isShip)
                {
                    float priority = GetLocalPriority(sighting);
                    score /= priority * priority;
                }
                if (!_entityLocator.TryGetEntity(sighting.EntityId, out IEntity entity) ||
                    entity.Status.IsDestroyed || !entity.Status.HasUnits || entity.IsCloaked() ||
                    !_vision.IsVisible(_owner.Id, entity))
                {
                    if (isPrevious)
                    {
                        previousDrop = entity == null || entity.Status.IsDestroyed || !entity.Status.HasUnits
                            ? EnemyTargetDropCause.Destroyed
                            : entity.IsCloaked() ? EnemyTargetDropCause.Cloaked : EnemyTargetDropCause.NotVisible;
                    }

                    continue;
                }

                if (ReferenceEquals(entity, LocalThreat))
                {
                    previousDrop = distance > KEEP_RADIUS_SQUARED ? EnemyTargetDropCause.OutOfFight :
                        _intel.GetConfidence(sighting, now) <= 0f ? EnemyTargetDropCause.NoIntel :
                        _routeSafety.AvoidsIonFight(ToVector(sighting.Position), ShieldShare(sighting))
                            ? EnemyTargetDropCause.IonStorm : EnemyTargetDropCause.Kept;
                    keepsPrevious = previousDrop == EnemyTargetDropCause.Kept;
                    previousIsShip = isShip;
                }

                if (isShip && distance <= radiusSquared && _intel.GetConfidence(sighting, now) > 0f)
                {
                    _focusCandidates.Add((entity, score));
                }

                if (distance > radiusSquared ||
                    closestIsShip && !isShip ||
                    isShip == closestIsShip && score >= closestDistance ||
                    _intel.GetConfidence(sighting, now) <= 0f)
                {
                    continue;
                }

                closest = entity;
                closestIsShip = isShip;
                closestDistance = score;
            }

            // Review 2026-12-06: a kept squadron target yields to a ship only after the minimum hold (shipOverSquadron
            // re-sent the whole group 68 / 75 times per battle).
            bool squadronHeld = keepsPrevious && !previousIsShip && closestIsShip &&
                                now - _localSwitchAt < EnemyTargetCommitment.MIN_TARGET_SECONDS;
            IEntity picked = keepsPrevious && (previousIsShip || !closestIsShip || squadronHeld) ? LocalThreat : closest;
            if (keepsPrevious && picked != LocalThreat)
            {
                previousDrop = EnemyTargetDropCause.ShipOverSquadron;
            }

            _focusCandidates.Sort((left, right) => left.Score.CompareTo(right.Score));
            _focusQueue.Clear();
            foreach ((IEntity entity, float _) in _focusCandidates)
            {
                if (_focusQueue.Count >= LOCAL_FOCUS_QUEUE)
                {
                    break;
                }

                if (!ReferenceEquals(entity, picked))
                {
                    _focusQueue.Add(entity);
                }
            }
            RecordLocalSwitch(picked, previousDrop, now);
            return picked;
        }

        // Spectator battle 20261205_182225: strike targets still switched early (59–285 per AI) as whole groups; the
        // per-ship rows cannot tell a target that left vision from a better pick. One objectiveSwitch domain=local row
        // per change of the group's local target, with why the old one was dropped.
        private void RecordLocalSwitch(IEntity picked, EnemyTargetDropCause previousDrop, float now)
        {
            long pickedId = picked == null ? 0L : picked.Id;
            if (pickedId == _localSwitchId)
            {
                return;
            }

            if (_localSwitchId != 0L || pickedId != 0L)
            {
                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "objectiveSwitch", FormattableString.Invariant(
                    $"group={_group.GroupId}; domain=local; fromId={(_localSwitchId == 0L ? "none" : _localSwitchId.ToString(CultureInfo.InvariantCulture))}; toId={(pickedId == 0L ? "none" : pickedId.ToString(CultureInfo.InvariantCulture))}; fromScore=na; toScore=na; margin=na; heldSeconds={now - _localSwitchAt:F1}; cause={(previousDrop == EnemyTargetDropCause.None ? "new" : previousDrop == EnemyTargetDropCause.Kept ? "overridden" : "invalid:" + EnemyTargetDropCauseLabels.ToLabel(previousDrop))}"));
            }

            _localSwitchId = pickedId;
            _localSwitchAt = now;
        }

        internal IEntity FindLastStandTarget(Vector3 origin, float now)
        {
            IEntity weakest = null;
            float durability = float.PositiveInfinity;
            float previousDurability = 0f;
            EnemyTargetDropCause previousInvalid = _lastStandShip == null ? EnemyTargetDropCause.None : EnemyTargetDropCause.Removed;
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (!sighting.UnitTypeId.IsShip || !_playerRoster.IsHostile(_owner.Id, sighting.Owner) ||
                    _intel.GetConfidence(sighting, now) <= 0f ||
                    EnemyZoneGeometry.PlanarDistance(origin, ToVector(sighting.Position)) > LOCAL_ENGAGEMENT_RADIUS ||
                    !_entityLocator.TryGetEntity(sighting.EntityId, out IEntity entity) ||
                    entity.Status.IsDestroyed || entity.IsCloaked() || !_vision.IsVisible(_owner.Id, entity))
                {
                    continue;
                }

                IHealthModelObserver health = entity.Health();
                float remaining = health.Hull + health.Shields;
                if (CombatMatchup.TimeToDestroyTarget(_group.LocalOwnForce, health.ShipClass, health.Hull, health.Shields,
                        null) >= CombatMatchup.MAX_TIME)
                {
                    continue;
                }

                if (ReferenceEquals(entity, _lastStandShip))
                {
                    previousInvalid = EnemyTargetDropCause.Kept;
                    previousDurability = remaining;
                }
                if (remaining >= durability)
                {
                    continue;
                }

                durability = remaining;
                weakest = entity;
            }
            // P1c: the weakest ship changes as damage lands; through EnemyTargetCommitment the focus stays on one
            // ship until it dies or another is clearly weaker (battle 145834: losing fights retargeted every cycle).
            _lastStandShip = Commit("lastStand", _lastStandCommitment, weakest, durability, _lastStandShip,
                previousDurability, previousInvalid, now);
            if (_lastStandShip != null)
            {
                return _lastStandShip;
            }

            IEntity mine = null;
            float distance = LOCAL_ENGAGEMENT_RADIUS;
            foreach (AiWorldSnapshot.Entry entry in _worldSnapshot.RaidStructures)
            {
                if (!entry.IsMiningFacility || !_playerRoster.IsHostile(_owner.Id, entry.Owner) ||
                    entry.Entity.Status.IsDestroyed || !_vision.IsVisible(_owner.Id, entry.Entity))
                {
                    continue;
                }

                float candidate = EnemyZoneGeometry.PlanarDistance(origin, entry.Position);
                if (candidate > distance)
                {
                    continue;
                }

                distance = candidate;
                mine = entry.Entity;
            }
            return mine;
        }

        /// <summary>
        /// The closest visible hostile structure (not a base), with no known hostile ship within
        /// <see cref="LOCAL_ENGAGEMENT_RADIUS"/> of it.
        /// </summary>
        internal IEntity FindRaidTarget(Vector3 origin, float now)
        {
            _teamPicture.EnsureRefreshed(now);
            IEntity closest = null;
            bool closestIsMine = false;
            float closestDistance = float.MaxValue;
            float previousDistance = 0f;
            EnemyTargetDropCause previousInvalid = RaidTarget == null ? EnemyTargetDropCause.None : EnemyTargetDropCause.Removed;
            IReadOnlyList<AiWorldSnapshot.Entry> raidStructures = _worldSnapshot.RaidStructures;
            for (int i = 0; i < raidStructures.Count; i++)
            {
                AiWorldSnapshot.Entry entry = raidStructures[i];
                bool isPrevious = ReferenceEquals(entry.Entity, RaidTarget);
                if (!_playerRoster.IsHostile(_owner.Id, entry.Owner) || entry.Entity.Status.IsDestroyed)
                {
                    if (isPrevious)
                    {
                        previousInvalid = entry.Entity.Status.IsDestroyed
                            ? EnemyTargetDropCause.Destroyed : EnemyTargetDropCause.NotHostile;
                    }

                    continue;
                }

                Vector3 position = entry.Position;
                bool isMine = entry.IsMiningFacility;
                if (!_vision.IsVisible(_owner.Id, entry.Entity))
                {
                    if (!isMine || !_intel.TryGetMine(entry.Id, out HostileSighting known) ||
                        known.Owner != entry.Owner)
                    {
                        if (isPrevious)
                        {
                            previousInvalid = EnemyTargetDropCause.NotVisible;
                        }

                        continue;
                    }
                    position = ToVector(known.Position);
                }
                if (IsNearHostileBase(position))
                {
                    if (isPrevious)
                    {
                        previousInvalid = EnemyTargetDropCause.NearBase;
                    }

                    continue;
                }
                if (_routeSafety.IsDefended(entry.Id, position, now, kept: isPrevious))
                {
                    if (isPrevious)
                    {
                        previousInvalid = EnemyTargetDropCause.Defended;
                    }

                    continue;
                }
                float distance = GetTargetScore(origin, position);
                // A target the hostile fleet reaches before this one is a race the raid loses.
                if (HostileReachesFirst(origin, position, now))
                {
                    distance *= RAID_CONTESTED_SCORE_FACTOR;
                }

                if (isPrevious)
                {
                    // Structures rely on nothing the storm takes but shields: share 0 counts them as shieldless.
                    previousInvalid = _routeSafety.AvoidsIonFight(position, 0f)
                        ? EnemyTargetDropCause.IonStorm : EnemyTargetDropCause.Kept;
                    previousDistance = distance;
                }
                if (closest != null && (closestIsMine && !isMine ||
                    closestIsMine == isMine && distance >= closestDistance))
                {
                    continue;
                }

                closest = entry.Entity;
                closestIsMine = isMine;
                closestDistance = distance;
            }

            // P1 (2026-12-05): through EnemyTargetCommitment; a mining target still replaces any other raid at once.
            if (previousInvalid == EnemyTargetDropCause.Kept && closestIsMine &&
                !RaidTarget.TryGetFacade(out IMiningFacilityFacade _))
            {
                previousInvalid = EnemyTargetDropCause.MineAvailable;
            }

            return Commit("raid", _raidCommitment, closest, closestDistance, RaidTarget, previousDistance,
                previousInvalid, now);
        }

        /// <summary>
        /// Picks between <paramref name="current"/> and <paramref name="candidate"/> by <paramref name="commitment"/>
        /// and records an <c>objectiveSwitch</c> row when the pick changes (P0/P1, 2026-12-05). Costs are squared
        /// distances (smaller is better); <see cref="EnemyTargetCommitment"/> takes utilities, so they are negated.
        /// <paramref name="currentInvalid"/> is <see cref="EnemyTargetDropCause.Kept"/> while <paramref name="current"/> may be kept.
        /// </summary>
        private IEntity Commit(string domain, EnemyTargetCommitment commitment, IEntity candidate,
            float candidateCost, IEntity current, float currentCost, EnemyTargetDropCause currentInvalid, float now)
        {
            bool currentValid = currentInvalid == EnemyTargetDropCause.Kept;
            string currentId = current == null ? null : current.Id.ToString(CultureInfo.InvariantCulture);
            string selected = commitment.Select(
                candidate == null ? null : candidate.Id.ToString(CultureInfo.InvariantCulture), -candidateCost,
                currentId, current == null ? 0f : -currentCost, currentValid, now,
                EnemyTargetDropCauseLabels.ToLabel(currentInvalid));
            if (commitment.Changed)
            {
                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "objectiveSwitch", FormattableString.Invariant(
                    $"group={_group.GroupId}; domain={domain}; fromId={commitment.LastFromId ?? "none"}; toId={selected ?? "none"}; fromScore={commitment.LastFromScore:F3}; toScore={commitment.LastToScore:F3}; margin={EnemyTargetCommitment.SWITCH_MARGIN:F2}; heldSeconds={commitment.LastHeldSeconds:F1}; cause={commitment.LastCause}"));
            }
            // An invalid current target with the same id (a replaced entity) still yields the live candidate.
            return currentValid && selected == currentId ? current : candidate;
        }

        /// <summary>
        /// The team's shared focus while it keeps a living station; otherwise the hostile player whose living station
        /// is closest to <paramref name="home"/>; once every hostile station is gone, the owner of the closest hostile ship.
        /// </summary>
        internal PlayerId FindFocusEnemy(Vector3 home)
        {
            PlayerId self = _owner.Id;
            IEntity closestStation = FindClosestEntity(SpaceStationRoles.IsPlayerBase,
                owner => _playerRoster.IsHostile(self, owner),
                home);
            PlayerId focus;
            if (closestStation == null)
            {
                // Not FindClosestKnownShip: this read from home must not move the hunt commitment.
                IEntity closestShip = ScanKnownShips(home, BattleClock.CurrentElapsed, out _, out _,
                    out EnemyTargetDropCause fleetTargetInvalid);
                if (fleetTargetInvalid == EnemyTargetDropCause.Kept)
                {
                    closestShip = FleetTarget;
                }

                focus = closestShip != null ? closestShip.Owner : PlayerId.None;
            }
            else
            {
                // Allies keep the team's focus while that enemy still has a living station.
                PlayerId shared = _teamPicture.Cooperation.FocusEnemy;
                if (!shared.IsNone && shared != closestStation.Owner && _playerRoster.IsHostile(self, shared) &&
                    FindClosestEntity(SpaceStationRoles.IsPlayerBase, owner => owner == shared, home) != null)
                {
                    return shared;
                }

                focus = closestStation.Owner;
            }

            _teamPicture.Cooperation.FocusEnemy = focus;
            return focus;
        }

        /// <summary>
        /// The nearest visible, safe known ship through <see cref="EnemyTargetCommitment"/> (P1, 2026-12-05): a valid
        /// <see cref="FleetTarget"/> stays for the minimum time and yields only past the switch margin.
        /// </summary>
        internal IEntity FindClosestKnownShip(Vector3 origin, float now)
        {
            IEntity closest = ScanKnownShips(origin, now, out float closestCost, out float previousCost,
                out EnemyTargetDropCause previousInvalid);
            // P3 (review 2026-12-06): a hunted ship of the largest known fleet that left vision is followed to the
            // fleet's last known center (HuntPoint), not swapped for another visible ship (invalid:notVisible
            // 192 / 47 / 181 times; the memory hunt ran once in three battles).
            if (previousInvalid == EnemyTargetDropCause.NotVisible && FleetTarget != null &&
                IsInRememberedFleet(FleetTarget, now))
            {
                closest = null;
                RecordHuntMemory(EnemyHuntMemoryOutcome.TargetLeftVision, now);
            }
            return Commit("hunt", _huntCommitment, closest, closestCost, FleetTarget, previousCost, previousInvalid, now);
        }

        /// <summary>The ship's last sighting stands in the remembered (out-of-vision) largest fleet.</summary>
        private bool IsInRememberedFleet(IEntity ship, float now)
        {
            if (!TryGetRememberedFleet(now, out HostileArmada fleet, out _))
            {
                return false;
            }

            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (sighting.EntityId == ship.Id)
                {
                    return IsFleetShip(fleet, ToVector(sighting.Position));
                }
            }

            return false;
        }

        /// <summary>One <c>huntMemory</c> row per change of the out-of-vision hunt's outcome (go or why not).</summary>
        internal void RecordHuntMemory(EnemyHuntMemoryOutcome outcome, float now)
        {
            if (outcome == _lastHuntMemory)
            {
                return;
            }

            _lastHuntMemory = outcome;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "huntMemory", FormattableString.Invariant(
                $"group={_group.GroupId}; outcome={EnemyHuntMemoryOutcomeLabels.ToLabel(outcome)}; battleTime={now:F1}"));
        }

        /// <summary>
        /// The nearest visible, uncloaked known ship by <see cref="GetTargetScore"/> (a cost: smaller is nearer).
        /// <paramref name="previousInvalid"/> is <see cref="EnemyTargetDropCause.Kept"/> while <see cref="FleetTarget"/> is visible and ion-safe,
        /// else why it is not.
        /// </summary>
        private IEntity ScanKnownShips(Vector3 origin, float now, out float closestCost, out float previousCost,
            out EnemyTargetDropCause previousInvalid)
        {
            _teamPicture.EnsureRefreshed(now);
            IEntity closest = null;
            closestCost = float.MaxValue;
            previousCost = 0f;
            previousInvalid = FleetTarget == null ? EnemyTargetDropCause.None : EnemyTargetDropCause.Kept;
            bool previousSeen = false;
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (!sighting.UnitTypeId.IsShip ||
                    _intel.GetConfidence(sighting, now) <= 0f ||
                    !_entityLocator.TryGetEntity(sighting.EntityId, out IEntity entity))
                {
                    continue;
                }

                bool isPrevious = ReferenceEquals(entity, FleetTarget);
                EnemyTargetDropCause invalid = entity.Status.IsDestroyed || !entity.Status.HasUnits
                    ? EnemyTargetDropCause.Destroyed
                    : entity.IsCloaked() ? EnemyTargetDropCause.Cloaked
                    : !_vision.IsVisible(_owner.Id, entity) ? EnemyTargetDropCause.NotVisible : EnemyTargetDropCause.Kept;
                Vector3 position = ToVector(sighting.Position);
                if (isPrevious)
                {
                    previousSeen = true;
                    previousInvalid = invalid != EnemyTargetDropCause.Kept ? invalid
                        : _routeSafety.AvoidsIonFight(position, ShieldShare(sighting)) ? EnemyTargetDropCause.IonStorm
                        : EnemyTargetDropCause.Kept;
                }
                if (invalid != EnemyTargetDropCause.Kept)
                {
                    continue;
                }

                float cost = GetTargetScore(origin, position) * GetFleetFocusScale(position);
                if (isPrevious)
                {
                    previousCost = cost;
                }

                if (cost < closestCost)
                {
                    closest = entity;
                    closestCost = cost;
                }
            }

            if (FleetTarget != null && !previousSeen)
            {
                previousInvalid = _entityLocator.TryGetEntity(FleetTarget.Id, out IEntity live) &&
                    ReferenceEquals(live, FleetTarget) ? EnemyTargetDropCause.NoIntel : EnemyTargetDropCause.Removed;
            }

            return closest;
        }

        internal int CountKnownShips(PlayerId focusEnemy, float now)
        {
            int count = 0;
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (sighting.UnitTypeId.IsShip &&
                    focusEnemy != PlayerId.None &&
                    _playerRoster.IsAllied(focusEnemy, sighting.Owner) &&
                    _intel.GetConfidence(sighting, now) > 0f)
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>
        /// S1a / S1b assault target order: a hostile ship fighting near the fleet and no farther from the station than the
        /// fleet (on the way or at the base), else the
        /// known hostile ship inside <see cref="BASE_EXCLUSION_MARGIN"/> of <paramref name="station"/> nearest the fleet,
        /// else the visible armed platform there nearest the fleet, else the station.
        /// </summary>
        internal IEntity FindAssaultTarget(IEntity station, Vector3 origin, float now)
        {
            Vector3 stationPosition = station.GetFacade<IEntityTransformFacade>().Transform.position;
            // N2: only a fight on the way: a threat farther from the station than the fleet pinned an ally
            // assault at another base for minutes (2026-11-26).
            if (LocalThreat != null && LocalThreat.TryGetFacade(out IUnitTypeFacade threatType) &&
                threatType.UnitTypeId.IsShip &&
                EnemyZoneGeometry.PlanarDistance(LocalThreat.GetFacade<IEntityTransformFacade>().Transform.position, stationPosition) <=
                EnemyZoneGeometry.PlanarDistance(origin, stationPosition))
            {
                return LocalThreat;
            }

            IEntity best = null;
            float bestDistance = float.PositiveInfinity;
            float previousDistance = 0f;
            EnemyTargetDropCause previousInvalid = _assaultShip == null ? EnemyTargetDropCause.None : EnemyTargetDropCause.Removed;
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                Vector3 position = ToVector(sighting.Position);
                if (!sighting.UnitTypeId.IsShip || !_playerRoster.IsHostile(_owner.Id, sighting.Owner) ||
                    EnemyZoneGeometry.PlanarDistance(position, stationPosition) > BASE_EXCLUSION_MARGIN ||
                    _intel.GetConfidence(sighting, now) <= 0f ||
                    !_entityLocator.TryGetEntity(sighting.EntityId, out IEntity entity) ||
                    entity.Status.IsDestroyed || entity.IsCloaked())
                {
                    continue;
                }
                // User 2026-12-07: a siege focuses its heavy ships and artillery first; distance divides by the weight².
                float weight = GetSiegeWeight(_forceBuilder.GetProfile(sighting.UnitTypeId));
                float distance = EnemyZoneGeometry.PlanarDistance(origin, position) / (weight * weight);
                if (ReferenceEquals(entity, _assaultShip))
                {
                    previousInvalid = EnemyTargetDropCause.Kept;
                    previousDistance = distance;
                }
                if (distance >= bestDistance)
                {
                    continue;
                }

                best = entity;
                bestDistance = distance;
            }
            // P1c: the nearest defender changes as the fleet moves; through EnemyTargetCommitment the strike keeps one
            // defender until it dies or leaves, or another is clearly nearer (battle 145834: 26 group retargets).
            _assaultShip = Commit("assault", _assaultCommitment, best, bestDistance, _assaultShip, previousDistance,
                previousInvalid, now);
            if (_assaultShip != null)
            {
                return _assaultShip;
            }

            IReadOnlyList<AiWorldSnapshot.Entry> structures = _worldSnapshot.RaidStructures;
            for (int i = 0; i < structures.Count; i++)
            {
                AiWorldSnapshot.Entry entry = structures[i];
                if (!_playerRoster.IsHostile(_owner.Id, entry.Owner) || entry.Entity.Status.IsDestroyed ||
                    EnemyZoneGeometry.PlanarDistance(entry.Position, stationPosition) > BASE_EXCLUSION_MARGIN ||
                    !entry.Entity.TryGetFacade(out IStructureKindFacade structure) ||
                    structure.Kind != StructureKind.DefendPlatform || !_vision.IsVisible(_owner.Id, entry.Entity))
                {
                    continue;
                }

                float distance = EnemyZoneGeometry.PlanarDistance(origin, entry.Position);
                if (distance >= bestDistance)
                {
                    continue;
                }

                best = entry.Entity;
                bestDistance = distance;
            }
            return best ?? station;
        }

        /// <summary>The known, visible hostile ship within <see cref="LOCAL_ENGAGEMENT_RADIUS"/> of the station nearest it.</summary>
        internal IEntity FindStationAttacker(Vector3 station, float now, out float distance)
        {
            IEntity nearest = null;
            distance = float.PositiveInfinity;
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (!sighting.UnitTypeId.IsShip || !_playerRoster.IsHostile(_owner.Id, sighting.Owner) ||
                    _intel.GetConfidence(sighting, now) <= 0f)
                {
                    continue;
                }

                float candidate = EnemyZoneGeometry.PlanarDistance(station, ToVector(sighting.Position));
                if (candidate > LOCAL_ENGAGEMENT_RADIUS || candidate >= distance ||
                    !_entityLocator.TryGetEntity(sighting.EntityId, out IEntity entity) ||
                    entity.Status.IsDestroyed || entity.IsCloaked() || !_vision.IsVisible(_owner.Id, entity))
                {
                    continue;
                }

                nearest = entity;
                distance = candidate;
            }
            return nearest;
        }

        internal bool IsNearHostileBase(Vector3 position)
        {
            // Indexed: foreach over IReadOnlyList boxes an enumerator, and this runs per candidate point.
            IReadOnlyList<AiWorldSnapshot.Entry> bases = _worldSnapshot.Bases;
            for (int i = 0; i < bases.Count; i++)
            {
                if (_playerRoster.IsHostile(_owner.Id, bases[i].Owner) &&
                    EnemyZoneGeometry.PlanarDistance(position, bases[i].Position) <= BASE_EXCLUSION_MARGIN)
                {
                    return true;
                }
            }

            return false;
        }

        internal IEntity FindClosestEntity(Predicate<IEntity> hasRole, Predicate<PlayerId> includeOwner, Vector3 origin)
        {
            IEntity closest = null;
            float closestDistance = float.MaxValue;
            IReadOnlyList<AiWorldSnapshot.Entry> all = _worldSnapshot.AllLiving;
            for (int i = 0; i < all.Count; i++)
            {
                AiWorldSnapshot.Entry entry = all[i];
                if (!entry.HasUnits || entry.Entity.Status.IsDestroyed ||
                    !includeOwner(entry.Owner) || !hasRole(entry.Entity))
                {
                    continue;
                }

                float distance = (entry.Position - origin).sqrMagnitude;
                if (distance < closestDistance)
                {
                    closest = entry.Entity;
                    closestDistance = distance;
                }
            }
            return closest;
        }

        private bool HostileReachesFirst(Vector3 origin, Vector3 position, float now)
        {
            float ownDistance = EnemyZoneGeometry.PlanarDistance(origin, position);
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (!_playerRoster.IsHostile(_owner.Id, sighting.Owner) || _intel.GetConfidence(sighting, now) <= 0f)
                {
                    continue;
                }

                float distance = EnemyZoneGeometry.PlanarDistance(position, ToVector(sighting.Position));
                if (distance <= RAID_CONTEST_RADIUS && distance < ownDistance)
                {
                    return true;
                }
            }
            return false;
        }

        private float GetTargetScore(Vector3 origin, Vector3 position)
        {
            return (position - origin).sqrMagnitude * (1f + _group.IonRiskWeight * _routeSafety.GetIonRisk(position));
        }

        /// <summary>
        /// Reads the local hostile ships once per pick: the group's main class (most hull), the hostiles' mean damage
        /// against it, and whether one of them is damaged (<see cref="DAMAGED_SHARE"/>).
        /// </summary>
        private void PrepareLocalPriority(Vector3 origin, float now)
        {
            _localOwnClass = ShipClass.Capital;
            float bestHull = 0f;
            foreach (ShipClass shipClass in ForceComposition.Classes)
            {
                float hull = _group.LocalOwnForce.Hull(shipClass);
                if (hull <= bestHull)
                {
                    continue;
                }

                bestHull = hull;
                _localOwnClass = shipClass;
            }
            float dpsSum = 0f;
            int ships = 0;
            _localFinishing = false;
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (!sighting.UnitTypeId.IsShip || !_playerRoster.IsHostile(_owner.Id, sighting.Owner) ||
                    _intel.GetConfidence(sighting, now) <= 0f ||
                    EnemyZoneGeometry.PlanarDistance(origin, ToVector(sighting.Position)) > LOCAL_ENGAGEMENT_RADIUS)
                {
                    continue;
                }

                UnitCombatProfile profile = _forceBuilder.GetProfile(sighting.UnitTypeId);
                dpsSum += GetDps(profile, sighting);
                ships++;
                _localFinishing |= GetDurabilityShare(profile, sighting) <= DAMAGED_SHARE;
            }
            _localMeanDps = ships > 0 ? dpsSum / ships : 0f;
        }

        /// <summary>
        /// User 2026-12-07. When a local hostile ship is damaged, the more it lacks the higher it ranks (finish it),
        /// softened by its damage. When the fleets have just met, the ships dealing the most damage (anchors, line,
        /// artillery) rank first. 1 = average; distance still counts (the score is divided by the square).
        /// </summary>
        private float GetLocalPriority(HostileSighting sighting)
        {
            UnitCombatProfile profile = _forceBuilder.GetProfile(sighting.UnitTypeId);
            float dpsRatio = _localMeanDps > 0f
                ? Mathf.Clamp(GetDps(profile, sighting) / _localMeanDps, MIN_DPS_RATIO, MAX_DPS_RATIO)
                : 1f;
            float siege = SiegeFight ? GetSiegeWeight(profile) : 1f;
            if (!_localFinishing)
            {
                return dpsRatio * siege;
            }

            float share = GetDurabilityShare(profile, sighting);
            float finish = share <= DAMAGED_SHARE ? 1f + FINISH_WEIGHT * (1f - share) : 1f;
            return finish * Mathf.Sqrt(dpsRatio) * siege;
        }

        /// <summary>
        /// The group fights at a station (its own or a team station under pressure, or a hostile base it assaults):
        /// <see cref="GetSiegeWeight"/> raises the heavy ships. Set by the context builder before each local pick.
        /// </summary>
        internal bool SiegeFight { get; set; }

        /// <summary>
        /// User 2026-12-07: in a siege focus fire goes to dreadnoughts, battlecruisers, capitals and artillery first.
        /// </summary>
        internal static float GetSiegeWeight(UnitCombatProfile profile)
        {
            float weight = profile.ShipClass switch
            {
                ShipClass.Dreadnought => 3f,
                ShipClass.BattleCruiser => 2.5f,
                ShipClass.Capital => 2f,
                ShipClass.HeavyCruiser => 1.5f,
                _ => 1f
            };
            return (profile.Roles & UnitRole.Artillery) != 0 ? weight * 1.5f : weight;
        }

        private float GetDps(UnitCombatProfile profile, HostileSighting sighting) =>
            (profile.HullDps(_localOwnClass) + profile.ShieldDps(_localOwnClass) + profile.PiercingDps(_localOwnClass)) *
            sighting.OffenseScale;

        private static float GetDurabilityShare(UnitCombatProfile profile, HostileSighting sighting)
        {
            float full = profile.Hull + profile.Shields;
            return full > 0f ? Mathf.Clamp01((sighting.Hull + sighting.Shields) / full) : 1f;
        }

        private static float ShieldShare(HostileSighting sighting)
        {
            float durability = sighting.Hull + sighting.Shields;
            return durability > 0f ? sighting.Shields / durability : 0f;
        }

        /// <summary>
        /// P3 step 1: the hunt is for the enemy fleet, not the nearest ship. A ship inside the team's largest known
        /// armada (most ships, within <see cref="HUNT_FLEET_RADIUS"/> of its center) costs <see cref="HUNT_FLEET_COST_SCALE"/>
        /// of its distance cost, so a fresh spawn or a lone scout nearer the group no longer wins the hunt.
        /// </summary>
        private float GetFleetFocusScale(Vector3 position)
        {
            HostileArmada largest = null;
            IReadOnlyList<HostileArmada> armadas = _teamPicture.Armadas;
            for (int i = 0; i < armadas.Count; i++)
            {
                if (largest == null || armadas[i].Ships > largest.Ships)
                {
                    largest = armadas[i];
                }
            }

            return IsFleetShip(largest, position) ? HUNT_FLEET_COST_SCALE : 1f;
        }

        /// <summary>The position stands in <paramref name="fleet"/>, a group of at least <see cref="HUNT_FLEET_MIN_SHIPS"/>.</summary>
        internal static bool IsFleetShip(HostileArmada fleet, Vector3 position) =>
            fleet != null && fleet.Ships >= HUNT_FLEET_MIN_SHIPS &&
            EnemyZoneGeometry.PlanarDistance(position, fleet.Center) <= HUNT_FLEET_RADIUS;

        /// <summary>
        /// P3: the team's largest known armada when none of its ships is visible now: the hunt goes to its last known
        /// center. <paramref name="confidence"/> is the mean intel confidence of the sightings there (0..1), so an old
        /// sighting rates weaker (P3 step 2).
        /// </summary>
        internal bool TryGetRememberedFleet(float now, out HostileArmada fleet, out float confidence)
        {
            fleet = null;
            confidence = 0f;
            IReadOnlyList<HostileArmada> armadas = _teamPicture.Armadas;
            for (int i = 0; i < armadas.Count; i++)
            {
                if (armadas[i].Ships >= HUNT_FLEET_MIN_SHIPS && !_emptyFleetIds.Contains(armadas[i].Id) &&
                    (fleet == null || armadas[i].Ships > fleet.Ships))
                {
                    fleet = armadas[i];
                }
            }

            if (fleet == null)
            {
                return false;
            }

            float sum = 0f;
            int count = 0;
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (!sighting.UnitTypeId.IsShip || !IsFleetShip(fleet, ToVector(sighting.Position)))
                {
                    continue;
                }

                if (_entityLocator.TryGetEntity(sighting.EntityId, out IEntity entity) &&
                    _vision.IsVisible(_owner.Id, entity))
                {
                    // Seen again: the normal hunt takes it; a fleet dropped as empty counts again.
                    _emptyFleetIds.Remove(fleet.Id);
                    return false;
                }
                sum += _intel.GetConfidence(sighting, now);
                count++;
            }
            // P3: the team sees the last known center and none of the fleet's ships: it left; drop it instead of
            // sending the hunt to an empty point again.
            if (_vision.IsVisible(_owner.Id, fleet.Center))
            {
                _emptyFleetIds.Add(fleet.Id);
                return false;
            }
            if (count == 0)
            {
                return false;
            }

            confidence = sum / count;
            return confidence > 0f;
        }

    }
}
