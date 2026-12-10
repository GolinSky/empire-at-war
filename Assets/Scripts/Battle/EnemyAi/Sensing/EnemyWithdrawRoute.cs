using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Players;
using static EmpireAtWar.Battle.Navigation.FormationConversion;
using System;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Where an outmatched group pulls back to, and whether the way is open: the withdraw point (cheapest held zone or
    /// home off hostile ground, not under fire), hostile ground along a route and a force that cuts the way off. One per
    /// <see cref="EnemyRouteSafety"/>.
    /// </summary>
    internal sealed class EnemyWithdrawRoute
    {
        /// <summary>A hostile this far ahead on the way back, and this close to it, blocks a pull-back: weapon range (500).</summary>
        private const float WITHDRAW_BLOCK_REACH = 500f;
        private const float LOCAL_ENGAGEMENT_RADIUS = EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS;

        private readonly PlayerSlot _owner;
        private readonly IPlayerRoster _playerRoster;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly IReinforcementZoneSource _zones;
        private readonly TeamAiPicture _teamPicture;
        private readonly EnemyZoneObjectiveCollector _zoneObjectives;
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly HostileIntelModel _intel;
        private readonly IEntityLocator _entityLocator;
        private readonly EnemyGroupForces _group;
        private readonly EnemyHazardCheck _hazards;
        private readonly ForceComposition _blockers = new ForceComposition();
        // ForceCompositionBuilder consumes this predicate synchronously; it reads the route below.
        private readonly Predicate<HostileSighting> _includeWithdrawBlocker;
        private Vector3 _routeOrigin;
        private Vector3 _routeSegment;

        internal EnemyWithdrawRoute(PlayerSlot owner, IPlayerRoster playerRoster, AiWorldSnapshot worldSnapshot,
            IReinforcementZoneSource zones, TeamAiPicture teamPicture, EnemyZoneObjectiveCollector zoneObjectives,
            EnemyStationPressureTracker stationPressure, HostileIntelModel intel, IEntityLocator entityLocator,
            EnemyGroupForces group, EnemyHazardCheck hazards)
        {
            _owner = owner;
            _playerRoster = playerRoster;
            _worldSnapshot = worldSnapshot;
            _zones = zones;
            _teamPicture = teamPicture;
            _zoneObjectives = zoneObjectives;
            _stationPressure = stationPressure;
            _intel = intel;
            _entityLocator = entityLocator;
            _group = group;
            _hazards = hazards;
            _includeWithdrawBlocker = IncludeWithdrawBlocker;
        }

        /// <summary>Why the last <see cref="FindWithdrawPoint"/> call found no point; None when it found one (telemetry).</summary>
        internal EnemyWithdrawBlock LastBlock { get; private set; }

        /// <summary>
        /// Where an outmatched group pulls back to: the nearest uncontested team-held zone with no known hostile near
        /// it, otherwise home. Null (fight in place) while defending the station or a held zone, with no local fight,
        /// when already at the point, or when a force the group cannot beat stands ahead on the way back (cut off).
        /// </summary>
        /// <param name="losingFight">The fight turned against the group (<see cref="EnemyStrategicDecisionModel.IsLosingFight(float, float)"/>):
        /// it pulls back even under fire.</param>
        internal Vector3? FindWithdrawPoint(Vector3 origin, Vector3 home, bool losingFight = false)
        {
            if (_group.OwnShips.Count == 0)
            {
                LastBlock = EnemyWithdrawBlock.NoOwnShips;
                return null;
            }
            if (_group.LocalThreatForce.IsEmpty)
            {
                LastBlock = EnemyWithdrawBlock.NoLocalThreat;
                return null;
            }
            if (_stationPressure.HasPressure)
            {
                LastBlock = EnemyWithdrawBlock.StationPressure;
                return null;
            }
            // N4 (2026-11-30 battle): a fleet already under the hostiles' guns dies on the way out (9 ships lost
            // retreating at 150 s); it fights where it stands instead. A fight already lost is left anyway (user
            // 2026-12-05: staying blocked every losing-fight pull-back, 19 of 32 in the spectator runs).
            if (!losingFight && IsFleetUnderFire(BattleClock.CurrentElapsed))
            {
                LastBlock = EnemyWithdrawBlock.UnderFire;
                return null;
            }

            foreach (AiWorldSnapshot.Entry station in _worldSnapshot.Bases)
            {
                if (_playerRoster.IsAllied(_owner.Id, station.Owner) &&
                    EnemyZoneGeometry.PlanarDistance(origin, station.Position) <= LOCAL_ENGAGEMENT_RADIUS)
                {
                    LastBlock = EnemyWithdrawBlock.AlliedStation;
                    return null;
                }
            }
            // 2026-11-28: the nearest held zone in a straight line was often across the map, through the center and
            // the zones the enemy held; ~37 of ~130 Rebel losses died on the way. A point behind hostile ground is
            // skipped; with none left the group does not withdraw. P4: among the rest the cheapest wins, distance
            // weighted by the threat map's hostile value around the point (GetWithdrawCost).
            Vector3? best = CrossesHostileGround(origin, home) ? (Vector3?)null : home;
            float bestDistance = best.HasValue ? EnemyZoneGeometry.PlanarDistance(origin, home) : float.PositiveInfinity;
            float bestCost = best.HasValue ? GetWithdrawCost(home, bestDistance) : float.PositiveInfinity;
            foreach (ReinforcementZone zone in _zones.Zones)
            {
                if (zone.IsContested || zone.Owner.IsNone || !_playerRoster.IsAllied(_owner.Id, zone.Owner))
                {
                    continue;
                }

                if (EnemyZoneGeometry.IsInZone(zone, origin))
                {
                    LastBlock = EnemyWithdrawBlock.InAlliedZone;
                    return null;
                }

                if (_zoneObjectives.HasHostileNear(zone.Center, zone.Radius))
                {
                    continue;
                }
                // A withdrawal ends where reinforcements land and shields recover: not at a relay inside a hazard.
                if (_hazards.IsInHazard(zone.Center))
                {
                    continue;
                }

                float distance = EnemyZoneGeometry.PlanarDistance(origin, zone.Center);
                Vector3 point = ToVector(ToPoint(zone.Center));
                float cost = GetWithdrawCost(point, distance);
                if (cost >= bestCost)
                {
                    continue;
                }

                if (CrossesHostileGround(origin, point))
                {
                    continue;
                }

                best = point;
                bestDistance = distance;
                bestCost = cost;
            }
            if (!best.HasValue)
            {
                LastBlock = EnemyWithdrawBlock.NoCandidate;
                return null;
            }
            if (bestDistance <= FleetCohesion.RADIUS)
            {
                LastBlock = EnemyWithdrawBlock.AtPoint;
                return null;
            }
            if (IsCutOff(origin, best.Value))
            {
                LastBlock = EnemyWithdrawBlock.CutOff;
                return null;
            }

            LastBlock = EnemyWithdrawBlock.None;
            return best;
        }

        /// <summary>
        /// P4: travel distance times 1 + the known hostile value within <see cref="LOCAL_ENGAGEMENT_RADIUS"/> of the
        /// point (threat map) per own fleet value: a point the group would meet hostiles at costs more.
        /// </summary>
        private float GetWithdrawCost(Vector3 point, float distance) =>
            distance * (1f + _teamPicture.ThreatMap.StrengthNear(point, LOCAL_ENGAGEMENT_RADIUS) /
                Mathf.Max(1f, _group.OwnForceValue));

        /// <summary>
        /// The straight route passes through a zone a hostile team holds or within <see cref="LOCAL_ENGAGEMENT_RADIUS"/>
        /// of a hostile station. Ground the group already stands in does not count: it is leaving it.
        /// </summary>
        internal bool CrossesHostileGround(Vector3 origin, Vector3 destination)
        {
            foreach (ReinforcementZone zone in _zones.Zones)
            {
                if (!zone.Owner.IsNone && _playerRoster.IsHostile(_owner.Id, zone.Owner) &&
                    IsRouteThrough(origin, destination, zone.Center, zone.Radius))
                {
                    return true;
                }
            }

            foreach (AiWorldSnapshot.Entry station in _worldSnapshot.Bases)
            {
                if (_playerRoster.IsHostile(_owner.Id, station.Owner) &&
                    IsRouteThrough(origin, destination, station.Position, LOCAL_ENGAGEMENT_RADIUS))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The planar segment from <paramref name="origin"/> to <paramref name="destination"/> comes within
        /// <paramref name="radius"/> of <paramref name="center"/>; false when the origin is already inside.
        /// </summary>
        internal static bool IsRouteThrough(Vector3 origin, Vector3 destination, Vector3 center, float radius)
        {
            if (EnemyZoneGeometry.PlanarDistance(origin, center) <= radius)
            {
                return false;
            }

            Vector3 segment = destination - origin;
            segment.y = 0f;
            Vector3 offset = center - origin;
            offset.y = 0f;
            float lengthSquared = segment.sqrMagnitude;
            float along = lengthSquared > 0f ? Mathf.Clamp01(Vector3.Dot(offset, segment) / lengthSquared) : 0f;
            return EnemyZoneGeometry.PlanarDistance(origin + segment * along, center) <= radius;
        }

        /// <summary>
        /// A known force the group cannot beat stands ahead on the way to <paramref name="destination"/>: past the
        /// current fight and within weapon reach of the route. Hostiles beside or behind the group do not cut it off.
        /// </summary>
        internal bool IsCutOff(Vector3 origin, Vector3 destination)
        {
            _routeOrigin = origin;
            _routeSegment = destination - origin;
            _routeSegment.y = 0f;
            _teamPicture.BuildKnownFromConfident(_blockers, _includeWithdrawBlocker);
            return !_blockers.IsEmpty && CombatMatchup.Advantage(_group.OwnForce, _blockers) <=
                EnemyAiDifficultyProfile.Get(_owner.Difficulty).RetreatAdvantage;
        }

        private bool IncludeWithdrawBlocker(HostileSighting sighting)
        {
            if (!_playerRoster.IsHostile(_owner.Id, sighting.Owner))
            {
                return false;
            }

            Vector3 position = ToVector(sighting.Position);
            Vector3 offset = position - _routeOrigin;
            offset.y = 0f;
            float length = _routeSegment.magnitude;
            float along = Vector3.Dot(offset, _routeSegment) / length;
            if (along < WITHDRAW_BLOCK_REACH)
            {
                return false;
            }

            return EnemyZoneGeometry.PlanarDistance(position, _routeOrigin + _routeSegment * Mathf.Clamp01(along / length)) <=
                WITHDRAW_BLOCK_REACH;
        }

        /// <summary>
        /// N4: at least half the group's ships stand inside the weapon reach of a known hostile ship: a retreat now
        /// turns its back to guns that already reach it.
        /// </summary>
        private bool IsFleetUnderFire(float now)
        {
            int underFire = 0;
            for (int i = 0; i < _group.OwnShips.Count; i++)
            {
                IShipEntity ship = _group.OwnShips[i];
                foreach (HostileSighting sighting in _intel.Sightings)
                {
                    if (!sighting.UnitTypeId.IsShip || !_playerRoster.IsHostile(_owner.Id, sighting.Owner) ||
                        _intel.GetConfidence(sighting, now) <= 0f ||
                        !_entityLocator.TryGetEntity(sighting.EntityId, out IEntity hostile) ||
                        hostile.Status.IsDestroyed ||
                        !hostile.TryGetFacade(out IUnitCombatObserverFacade combat) ||
                        EnemyZoneGeometry.PlanarDistance(ship.WorldPosition, ToVector(sighting.Position)) >
                        combat.WeaponRange + ship.NavigationRadius)
                    {
                        continue;
                    }

                    underFire++;
                    break;
                }
            }
            return underFire * 2 >= _group.OwnShips.Count;
        }
    }
}
