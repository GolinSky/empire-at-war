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
using GameEntity = EmpireAtWar.Battle.Entities.IEntity;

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
        /// <summary>Death this close to the body centre is already inside its local rating.</summary>
        private const float DEATH_RERATE_MIN_DISTANCE = 200f;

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
        private Vector3 _lastDeathPosition;
        private float _lastDeathTime = float.NegativeInfinity;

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

        /// <summary>Where the last local rating was centred: <c>body</c>, <c>all</c> or <c>death</c> (telemetry).</summary>
        internal string LocalOriginSource { get; private set; } = "all";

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
        /// <see cref="LOCAL_ENGAGEMENT_RADIUS"/> from the centre) re-rates it at its last position; the worse rating wins,
        /// so a group losing ships never reads as having no local threat (W32). A straggler lost farther away is not the
        /// group's fight and leaves the rating alone (W61).
        /// </summary>
        internal Vector3 BuildLocalForces(IReadOnlyList<IShipEntity> ownShips, Vector3 fleetCenter, float now)
        {
            Vector3 origin = fleetCenter;
            LocalOriginSource = "all";
            if (_group.GroupScoped)
            {
                TrackGroupDeaths(ownShips, now);
                if (_group.CommittedBody != null && _group.CommittedBody.Count > 0)
                {
                    _committedBodySet.Clear();
                    for (int i = 0; i < _group.CommittedBody.Count; i++) _committedBodySet.Add(_group.CommittedBody[i]);
                    _bodyPositions.Clear();
                    for (int i = 0; i < ownShips.Count; i++)
                        if (_committedBodySet.Contains(ownShips[i]))
                            _bodyPositions.Add(ToPoint(ownShips[i].WorldPosition));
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
            _nearby.BuildHostilesNear(_group.LocalThreatForce, origin, LOCAL_ENGAGEMENT_RADIUS);
            _nearby.BuildOwnNear(_group.LocalOwnForce, origin, LOCAL_ENGAGEMENT_RADIUS);
            float deathDistance = PlanarDistance(origin, _lastDeathPosition);
            if (!_group.GroupScoped || now - _lastDeathTime > DEATH_RERATE_SECONDS ||
                deathDistance <= DEATH_RERATE_MIN_DISTANCE || deathDistance > LOCAL_ENGAGEMENT_RADIUS) return origin;
            _nearby.BuildHostilesNear(_deathThreatForce, _lastDeathPosition, LOCAL_ENGAGEMENT_RADIUS);
            if (_deathThreatForce.IsEmpty) return origin;
            _nearby.BuildOwnNear(_deathOwnForce, _lastDeathPosition, LOCAL_ENGAGEMENT_RADIUS);
            if (!_group.LocalThreatForce.IsEmpty && CombatMatchup.Advantage(_deathOwnForce, _deathThreatForce) >=
                CombatMatchup.Advantage(_group.LocalOwnForce, _group.LocalThreatForce)) return origin;
            _group.LocalThreatForce.CopyFrom(_deathThreatForce);
            _group.LocalOwnForce.CopyFrom(_deathOwnForce);
            LocalOriginSource = "death";
            return _lastDeathPosition;
        }

        /// <summary>
        /// W67: feeds this group's fight into the trade ledgers. A fight starts when hostiles stand within
        /// <see cref="LOCAL_ENGAGEMENT_RADIUS"/> of <paramref name="origin"/>: the losses predicted at
        /// <paramref name="advantage"/> for the group's ships there and the hostile ships there go to the ledger of the
        /// local threat's team (else the first hostile team there). Hostile ships seen in the fight count once destroyed.
        /// </summary>
        internal void RecordFight(IReadOnlyList<IShipEntity> ownShips, Vector3 origin, float advantage, float now)
        {
            float ownValue = 0f;
            for (int i = 0; i < ownShips.Count; i++)
                if (PlanarDistance(ownShips[i].WorldPosition, origin) <= LOCAL_ENGAGEMENT_RADIUS &&
                    _groupShipTypes.TryGetValue(ownShips[i].EntityId, out UnitTypeId type))
                    ownValue += _forceBuilder.GetProfile(type).Price;
            float hostileValue = 0f;
            PlayerId hostileOwner = PlayerId.None;
            IReadOnlyList<HostileSighting> sightings = _teamPicture.ConfidentSightings;
            for (int i = 0; i < sightings.Count; i++)
            {
                HostileSighting sighting = sightings[i];
                if (!sighting.UnitTypeId.IsShip || !_playerRoster.IsHostile(_owner.Id, sighting.Owner) ||
                    PlanarDistance(ToVector(sighting.Position), origin) > LOCAL_ENGAGEMENT_RADIUS) continue;
                hostileValue += _forceBuilder.GetProfile(sighting.UnitTypeId).Price;
                if (hostileOwner.IsNone) hostileOwner = sighting.Owner;
            }
            if (_targets.LocalThreat != null && _playerRoster.IsHostile(_owner.Id, _targets.LocalThreat.Owner))
                hostileOwner = _targets.LocalThreat.Owner;
            bool inFight = !hostileOwner.IsNone;
            _fight.Update(now, inFight, inFight ? _playerRoster.Get(hostileOwner).Team : default, advantage, ownValue,
                hostileValue, _isHostileGone);
            if (!_fight.IsActive) return;
            for (int i = 0; i < sightings.Count; i++)
            {
                HostileSighting sighting = sightings[i];
                if (!sighting.UnitTypeId.IsShip || !_playerRoster.IsHostile(_owner.Id, sighting.Owner) ||
                    PlanarDistance(ToVector(sighting.Position), origin) > LOCAL_ENGAGEMENT_RADIUS) continue;
                _fight.TrackHostile(sighting.EntityId, _playerRoster.Get(sighting.Owner).Team,
                    _forceBuilder.GetProfile(sighting.UnitTypeId).Price);
            }
        }

        /// <summary>
        /// Notes the group's ships that died since the last build: the latest death spot for the local re-rate, and
        /// each lost ship's price for the running fight's trade record (W67).
        /// </summary>
        private void TrackGroupDeaths(IReadOnlyList<IShipEntity> ownShips, float now)
        {
            _goneShipIds.Clear();
            foreach (long id in _lastShipPositions.Keys)
                if (!_group.OwnShipIds.Contains(id)) _goneShipIds.Add(id);
            foreach (long id in _goneShipIds)
            {
                if (!_entityLocator.TryGetEntity(id, out GameEntity entity) || entity.Status.IsDestroyed)
                {
                    _lastDeathPosition = _lastShipPositions[id];
                    _lastDeathTime = now;
                    _fight.RecordOwnLoss(_forceBuilder.GetProfile(_groupShipTypes[id]).Price, now);
                }
                _lastShipPositions.Remove(id);
                _groupShipTypes.Remove(id);
            }
            for (int i = 0; i < ownShips.Count; i++)
            {
                IShipEntity ship = ownShips[i];
                _lastShipPositions[ship.EntityId] = ship.WorldPosition;
                if (!_groupShipTypes.ContainsKey(ship.EntityId) &&
                    _entityLocator.TryGetEntity(ship.EntityId, out GameEntity entity))
                    _groupShipTypes.Add(ship.EntityId, entity.GetFacade<IUnitTypeFacade>().UnitTypeId);
            }
        }

        private bool IsHostileGone(long entityId) =>
            !_entityLocator.TryGetEntity(entityId, out GameEntity entity) || entity.Status.IsDestroyed;

        // W7: copy of EnemyStrategicContextBuilder.PlanarDistance.
        private static float PlanarDistance(Vector3 a, Vector3 b)
        {
            Vector3 offset = a - b;
            offset.y = 0f;
            return offset.magnitude;
        }
    }
}
