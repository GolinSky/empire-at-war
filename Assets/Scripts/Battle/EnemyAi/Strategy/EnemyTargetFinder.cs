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
using UnityEngine;
using GameEntity = EmpireAtWar.Battle.Entities.IEntity;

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

        private readonly PlayerSlot _owner;
        private readonly IPlayerRoster _playerRoster;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly TeamAiPicture _teamPicture;
        private readonly HostileIntelModel _intel;
        private readonly IVisionService _vision;
        private readonly IEntityLocator _entityLocator;
        private readonly EnemyGroupForces _group;
        private readonly EnemyRouteSafety _routeSafety;

        public EnemyTargetFinder(PlayerSlot owner, IPlayerRoster playerRoster, AiWorldSnapshot worldSnapshot,
            TeamAiPicture teamPicture, HostileIntelModel intel, IVisionService vision, IEntityLocator entityLocator,
            EnemyGroupForces group, EnemyRouteSafety routeSafety)
        {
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
        internal GameEntity LocalThreat { get; set; }
        internal GameEntity RaidTarget { get; set; }
        internal GameEntity FleetTarget { get; set; }

        /// <summary>Cached <see cref="IsNearHostileBase"/> for the zone collector.</summary>
        internal Func<Vector3, bool> IsNearHostileBaseCheck { get; }

        /// <summary>
        /// The closest visible hostile within <see cref="LOCAL_ENGAGEMENT_RADIUS"/>; ships win over squadrons.
        /// The previous pick stays while visible in range and no ship replaces a squadron pick.
        /// </summary>
        internal GameEntity FindLocalThreat(Vector3 origin, float now)
        {
            GameEntity closest = null;
            bool closestIsShip = false;
            bool keepsPrevious = false;
            bool previousIsShip = false;
            float closestDistance = float.MaxValue;
            float radiusSquared = LOCAL_ENGAGEMENT_RADIUS * LOCAL_ENGAGEMENT_RADIUS;
            bool insideHostileBase = IsNearHostileBase(origin);
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                Vector3 position = ToVector(sighting.Position);
                if (!insideHostileBase && IsNearHostileBase(position)) continue;
                Vector3 offset = position - origin;
                offset.y = 0f;
                float distance = offset.sqrMagnitude;
                float score = GetTargetScore(origin, ToVector(sighting.Position));
                bool isShip = sighting.UnitTypeId.IsShip;
                if (!_entityLocator.TryGetEntity(sighting.EntityId, out GameEntity entity) ||
                    entity.Status.IsDestroyed || !entity.Status.HasUnits || entity.IsCloaked() ||
                    !_vision.IsVisible(_owner.Id, entity))
                {
                    continue;
                }

                if (ReferenceEquals(entity, LocalThreat) && distance <= radiusSquared &&
                    _intel.GetConfidence(sighting, now) > 0f)
                {
                    keepsPrevious = _routeSafety.GetIonCost(ToVector(sighting.Position)) == 0f;
                    previousIsShip = isShip;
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

            return keepsPrevious && (previousIsShip || !closestIsShip) ? LocalThreat : closest;
        }

        internal GameEntity FindLastStandTarget(Vector3 origin, float now)
        {
            GameEntity weakest = null;
            float durability = float.PositiveInfinity;
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (!sighting.UnitTypeId.IsShip || !_playerRoster.IsHostile(_owner.Id, sighting.Owner) ||
                    _intel.GetConfidence(sighting, now) <= 0f ||
                    EnemyZoneGeometry.PlanarDistance(origin, ToVector(sighting.Position)) > LOCAL_ENGAGEMENT_RADIUS ||
                    !_entityLocator.TryGetEntity(sighting.EntityId, out GameEntity entity) ||
                    entity.Status.IsDestroyed || entity.IsCloaked() || !_vision.IsVisible(_owner.Id, entity)) continue;
                IHealthModelObserver health = entity.Health();
                float remaining = health.Hull + health.Shields;
                if (remaining >= durability ||
                    CombatMatchup.TimeToDestroyTarget(_group.LocalOwnForce, health.ShipClass, health.Hull, health.Shields,
                        null) >= CombatMatchup.MAX_TIME) continue;
                durability = remaining;
                weakest = entity;
            }
            if (weakest != null) return weakest;

            GameEntity mine = null;
            float distance = LOCAL_ENGAGEMENT_RADIUS;
            foreach (AiWorldSnapshot.Entry entry in _worldSnapshot.RaidStructures)
            {
                if (!entry.IsMiningFacility || !_playerRoster.IsHostile(_owner.Id, entry.Owner) ||
                    entry.Entity.Status.IsDestroyed || !_vision.IsVisible(_owner.Id, entry.Entity)) continue;
                float candidate = EnemyZoneGeometry.PlanarDistance(origin, entry.Position);
                if (candidate > distance) continue;
                distance = candidate;
                mine = entry.Entity;
            }
            return mine;
        }

        /// <summary>
        /// The closest visible hostile structure (not a base), with no known hostile ship within
        /// <see cref="LOCAL_ENGAGEMENT_RADIUS"/> of it.
        /// </summary>
        internal GameEntity FindRaidTarget(Vector3 origin, float now)
        {
            _teamPicture.EnsureRefreshed(now);
            GameEntity closest = null;
            bool closestIsMine = false;
            bool keepsPrevious = false;
            float closestDistance = float.MaxValue;
            IReadOnlyList<AiWorldSnapshot.Entry> raidStructures = _worldSnapshot.RaidStructures;
            for (int i = 0; i < raidStructures.Count; i++)
            {
                AiWorldSnapshot.Entry entry = raidStructures[i];
                if (!_playerRoster.IsHostile(_owner.Id, entry.Owner) || entry.Entity.Status.IsDestroyed)
                {
                    continue;
                }

                Vector3 position = entry.Position;
                bool isMine = entry.IsMiningFacility;
                if (!_vision.IsVisible(_owner.Id, entry.Entity))
                {
                    if (!isMine || !_intel.TryGetMine(entry.Id, out HostileSighting known) ||
                        known.Owner != entry.Owner) continue;
                    position = ToVector(known.Position);
                }
                if (IsNearHostileBase(position) || _routeSafety.IsDefended(entry.Id, position, now)) continue;
                if (ReferenceEquals(entry.Entity, RaidTarget) && _routeSafety.GetIonCost(position) == 0f)
                    keepsPrevious = true;
                float distance = GetTargetScore(origin, position);
                // A target the hostile fleet reaches before this one is a race the raid loses.
                if (HostileReachesFirst(origin, position, now)) distance *= RAID_CONTESTED_SCORE_FACTOR;
                if (closest != null && (closestIsMine && !isMine ||
                    closestIsMine == isMine && distance >= closestDistance))
                {
                    continue;
                }

                closest = entry.Entity;
                closestIsMine = isMine;
                closestDistance = distance;
            }

            // Preserve an existing raid unless a mining target becomes available.
            return keepsPrevious && (!closestIsMine || RaidTarget.TryGetFacade(out IMiningFacilityFacade _))
                ? RaidTarget : closest;
        }

        /// <summary>
        /// The team's shared focus while it keeps a living station; otherwise the hostile player whose living station
        /// is closest to <paramref name="home"/>; once every hostile station is gone, the owner of the closest hostile ship.
        /// </summary>
        internal PlayerId FindFocusEnemy(Vector3 home)
        {
            PlayerId self = _owner.Id;
            GameEntity closestStation = FindClosestEntity(SpaceStationRoles.IsPlayerBase,
                owner => _playerRoster.IsHostile(self, owner),
                home);
            PlayerId focus;
            if (closestStation == null)
            {
                GameEntity closestShip = FindClosestKnownShip(home, BattleClock.CurrentElapsed);
                focus = closestShip != null ? closestShip.Owner : PlayerId.None;
            }
            else
            {
                // Allies keep the team's focus while that enemy still has a living station.
                PlayerId shared = _teamPicture.Cooperation.FocusEnemy;
                if (!shared.IsNone && shared != closestStation.Owner && _playerRoster.IsHostile(self, shared) &&
                    FindClosestEntity(SpaceStationRoles.IsPlayerBase, owner => owner == shared, home) != null)
                    return shared;
                focus = closestStation.Owner;
            }

            _teamPicture.Cooperation.FocusEnemy = focus;
            return focus;
        }

        /// <summary>Retains a visible, safe fleet target; otherwise chooses the nearest known ship.</summary>
        internal GameEntity FindClosestKnownShip(Vector3 origin, float now)
        {
            _teamPicture.EnsureRefreshed(now);
            GameEntity closest = null;
            bool keepsPrevious = false;
            float closestDistance = float.MaxValue;
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (!sighting.UnitTypeId.IsShip ||
                    _intel.GetConfidence(sighting, now) <= 0f ||
                    !_entityLocator.TryGetEntity(sighting.EntityId, out GameEntity entity) ||
                    entity.Status.IsDestroyed || !entity.Status.HasUnits ||
                    entity.IsCloaked() ||
                    !_vision.IsVisible(_owner.Id, entity))
                {
                    continue;
                }

                if (ReferenceEquals(entity, FleetTarget) && _routeSafety.GetIonCost(ToVector(sighting.Position)) == 0f)
                    keepsPrevious = true;
                float distance = GetTargetScore(origin, ToVector(sighting.Position));
                if (distance < closestDistance)
                {
                    closest = entity;
                    closestDistance = distance;
                }
            }

            return keepsPrevious ? FleetTarget : closest;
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
        internal GameEntity FindAssaultTarget(GameEntity station, Vector3 origin, float now)
        {
            Vector3 stationPosition = station.GetFacade<IEntityTransformFacade>().Transform.position;
            // N2: only a fight on the way: a threat farther from the station than the fleet pinned an ally
            // assault at another base for minutes (2026-11-26).
            if (LocalThreat != null && LocalThreat.TryGetFacade(out IUnitTypeFacade threatType) &&
                threatType.UnitTypeId.IsShip &&
                EnemyZoneGeometry.PlanarDistance(LocalThreat.GetFacade<IEntityTransformFacade>().Transform.position, stationPosition) <=
                EnemyZoneGeometry.PlanarDistance(origin, stationPosition)) return LocalThreat;
            GameEntity best = null;
            float bestDistance = float.PositiveInfinity;
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                Vector3 position = ToVector(sighting.Position);
                if (!sighting.UnitTypeId.IsShip || !_playerRoster.IsHostile(_owner.Id, sighting.Owner) ||
                    EnemyZoneGeometry.PlanarDistance(position, stationPosition) > BASE_EXCLUSION_MARGIN ||
                    _intel.GetConfidence(sighting, now) <= 0f) continue;
                float distance = EnemyZoneGeometry.PlanarDistance(origin, position);
                if (distance >= bestDistance ||
                    !_entityLocator.TryGetEntity(sighting.EntityId, out GameEntity entity) ||
                    entity.Status.IsDestroyed || entity.IsCloaked()) continue;
                best = entity;
                bestDistance = distance;
            }
            if (best != null) return best;
            IReadOnlyList<AiWorldSnapshot.Entry> structures = _worldSnapshot.RaidStructures;
            for (int i = 0; i < structures.Count; i++)
            {
                AiWorldSnapshot.Entry entry = structures[i];
                if (!_playerRoster.IsHostile(_owner.Id, entry.Owner) || entry.Entity.Status.IsDestroyed ||
                    EnemyZoneGeometry.PlanarDistance(entry.Position, stationPosition) > BASE_EXCLUSION_MARGIN ||
                    !entry.Entity.TryGetFacade(out IStructureKindFacade structure) ||
                    structure.Kind != StructureKind.DefendPlatform || !_vision.IsVisible(_owner.Id, entry.Entity)) continue;
                float distance = EnemyZoneGeometry.PlanarDistance(origin, entry.Position);
                if (distance >= bestDistance) continue;
                best = entry.Entity;
                bestDistance = distance;
            }
            return best ?? station;
        }

        /// <summary>The known, visible hostile ship within <see cref="LOCAL_ENGAGEMENT_RADIUS"/> of the station nearest it.</summary>
        internal GameEntity FindStationAttacker(Vector3 station, float now, out float distance)
        {
            GameEntity nearest = null;
            distance = float.PositiveInfinity;
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (!sighting.UnitTypeId.IsShip || !_playerRoster.IsHostile(_owner.Id, sighting.Owner) ||
                    _intel.GetConfidence(sighting, now) <= 0f) continue;
                float candidate = EnemyZoneGeometry.PlanarDistance(station, ToVector(sighting.Position));
                if (candidate > LOCAL_ENGAGEMENT_RADIUS || candidate >= distance ||
                    !_entityLocator.TryGetEntity(sighting.EntityId, out GameEntity entity) ||
                    entity.Status.IsDestroyed || entity.IsCloaked() || !_vision.IsVisible(_owner.Id, entity)) continue;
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
                if (_playerRoster.IsHostile(_owner.Id, bases[i].Owner) &&
                    EnemyZoneGeometry.PlanarDistance(position, bases[i].Position) <= BASE_EXCLUSION_MARGIN)
                    return true;
            return false;
        }

        internal GameEntity FindClosestEntity(Predicate<GameEntity> hasRole, Predicate<PlayerId> includeOwner, Vector3 origin)
        {
            GameEntity closest = null;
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
                    continue;
                float distance = EnemyZoneGeometry.PlanarDistance(position, ToVector(sighting.Position));
                if (distance <= RAID_CONTEST_RADIUS && distance < ownDistance) return true;
            }
            return false;
        }

        private float GetTargetScore(Vector3 origin, Vector3 position)
        {
            return (position - origin).sqrMagnitude * (1f + _group.IonRiskWeight * _routeSafety.GetIonCost(position));
        }

    }
}
