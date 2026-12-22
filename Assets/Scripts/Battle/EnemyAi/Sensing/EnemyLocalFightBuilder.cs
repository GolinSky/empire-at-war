using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using static EmpireAtWar.Battle.Navigation.FormationConversion;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// The local fight of one context builder: where it is rated (committed body, all ships or the last group death),
    /// the group's deaths since the last build and the running fight's trade record (W32, W61, W67).
    /// </summary>
    internal sealed class EnemyLocalFightBuilder
    {
        private const float LOCAL_ENGAGEMENT_RADIUS = EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS;
        /// <summary>A group ship death re-rates the local fight at its position for this long (W32).</summary>
        private const float DEATH_RERATE_SECONDS = 10f;
        /// <summary>Death this close to the body center is already inside its local rating.</summary>
        private const float DEATH_RERATE_MIN_DISTANCE = 200f;
        private const float FIGHT_RATING_RADIUS = EnemyStrategicContextBuilder.FIGHT_RATING_RADIUS;
        /// <summary>P4: most the group's spread widens the local fight radii.</summary>
        internal const float MAX_SPREAD_EXTRA = LOCAL_ENGAGEMENT_RADIUS;
        /// <summary>Most a running fight's center moves per rating (about one ship's travel per second).</summary>
        internal const float FIGHT_CENTER_STEP = 150f;
        /// <summary>An assault entered within this long of the group's last assault keeps that fight's start rating.</summary>
        internal const float ASSAULT_REENTRY_SECONDS = 60f;
        /// <summary>
        /// A running fight's start rating at least this old is taken again from the live rating, so a losing fight means
        /// "halved within the last minute". Battle 20261210_113402: a start of 4.52 from 184 s was still read at 860 s
        /// and 1.61 from 411 s at 1,499 s; 13 of 28 main-force retreats were forced at a live rating of 0.70–0.99.
        /// </summary>
        internal const float FIGHT_START_MAX_AGE_SECONDS = 60f;

        private readonly PlayerSlot _owner;
        private readonly IPlayerRoster _playerRoster;
        private readonly ForceCompositionBuilder _forceBuilder;
        private readonly TeamAiPicture _teamPicture;
        private readonly IEntityLocator _entityLocator;
        private readonly EnemyGroupForces _group;
        private readonly EnemyNearbyForces _nearby;
        private readonly EnemyTargetFinder _targets;
        private readonly EnemyFightRecorder _fight;
        private readonly Func<long, bool> _isHostileGone;
        private readonly ForceComposition _deathThreatForce = new ForceComposition();
        private readonly ForceComposition _deathOwnForce = new ForceComposition();
        /// <summary>Last known position of each group ship, to find where a group ship died (W32).</summary>
        private readonly Dictionary<long, Vector3> _lastShipPositions = new Dictionary<long, Vector3>();
        private readonly List<long> _goneShipIds = new List<long>();
        private readonly HashSet<IShipEntity> _committedBodySet = new HashSet<IShipEntity>();
        private readonly List<FormationPoint> _bodyPositions = new List<FormationPoint>();
        private readonly Dictionary<long, UnitTypeId> _groupShipTypes = new Dictionary<long, UnitTypeId>();
        private readonly List<(long Id, UnitTypeId Type)> _lostShips = new List<(long, UnitTypeId)>();
        private Vector3 _lastDeathPosition;
        private float _lastDeathTime = float.NegativeInfinity;
        private float _fightStartedAt = float.NaN;
        // Center of the running fight; null between fights (see BuildLocalForces).
        private Vector3? _fightCenter;
        private float _lastReportedRaw = float.NaN;
        private float _lastOwnValue;
        private float _lastHostileValue;
        private bool _assaulting;
        // When the group's committed decision last left AssaultBase; -infinity before its first assault.
        private float _assaultEndedAt = float.NegativeInfinity;

        public EnemyLocalFightBuilder(PlayerSlot owner, IPlayerRoster playerRoster, ForceCompositionBuilder forceBuilder,
            TeamAiPicture teamPicture, IEntityLocator entityLocator, EnemyGroupForces group, EnemyNearbyForces nearby,
            EnemyTargetFinder targets, Func<TeamId, EnemyTradeLedger> getTradeLedger)
        {
            _owner = owner;
            _playerRoster = playerRoster;
            _forceBuilder = forceBuilder;
            _teamPicture = teamPicture;
            _entityLocator = entityLocator;
            _group = group;
            _nearby = nearby;
            _targets = targets;
            _fight = new EnemyFightRecorder(getTradeLedger);
            _isHostileGone = IsHostileGone;
        }

        /// <summary>Where the last local rating was centered: <c>body</c>, <c>all</c> or <c>death</c> (telemetry).</summary>
        internal string LocalOriginSource { get; private set; } = "all";

        /// <summary>P1c F-c: the live local rating when the running fight began; NaN outside a fight.</summary>
        internal float FightStartRaw { get; private set; } = float.NaN;

        /// <summary>Group ships found destroyed by the last <see cref="BuildLocalForces"/> (shipLost telemetry).</summary>
        internal IReadOnlyList<(long Id, UnitTypeId Type)> LostShips => _lostShips;

        internal Vector3 LastDeathPosition
        {
            get => _lastDeathPosition;
            set => _lastDeathPosition = value;
        }

        internal float LastDeathTime
        {
            get => _lastDeathTime;
            set => _lastDeathTime = value;
        }

        /// <summary>
        /// Rates the local fight around the committed body (fallback: every group ship). A group ship that died in the
        /// last <see cref="DEATH_RERATE_SECONDS"/> inside that fight (between <see cref="DEATH_RERATE_MIN_DISTANCE"/> and
        /// <see cref="LOCAL_ENGAGEMENT_RADIUS"/> from the center) re-rates it at its last position; the worse rating wins,
        /// so a group losing ships never reads as having no local threat (W32). A straggler lost farther away is not the
        /// group's fight and leaves the rating alone (W61).
        /// </summary>
        internal Vector3 BuildLocalForces(IReadOnlyList<IShipEntity> ownShips, Vector3 fleetCenter, float now)
        {
            Vector3 origin = fleetCenter;
            LocalOriginSource = "all";
            _lostShips.Clear();
            if (_group.GroupScoped)
            {
                TrackGroupDeaths(ownShips, now);
                if (_group.CommittedBody != null && _group.CommittedBody.Count > 0)
                {
                    _committedBodySet.Clear();
                    for (int i = 0; i < _group.CommittedBody.Count; i++)
                    {
                        _committedBodySet.Add(_group.CommittedBody[i]);
                    }

                    _bodyPositions.Clear();
                    for (int i = 0; i < ownShips.Count; i++)
                    {
                        if (_committedBodySet.Contains(ownShips[i]))
                        {
                            _bodyPositions.Add(ToPoint(ownShips[i].WorldPosition));
                        }
                    }

                    if (_bodyPositions.Count > 0)
                    {
                        float x = 0f;
                        float z = 0f;
                        foreach (FormationPoint point in _bodyPositions)
                        {
                            x += point.X;
                            z += point.Z;
                        }
                        origin = ToVector(new FormationPoint(x / _bodyPositions.Count, z / _bodyPositions.Count));
                        LocalOriginSource = "body";
                    }
                }
            }
            // Review 2026-12-06: while a fight runs its center moves at most FIGHT_CENTER_STEP per rating toward the
            // body/all/death pick. The pick hopped ~600 between two clusters every 1–2 s (spectator 150246: 0.35 ↔ 1.14,
            // 217 of 483 rating changes were 2× jumps) and drove most failed pull-backs.
            if (_fightCenter.HasValue)
            {
                origin = Vector3.MoveTowards(_fightCenter.Value, origin, FIGHT_CENTER_STEP);
                _fightCenter = origin;
                LocalOriginSource = "fight";
            }
            // P4 (user 2026-12-06): the radii grow with the group's own spread, so a fleet strung out over the map counts
            // the hostiles at its far ships too (fixed 1000/2000 around the center missed them). Measured from the
            // stable fight center.
            float spread = GetSpreadExtra(ownShips, origin);
            _nearby.BuildHostilesNear(_group.LocalThreatForce, origin, LOCAL_ENGAGEMENT_RADIUS + spread);
            // P1c F-a (user 2026-12-05): once hostiles stand within the engagement radius, every known hostile within
            // FIGHT_RATING_RADIUS is in the fight. Battle 145834: a fleet just outside 1000 was not in the first rating
            // (4.96), and the group lost 20 of 22 ships in 30 s.
            if (!_group.LocalThreatForce.IsEmpty)
            {
                _nearby.BuildHostilesNear(_group.LocalThreatForce, origin, FIGHT_RATING_RADIUS + spread);
            }

            _nearby.BuildOwnNear(_group.LocalOwnForce, origin, LOCAL_ENGAGEMENT_RADIUS + spread);
            float deathDistance = EnemyZoneGeometry.PlanarDistance(origin, _lastDeathPosition);
            // P1c F-b: a group ship dying within FIGHT_RATING_RADIUS of the body re-rates the fight; only a straggler
            // lost farther away leaves it alone (W61).
            if (!_group.GroupScoped || now - _lastDeathTime > DEATH_RERATE_SECONDS ||
                deathDistance <= DEATH_RERATE_MIN_DISTANCE || deathDistance > FIGHT_RATING_RADIUS)
            {
                return origin;
            }

            _nearby.BuildHostilesNear(_deathThreatForce, _lastDeathPosition, LOCAL_ENGAGEMENT_RADIUS);
            if (_deathThreatForce.IsEmpty)
            {
                return origin;
            }

            _nearby.BuildOwnNear(_deathOwnForce, _lastDeathPosition, LOCAL_ENGAGEMENT_RADIUS);
            if (!_group.LocalThreatForce.IsEmpty && CombatMatchup.Advantage(_deathOwnForce, _deathThreatForce) >=
                CombatMatchup.Advantage(_group.LocalOwnForce, _group.LocalThreatForce))
            {
                return origin;
            }

            _group.LocalThreatForce.CopyFrom(_deathThreatForce);
            _group.LocalOwnForce.CopyFrom(_deathOwnForce);
            LocalOriginSource = "death";
            return _lastDeathPosition;
        }

        /// <summary>
        /// P4: how far the group's farthest live ship stands from <paramref name="origin"/>, capped at
        /// <see cref="MAX_SPREAD_EXTRA"/>; added to the local fight radii.
        /// </summary>
        internal static float GetSpreadExtra(IReadOnlyList<IShipEntity> ownShips, Vector3 origin)
        {
            float farthest = 0f;
            for (int i = 0; i < ownShips.Count; i++)
            {
                farthest = Math.Max(farthest, EnemyZoneGeometry.PlanarDistance(ownShips[i].WorldPosition, origin));
            }

            return Math.Min(farthest, MAX_SPREAD_EXTRA);
        }

        /// <summary>
        /// W67: feeds this group's fight into the trade ledgers. A fight starts when hostiles stand within
        /// <see cref="LOCAL_ENGAGEMENT_RADIUS"/> of <paramref name="origin"/>: the losses predicted at
        /// <paramref name="advantage"/> for the group's ships there and the hostile ships there go to the ledger of the
        /// local threat's team (else the first hostile team there), again every
        /// <see cref="FIGHT_START_MAX_AGE_SECONDS"/> while it lasts. Hostile ships seen in the fight count once destroyed.
        /// </summary>
        internal void RecordFight(IReadOnlyList<IShipEntity> ownShips, Vector3 origin, float advantage, float now)
        {
            float ownValue = 0f;
            for (int i = 0; i < ownShips.Count; i++)
            {
                if (EnemyZoneGeometry.PlanarDistance(ownShips[i].WorldPosition, origin) <= LOCAL_ENGAGEMENT_RADIUS &&
                    _groupShipTypes.TryGetValue(ownShips[i].EntityId, out UnitTypeId type))
                {
                    ownValue += _forceBuilder.GetProfile(type).Price;
                }
            }

            float hostileValue = 0f;
            PlayerId hostileOwner = PlayerId.None;
            IReadOnlyList<HostileSighting> sightings = _teamPicture.ConfidentSightings;
            for (int i = 0; i < sightings.Count; i++)
            {
                HostileSighting sighting = sightings[i];
                if (!sighting.UnitTypeId.IsShip || !_playerRoster.IsHostile(_owner.Id, sighting.Owner) ||
                    EnemyZoneGeometry.PlanarDistance(ToVector(sighting.Position), origin) > LOCAL_ENGAGEMENT_RADIUS)
                {
                    continue;
                }

                hostileValue += _forceBuilder.GetProfile(sighting.UnitTypeId).Price;
                if (hostileOwner.IsNone)
                {
                    hostileOwner = sighting.Owner;
                }
            }
            if (_targets.LocalThreat != null && _playerRoster.IsHostile(_owner.Id, _targets.LocalThreat.Owner))
            {
                hostileOwner = _targets.LocalThreat.Owner;
            }

            _lastOwnValue = ownValue;
            _lastHostileValue = hostileValue;
            bool inFight = !hostileOwner.IsNone;
            _fight.Update(now, inFight, inFight ? _playerRoster.Get(hostileOwner).Team : default, advantage, ownValue,
                hostileValue, _isHostileGone);
            if (!_fight.IsActive)
            {
                return;
            }

            for (int i = 0; i < sightings.Count; i++)
            {
                HostileSighting sighting = sightings[i];
                if (!sighting.UnitTypeId.IsShip || !_playerRoster.IsHostile(_owner.Id, sighting.Owner) ||
                    EnemyZoneGeometry.PlanarDistance(ToVector(sighting.Position), origin) > LOCAL_ENGAGEMENT_RADIUS)
                {
                    continue;
                }

                _fight.TrackHostile(sighting.EntityId, _playerRoster.Get(sighting.Owner).Team,
                    _forceBuilder.GetProfile(sighting.UnitTypeId).Price);
            }
        }

        /// <summary>
        /// P1c: notes the group's live local rating <paramref name="raw"/>. A fight starts when hostiles stand in the
        /// local threat force and ends when none are left; <see cref="FightStartRaw"/> keeps the rating at its start and
        /// is taken again once it is <see cref="FIGHT_START_MAX_AGE_SECONDS"/> old.
        /// One <c>localRating</c> row at the start, at each restart, on each change to at least twice or at most half the
        /// last reported rating, and at the end.
        /// </summary>
        internal void NoteRating(float raw, Vector3 origin, float now)
        {
            bool inFight = _group.GroupScoped && !_group.LocalThreatForce.IsEmpty;
            if (!inFight)
            {
                if (!float.IsNaN(FightStartRaw))
                {
                    RecordRating("end", raw, origin, now);
                }

                FightStartRaw = float.NaN;
                _fightStartedAt = float.NaN;
                _lastReportedRaw = float.NaN;
                _fightCenter = null;
                return;
            }
            if (!_fightCenter.HasValue)
            {
                _fightCenter = origin;
            }

            if (float.IsNaN(FightStartRaw))
            {
                FightStartRaw = raw;
                _fightStartedAt = now;
                _lastReportedRaw = raw;
                RecordRating("start", raw, origin, now);
                return;
            }
            if (now - _fightStartedAt >= FIGHT_START_MAX_AGE_SECONDS)
            {
                FightStartRaw = raw;
                _fightStartedAt = now;
                _lastReportedRaw = raw;
                RecordRating("restart", raw, origin, now);
                return;
            }
            if (raw < _lastReportedRaw * EnemyStrategicDecisionModel.LOSING_FIGHT_DROP &&
                raw * EnemyStrategicDecisionModel.LOSING_FIGHT_DROP > _lastReportedRaw)
            {
                return;
            }

            _lastReportedRaw = raw;
            RecordRating("change", raw, origin, now);
        }

        /// <summary>
        /// Notes whether the group's committed decision assaults a base. A new assault restarts the fight
        /// (<see cref="RestartFight"/>) unless the group's last assault ended at most
        /// <see cref="ASSAULT_REENTRY_SECONDS"/> ago: battle 20261208_162443, Player3's main force left its assault for a
        /// hunt and a hold and re-entered it 41 s later; the restart set the start to the live 0.89, so the losing line
        /// fell from 0.78 to 0.45. True when this call restarted the fight.
        /// </summary>
        internal bool NoteAssault(bool assaulting, float now)
        {
            bool restarts = assaulting && !_assaulting && now - _assaultEndedAt > ASSAULT_REENTRY_SECONDS;
            if (restarts)
            {
                RestartFight();
            }
            if (_assaulting && !assaulting)
            {
                _assaultEndedAt = now;
            }

            _assaulting = assaulting;
            return restarts;
        }

        /// <summary>
        /// A new assault rates its fight from its own start: the next <see cref="NoteRating"/> sets
        /// <see cref="FightStartRaw"/> again. Battle 20261206_181755: one "fight" ran 1,100 s on a start rating of 2.11,
        /// so every later assault that dipped below even counted as lost.
        /// </summary>
        private void RestartFight()
        {
            FightStartRaw = float.NaN;
            _fightStartedAt = float.NaN;
            _lastReportedRaw = float.NaN;
        }

        private void RecordRating(string kind, float raw, Vector3 origin, float now)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            float uncounted = -1f;
            float oldest = 0f;
            float searchRadius = FIGHT_RATING_RADIUS + LOCAL_ENGAGEMENT_RADIUS;
            IReadOnlyList<HostileSighting> sightings = _teamPicture.ConfidentSightings;
            for (int i = 0; i < sightings.Count; i++)
            {
                HostileSighting sighting = sightings[i];
                if (!sighting.UnitTypeId.IsShip || !_playerRoster.IsHostile(_owner.Id, sighting.Owner))
                {
                    continue;
                }

                float distance = EnemyZoneGeometry.PlanarDistance(ToVector(sighting.Position), origin);
                if (distance <= FIGHT_RATING_RADIUS)
                {
                    oldest = Mathf.Max(oldest, now - sighting.SeenAt);
                }
                else if (distance <= searchRadius && (uncounted < 0f || distance < uncounted))
                {
                    uncounted = distance;
                }
            }
            string ledgerFields = string.Empty;
            if (kind is "start" or "restart" && _fight.IsActive)
            {
                EnemyTradeLedger ledger = _fight.Ledger;
                (float predictedOwn, float predictedHostile, float actualOwn, float actualHostile) = ledger.GetRecords(now);
                ledgerFields = FormattableString.Invariant(
                    $"; tradeCorrection={ledger.GetCorrection(now):F2}; predictedOwn={predictedOwn:F0}; predictedHostile={predictedHostile:F0}; actualOwn={actualOwn:F0}; actualHostile={actualHostile:F0}");
            }
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "localRating", FormattableString.Invariant(
                $"group={_group.GroupId}; event={kind}; raw={raw:F3}; startRaw={FightStartRaw:F3}; own={_group.LocalOwnForce.UnitCount}/{_lastOwnValue:F0}; hostile={_group.LocalThreatForce.UnitCount}/{_lastHostileValue:F0}; origin={LocalOriginSource}; bodyCount={(_group.CommittedBody == null ? 0 : _group.CommittedBody.Count)}; at=({origin.x:F0} {origin.z:F0}); uncountedNearest={uncounted:F0}; oldestSightingAge={oldest:F1}; fightSeconds={(float.IsNaN(_fightStartedAt) ? 0f : now - _fightStartedAt):F1}{ledgerFields}"));
