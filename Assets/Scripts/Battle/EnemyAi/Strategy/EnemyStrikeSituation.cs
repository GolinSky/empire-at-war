using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using static EmpireAtWar.Battle.Navigation.FormationConversion;
using System.Collections.Generic;
using UnityEngine;
using GameEntity = EmpireAtWar.Battle.Entities.IEntity;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// What a hit-and-run cycle asks about the battle around its group, answered from the last build of the group's
    /// context builder: strike target, fallback points, hostile repairs and defenses.
    /// </summary>
    internal sealed class EnemyStrikeSituation : IEnemyStrikeSituation
    {
        private const float LOCAL_ENGAGEMENT_RADIUS = EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS;
        /// <summary>A known hostile ship this close to a safe point reaches it: the common ship weapon range.</summary>
        private const float FALLBACK_HOSTILE_REACH = 500f;
        /// <summary>Strike ships gather this share of the repair radius away from a repairer.</summary>
        private const float REPAIRER_STANDOFF_FRACTION = 0.5f;
        private static readonly float[] STATION_COVER_ANGLES = { 0f, 20f, -20f, 40f, -40f };

        private readonly PlayerSlot _owner;
        private readonly IPlayerRoster _playerRoster;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly TeamAiPicture _teamPicture;
        private readonly HostileIntelModel _intel;
        private readonly IVisionService _vision;
        private readonly IEntityLocator _entityLocator;
        private readonly ForceCompositionBuilder _forceBuilder;
        private readonly IShipNavigationService _navigation;
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly EnemyZoneObjectiveCollector _zoneObjectives;
        private readonly IPlayerRegistry _playerRegistry;
        private readonly EnemyGroupForces _group;
        private readonly EnemyNearbyForces _nearby;
        private readonly EnemyRouteSafety _routeSafety;
        private readonly ForceComposition _strikeScratchForce = new ForceComposition();
        private readonly List<EnemyStrikeFallbackCandidate> _fallbackCandidates = new List<EnemyStrikeFallbackCandidate>();
        private readonly List<Vector3> _fallbackPoints = new List<Vector3>();

        public EnemyStrikeSituation(PlayerSlot owner, IPlayerRoster playerRoster, AiWorldSnapshot worldSnapshot,
            TeamAiPicture teamPicture, HostileIntelModel intel, IVisionService vision, IEntityLocator entityLocator,
            ForceCompositionBuilder forceBuilder, IShipNavigationService navigation,
            EnemyStationPressureTracker stationPressure, EnemyZoneObjectiveCollector zoneObjectives,
            IPlayerRegistry playerRegistry, EnemyGroupForces group, EnemyNearbyForces nearby, EnemyRouteSafety routeSafety)
        {
            _owner = owner;
            _playerRoster = playerRoster;
            _worldSnapshot = worldSnapshot;
            _teamPicture = teamPicture;
            _intel = intel;
            _vision = vision;
            _entityLocator = entityLocator;
            _forceBuilder = forceBuilder;
            _navigation = navigation;
            _stationPressure = stationPressure;
            _zoneObjectives = zoneObjectives;
            _playerRegistry = playerRegistry;
            _group = group;
            _nearby = nearby;
            _routeSafety = routeSafety;
        }

        public GameEntity FindStrikeTarget(GameEntity previous)
        {
            float now = BattleClock.CurrentElapsed;
            GameEntity closest = null;
            float closestDistance = LOCAL_ENGAGEMENT_RADIUS;
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (!sighting.UnitTypeId.IsShip || !_playerRoster.IsHostile(_owner.Id, sighting.Owner) ||
                    _intel.GetConfidence(sighting, now) <= 0f ||
                    !_entityLocator.TryGetEntity(sighting.EntityId, out GameEntity entity) ||
                    entity.Status.IsDestroyed || entity.IsCloaked() ||
                    !EnemyStrikeRules.IsStrikeTargetClass(entity.Status.ShipClass))
                {
                    continue;
                }
                // The struck ship stays the target while it lives and is known, also out of sight and out of range.
                if (ReferenceEquals(entity, previous))
                {
                    closest = entity;
                    break;
                }
                float distance = EnemyZoneGeometry.PlanarDistance(_group.LocalOrigin, ToVector(sighting.Position));
                if (distance > closestDistance || !_vision.IsVisible(_owner.Id, entity))
                {
                    continue;
                }

                closest = entity;
                closestDistance = distance;
            }
            _group.AddTargetForce(closest, now);
            return closest;
        }

        public UnitCombatProfile GetProfile(GameEntity unit) =>
            _forceBuilder.GetProfile(unit.GetFacade<IUnitTypeFacade>().UnitTypeId);

        public bool TryFindStrikeFallbackPoint(Vector3 origin, GameEntity target, float shipRadius, out Vector3 point,
            out EnemyStrikeFallbackKind kind)
        {
            _fallbackCandidates.Clear();
            _fallbackPoints.Clear();
            AddRepairerFallback(origin, target);
            AddStationFallback(origin, target, shipRadius);
            if (_group.MainBodyPoint is Vector3 mainBody)
            {
                AddFallback(EnemyStrikeFallbackKind.MainBody, origin, mainBody, target);
            }
            // FindWithdrawPoint already rejects a way back that is cut off.
            if (_routeSafety.FindWithdrawPoint(origin, _group.Home) is Vector3 heldZone)
            {
                _fallbackCandidates.Add(new EnemyStrikeFallbackCandidate(EnemyStrikeFallbackKind.HeldZone, false,
                    IsInHostileReach(heldZone, target)));
                _fallbackPoints.Add(heldZone);
            }
            int selected = EnemyStrikeFallbackRules.Select(_fallbackCandidates,
                _stationPressure.HasPressure && _group.BuiltOwnBase != null);
            point = selected < 0 ? default : _fallbackPoints[selected];
            kind = selected < 0 ? default : _fallbackCandidates[selected].Kind;
            return selected >= 0;
        }

        public bool CanTargetReach(GameEntity target, Vector3 point)
        {
            float reach = target.GetFacade<IUnitCombatObserverFacade>().WeaponRange +
                target.GetFacade<INavigationFootprintFacade>().NavigationRadius;
            return EnemyZoneGeometry.PlanarDistance(target.GetFacade<IEntityTransformFacade>().Transform.position, point) <= reach;
        }

        public float GetHostileRepairPerSecond(GameEntity target)
        {
            _strikeScratchForce.Clear();
            EnemyStructureScan.AddHostileRepairSources(_strikeScratchForce, _worldSnapshot, _playerRoster,
                _vision, _intel, _owner.Id, target.GetFacade<IEntityTransformFacade>().Transform.position);
            return _strikeScratchForce.RepairFractionPerSecond * GetProfile(target).Hull;
        }

        public bool IsUnderUnbeatableDefenses(GameEntity target, ForceComposition group)
        {
            Vector3 position = target.GetFacade<IEntityTransformFacade>().Transform.position;
            _strikeScratchForce.Clear();
            _zoneObjectives.AddStaticDefenders(_strikeScratchForce, position);
            _nearby.AddHostileStations(_strikeScratchForce, position, LOCAL_ENGAGEMENT_RADIUS);
            return !_strikeScratchForce.IsEmpty && CombatMatchup.Advantage(group, _strikeScratchForce) < 1f;
        }

        public bool IsRepairCovered(Vector3 point)
        {
            _strikeScratchForce.Clear();
            EnemyStructureScan.AddAlliedRepairSources(_strikeScratchForce, _worldSnapshot, _playerRoster,
                _owner.Id, point);
            return _strikeScratchForce.RepairSources > 0;
        }

        public bool HasFieldRepairs(PlayerId player) =>
            _playerRegistry.TryGetResearch(player, out IFactionResearchModelObserver research) &&
            research.GetCompletedTiers(ResearchType.FieldRepairs) > 0;

        // The nearest working allied repairer whose surroundings are a valid point.
        private void AddRepairerFallback(Vector3 origin, GameEntity target)
        {
            bool found = false;
            Vector3 best = default;
            float bestDistance = float.MaxValue;
            IReadOnlyList<AiWorldSnapshot.Entry> structures = _worldSnapshot.RaidStructures;
            for (int i = 0; i < structures.Count; i++)
            {
                AiWorldSnapshot.Entry entry = structures[i];
                if (!_playerRoster.IsAllied(_owner.Id, entry.Owner) || entry.Entity.Status.IsDestroyed ||
                    !entry.Entity.TryGetFacade(out IRepairSourceFacade source) || !source.CanRepair)
                {
                    continue;
                }

                float distance = EnemyZoneGeometry.PlanarDistance(origin, entry.Position);
                if (distance >= bestDistance)
                {
                    continue;
                }

                Vector3 toOrigin = origin - entry.Position;
                toOrigin.y = 0f;
                Vector3 candidate = toOrigin.sqrMagnitude <= Mathf.Epsilon ? entry.Position : entry.Position +
                    toOrigin.normalized * Mathf.Min(distance, source.Profile.Radius * REPAIRER_STANDOFF_FRACTION);
                if (IsInHostileReach(candidate, target) || _routeSafety.IsCutOff(origin, candidate))
                {
                    continue;
                }

                found = true;
                best = candidate;
                bestDistance = distance;
            }
            if (!found)
            {
                return;
            }

            _fallbackCandidates.Add(new EnemyStrikeFallbackCandidate(EnemyStrikeFallbackKind.Repairer, false, false));
            _fallbackPoints.Add(best);
        }

        // Behind the own station as seen from the threat, at the first clear point on that side.
        private void AddStationFallback(Vector3 origin, GameEntity target, float shipRadius)
        {
            if (_group.BuiltOwnBase == null || _group.BuiltOwnBase.Status.IsDestroyed)
            {
                return;
            }

            Vector3 station = _group.BuiltOwnBase.GetFacade<IEntityTransformFacade>().Transform.position;
            float stationRadius = _group.BuiltOwnBase.GetFacade<INavigationFootprintFacade>().NavigationRadius;
            Vector3 threat = _stationPressure.HasPressure && _stationPressure.HasThreatPosition
                ? new Vector3(_stationPressure.ThreatX, _stationPressure.ThreatY, _stationPressure.ThreatZ)
                : target.GetFacade<IEntityTransformFacade>().Transform.position;
            Vector3 cover = ToVector(EnemyStrikeFallbackRules.GetStationCoverPoint(ToPoint(station), ToPoint(threat),
                stationRadius, shipRadius)) - station;
            cover.y = 0f;
            foreach (float angle in STATION_COVER_ANGLES)
            {
                Vector3 candidate = station + Quaternion.Euler(0f, angle, 0f) * cover;
                if (!_navigation.IsPositionClear(candidate, shipRadius, includeReservations: false))
                {
                    continue;
                }

                AddFallback(EnemyStrikeFallbackKind.Station, origin, candidate, target);
                return;
            }
        }

        private void AddFallback(EnemyStrikeFallbackKind kind, Vector3 origin, Vector3 point, GameEntity target)
        {
            _fallbackCandidates.Add(new EnemyStrikeFallbackCandidate(kind, _routeSafety.IsCutOff(origin, point),
                IsInHostileReach(point, target)));
            _fallbackPoints.Add(point);
        }

        // The weapons of the target, or any other known hostile ship within the common weapon range.
        private bool IsInHostileReach(Vector3 point, GameEntity target)
        {
            if (CanTargetReach(target, point))
            {
                return true;
            }

            IReadOnlyList<HostileSighting> sightings = _teamPicture.ConfidentSightings;
            for (int i = 0; i < sightings.Count; i++)
            {
                if (sightings[i].EntityId != target.Id && sightings[i].UnitTypeId.IsShip &&
                    _playerRoster.IsHostile(_owner.Id, sightings[i].Owner) &&
                    EnemyZoneGeometry.PlanarDistance(ToVector(sightings[i].Position), point) <= FALLBACK_HOSTILE_REACH)
                {
                    return true;
                }
            }

            return false;
        }

    }
}
