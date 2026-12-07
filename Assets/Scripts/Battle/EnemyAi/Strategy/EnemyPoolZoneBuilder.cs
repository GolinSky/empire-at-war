using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Map;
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
    /// The allocator's pool zones for one context builder: zone candidates for the whole ship pool, kept zones,
    /// route defenders, hold plans (W47) and the zone queries the allocator asks. Results are borrowed until the next
    /// <see cref="CollectPoolZones"/>.
    /// </summary>
    internal sealed class EnemyPoolZoneBuilder
    {
        private readonly PlayerSlot _owner;
        private readonly IPlayerRoster _playerRoster;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly IReinforcementZoneSource _zones;
        private readonly TeamAiPicture _teamPicture;
        private readonly ForceCompositionBuilder _forceBuilder;
        private readonly IVisionService _vision;
        private readonly EnemyZoneObjectiveCollector _zoneObjectives;
        // W47: per-player zone memory and the hold/plan inputs of the pool zones; shared by every group builder.
        private readonly EnemyZoneHoldAssessor _zoneHold;
        private readonly EnemyGroupForces _group;
        private readonly EnemyTargetFinder _targets;
        private readonly EnemyCapturePlanner _capture;
        private readonly EnemyFleetSituation _fleet;
        private readonly ForceComposition _zoneOwnFleet = new ForceComposition();
        private readonly ForceComposition _routeDefenders = new ForceComposition();
        private readonly List<EnemyCaptureObjective> _zoneCandidates = new List<EnemyCaptureObjective>();
        private readonly List<float> _zonePriorities = new List<float>();
        // ForceCompositionBuilder consumes these predicates synchronously.
        private readonly Predicate<GameEntity> _includeOwnUnit;
        private readonly Predicate<HostileSighting> _includeRouteDefender;
        private readonly Func<Vector3, float> _rateZoneReach;
        private Vector3 _routeDefenderOrigin;
        private Vector3 _routeDefenderEnd;
        private float _routeDefenderSkip;

        public EnemyPoolZoneBuilder(PlayerSlot owner, IPlayerRoster playerRoster, AiWorldSnapshot worldSnapshot,
            IReinforcementZoneSource zones, TeamAiPicture teamPicture, ForceCompositionBuilder forceBuilder,
            IVisionService vision, EnemyZoneObjectiveCollector zoneObjectives, EnemyZoneHoldAssessor zoneHold,
            EnemyGroupForces group, EnemyTargetFinder targets, EnemyCapturePlanner capture, EnemyFleetSituation fleet)
        {
            _owner = owner;
            _playerRoster = playerRoster;
            _worldSnapshot = worldSnapshot;
            _zones = zones;
            _teamPicture = teamPicture;
            _forceBuilder = forceBuilder;
            _vision = vision;
            _zoneObjectives = zoneObjectives;
            _zoneHold = zoneHold;
            _group = group;
            _targets = targets;
            _capture = capture;
            _fleet = fleet;
            _includeRouteDefender = IncludeRouteDefender;
            _includeOwnUnit = IncludeOwnUnit;
            _rateZoneReach = RateZoneReach;
        }

        /// <summary>
        /// Rates every zone for the whole ship pool as seen from <paramref name="home"/>: the allocator's input.
        /// Zones an allied AI reserved are left out. Borrowed until the next call on this builder. Priorities carry no
        /// travel from home: the allocator charges the travel of its nearest free ship (W49). Each zone gets its hold
        /// inputs and plan (W47, <see cref="EnemyZoneHoldAssessor"/>).
        /// </summary>
        /// <param name="origin">Where the pool stands; ships on the way from it to a zone defend that zone.</param>
        internal IReadOnlyList<EnemyZoneObjective> CollectPoolZones(Vector3 home, float speed, Vector3? origin = null)
        {
            _teamPicture.EnsureRefreshed(BattleClock.CurrentElapsed);
            _capture.ReservedCaptureObjectives = null;
            _capture.CollectCaptureObjectives();
            PlayerId focusEnemy = _targets.FindFocusEnemy(home);
            GameEntity enemyBase = _targets.FindClosestEntity(SpaceStationRoles.IsPlayerBase, owner => owner == focusEnemy, home);
            _group.StrategicCenter = enemyBase == null ? home :
                (home + enemyBase.GetFacade<IEntityTransformFacade>().Transform.position) * 0.5f;
            _zoneCandidates.Clear();
            _zonePriorities.Clear();
            foreach (EnemyCaptureObjective candidate in _capture.CaptureCandidates)
            {
                if (_targets.IsNearHostileBase(candidate.Position) && !candidate.IsThreatened ||
                    _capture.IsCaptureReserved(candidate.Id) || IsInZoneReservedByAlly(candidate.Position) ||
                    _capture.IsBesideAlliedAiBase(candidate))
                {
                    continue;
                }

                _zoneCandidates.Add(candidate);
                _zonePriorities.Add(EnemyZoneGeometry.PlanarDistance(home, candidate.Position) - _capture.GetCaptureScore(home, candidate));
            }
            AddKeptZoneCandidates(home);
            _zoneObjectives.Collect(_zoneCandidates, _zonePriorities, home, speed, _targets.IsNearHostileBaseCheck);
            AddRouteDefenders(origin ?? home);
            ApplyZonePlans(focusEnemy, speed, BattleClock.CurrentElapsed);
            return _zoneObjectives.Objectives;
        }

        /// <summary>The reinforcement zone of a pool zone; null for a lone site.</summary>
        internal ReinforcementZone GetPoolZone(int area) => _zoneObjectives.GetZone(area);

        internal Vector3 GetPoolZoneCenter(int area) => _zoneObjectives.GetCenter(area);

        /// <summary>
        /// Where the ships of a pool zone with <see cref="EnemyZonePlan.HoldBackAndCounter"/> wait: just outside the zone
        /// edge toward its staging point, ready to hit the retake.
        /// </summary>
        internal Vector3 GetPoolHoldBackPoint(int area, Vector3 home) => _zoneObjectives.GetHoldBackPoint(area, home);

        /// <summary>W68: the team sees some part of the pool zone now, so its defenders are fresh.</summary>
        internal bool IsPoolZoneVisible(int area) =>
            _vision.IsAreaVisible(_owner.Id, _zoneObjectives.GetCenter(area), _zoneObjectives.GetRadius(area));

        internal string GetExpansionReservationId(ReinforcementZone zone)
        {
            for (int i = 0; i < _zones.Zones.Count; i++)
            {
                if (_zones.Zones[i] == zone)
                {
                    return $"expansion:{i}";
                }
            }

            throw new ArgumentException("The zone is not part of this battle.", nameof(zone));
        }

        internal bool IsExpansionZoneReservedByAlly(ReinforcementZone zone) =>
            _teamPicture.Cooperation.IsReservedByAlly(_owner.Id, GetExpansionReservationId(zone));

        /// <summary>
        /// W47: hold inputs and plan of every pool zone against the whole own fleet, with the reinforcement credits of
        /// both sides and the trade correction against the focus enemy.
        /// </summary>
        private void ApplyZonePlans(PlayerId focusEnemy, float speed, float now)
        {
            _forceBuilder.Build(_zoneOwnFleet, _includeOwnUnit);
            _group.GetHostileEconomyPressure(focusEnemy);
            _group.UpdateReinforcementCredits(_fleet.OwnReinforcement);
            _group.ReachExcluded.Clear();
            foreach (AiWorldSnapshot.Entry entry in _worldSnapshot.GetOwnedUnits(_owner.Id))
            {
                _group.ReachExcluded.Add(entry.Id);
            }

            _zoneHold.Apply(_zoneObjectives, now, speed, _zoneOwnFleet, _fleet.OwnReinforcement, _group.HostileIncome,
                GetTradeCorrection(focusEnemy, now), _rateZoneReach);
        }

        private bool IncludeOwnUnit(GameEntity entity) => entity.Owner == _owner.Id;

        /// <summary>
        /// W47: a zone the team has taken stays a pool zone while this player's force sent to it is still there (its
        /// expansion reservation of the last cycle), even with no site left to capture: the allocator then decides who
        /// stays (dwell, garrison) instead of every ship leaving the moment the relay turns.
        /// </summary>
        private void AddKeptZoneCandidates(Vector3 home)
        {
            IReadOnlyList<ReinforcementZone> zones = _zones.Zones;
            for (int i = 0; i < zones.Count; i++)
            {
                ReinforcementZone zone = zones[i];
                if (!zone.IsCapturable || zone.Owner.IsNone || !_playerRoster.IsAllied(_owner.Id, zone.Owner) ||
                    !_teamPicture.Cooperation.IsReservedBy(_owner.Id, GetExpansionReservationId(zone)) ||
                    HasZoneCandidate(zone))
                {
                    continue;
                }

                var kept = new EnemyCaptureObjective(_teamPicture.GetZoneId(i), EnemyCaptureObjectiveType.ReinforcementZone,
                    zone.Owner, zone.Center, zone.Radius, 1f);
                _zoneCandidates.Add(kept);
                _zonePriorities.Add(EnemyZoneGeometry.PlanarDistance(home, kept.Position) - _capture.GetCaptureScore(home, kept));
            }
        }

        private bool HasZoneCandidate(ReinforcementZone zone)
        {
            foreach (EnemyCaptureObjective candidate in _zoneCandidates)
            {
                if (EnemyZoneGeometry.IsInZone(zone, candidate.Position))
                {
                    return true;
                }
            }

            return false;
        }

        private float RateZoneReach(Vector3 area) => _group.RateReachAt(_zoneOwnFleet, _zoneOwnFleet.Value, area, false);

        /// <summary>
        /// Known hostile ships within <see cref="EnemyStrategicContextBuilder.ROUTE_DEFENDER_REACH"/> of the straight line
        /// from the pool to a zone count as that zone's defenders: a force sent past them fights them first. Held zones
        /// are left as they are.
        /// </summary>
        private void AddRouteDefenders(Vector3 origin)
        {
            IReadOnlyList<EnemyZoneObjective> zones = _zoneObjectives.Objectives;
            _routeDefenderOrigin = origin;
            for (int area = 0; area < zones.Count; area++)
            {
                if (zones[area].IsDenied || zones[area].IsHeld)
                {
                    continue;
                }

                _routeDefenderEnd = _zoneObjectives.GetCenter(area);
                ReinforcementZone zone = _zoneObjectives.GetZone(area);
                // Ships near the zone are already its defenders.
                _routeDefenderSkip = EnemyZoneObjectiveCollector.DEFENDER_REACH + (zone != null ? 2f * zone.Radius : 0f);
                _teamPicture.BuildKnownFromConfident(_routeDefenders, _includeRouteDefender);
                if (!_routeDefenders.IsEmpty)
                {
                    zones[area].Defenders.Add(_routeDefenders);
                }
            }
        }

        private bool IncludeRouteDefender(HostileSighting sighting)
        {
            if (!sighting.UnitTypeId.IsShip || !_playerRoster.IsHostile(_owner.Id, sighting.Owner))
            {
                return false;
            }

            Vector3 position = ToVector(sighting.Position);
            if (EnemyZoneGeometry.PlanarDistance(position, _routeDefenderEnd) <= _routeDefenderSkip)
            {
                return false;
            }

            Vector3 segment = _routeDefenderEnd - _routeDefenderOrigin;
            segment.y = 0f;
            Vector3 offset = position - _routeDefenderOrigin;
            offset.y = 0f;
            float lengthSquared = segment.sqrMagnitude;
            float t = lengthSquared > 0f ? Mathf.Clamp01(Vector3.Dot(offset, segment) / lengthSquared) : 0f;
            return EnemyZoneGeometry.PlanarDistance(position, _routeDefenderOrigin + segment * t) <=
                EnemyStrategicContextBuilder.ROUTE_DEFENDER_REACH;
        }

        private bool IsInZoneReservedByAlly(Vector3 position)
        {
            // Battle 20261207_125225: Player1's one-corvette group reserved the center and Player3 could send nothing
            // there; Team0 took it 3 s after the Rebels lost it. The center is fought for by the whole team.
            foreach (ReinforcementZone zone in _zones.Zones)
            {
                if (!zone.IsMain && EnemyZoneGeometry.IsInZone(zone, position) && IsExpansionZoneReservedByAlly(zone))
                {
                    return true;
                }
            }

            return false;
        }

        // W7: copy of EnemyStrategicContextBuilder.GetTradeCorrection.
        private float GetTradeCorrection(PlayerId hostile, float now) =>
            hostile.IsNone ? 1f : _fleet.GetTradeLedger(_playerRoster.Get(hostile).Team).GetCorrection(now);

    }
}