#endif
        }

        /// <summary>
        /// Notes the group's ships that died since the last build: the latest death spot for the local re-rate, and
        /// each lost ship's price for the running fight's trade record (W67).
        /// </summary>
        private void TrackGroupDeaths(IReadOnlyList<IShipEntity> ownShips, float now)
        {
            _goneShipIds.Clear();
            foreach (long id in _lastShipPositions.Keys)
            {
                if (!_group.OwnShipIds.Contains(id))
                {
                    _goneShipIds.Add(id);
                }
            }

            foreach (long id in _goneShipIds)
            {
                // Counted once per team: a group that lost track of a ship (parked, moved) does not count it again.
                if ((!_entityLocator.TryGetEntity(id, out IEntity entity) || entity.Status.IsDestroyed) &&
                    _teamPicture.ClaimLoss(id))
                {
                    _lastDeathPosition = _lastShipPositions[id];
                    _lastDeathTime = now;
                    _fight.RecordOwnLoss(_forceBuilder.GetProfile(_groupShipTypes[id]).Price, now);
                    _lostShips.Add((id, _groupShipTypes[id]));
                }
                _lastShipPositions.Remove(id);
                _groupShipTypes.Remove(id);
            }
            for (int i = 0; i < ownShips.Count; i++)
            {
                IShipEntity ship = ownShips[i];
                _lastShipPositions[ship.EntityId] = ship.WorldPosition;
                if (!_groupShipTypes.ContainsKey(ship.EntityId) &&
                    _entityLocator.TryGetEntity(ship.EntityId, out IEntity entity))
                {
                    _groupShipTypes.Add(ship.EntityId, entity.GetFacade<IUnitTypeFacade>().UnitTypeId);
                }
            }
        }

        private bool IsHostileGone(long entityId) =>
            !_entityLocator.TryGetEntity(entityId, out IEntity entity) || entity.Status.IsDestroyed;

    }
}
