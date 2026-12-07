using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Core;
using static EmpireAtWar.Battle.Navigation.FormationConversion;
using System;
using System.Collections.Generic;
using UnityEngine;
using GameEntity = EmpireAtWar.Battle.Entities.IEntity;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Objective and route safety for one context builder: reachability, known hostiles along a route, static
    /// defense, ion cost, the withdraw point, cut-off and retreat anchor, and whether a target is defended.
    /// </summary>
    internal sealed class EnemyRouteSafety
    {
        /// <summary>A hostile this far ahead on the way back, and this close to it, blocks a pull-back: weapon range (500).</summary>
        private const float WITHDRAW_BLOCK_REACH = 500f;
        /// <summary>Ships route this far outside twice the radius of a hostile-held center: one common weapon range.</summary>
        private const float CENTER_ROUTE_MARGIN = 500f;
        private const float LOCAL_ENGAGEMENT_RADIUS = EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS;
        /// <summary>G6.3: detour offsets from the route midpoint, in <see cref="LOCAL_ENGAGEMENT_RADIUS"/> units.</summary>
        private static readonly float[] DETOUR_OFFSETS = { 1.5f, 3f };

        private readonly PlayerSlot _owner;
        private readonly IPlayerRoster _playerRoster;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly IReinforcementZoneSource _zones;
        private readonly TeamAiPicture _teamPicture;
        private readonly IVisionService _vision;
        private readonly IShipNavigationService _navigation;
        private readonly IHazardService _hazards;
        private readonly EnemyZoneObjectiveCollector _zoneObjectives;
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly EnemyRecoveryAnchor _recovery;
        private readonly HostileIntelModel _intel;
        private readonly IEntityLocator _entityLocator;
        private readonly EnemyGroupForces _group;
        private readonly ForceComposition _objectiveThreat = new ForceComposition();
        // ForceCompositionBuilder consumes these predicates synchronously.
        private readonly Predicate<HostileSighting> _includeDefender;
        private readonly Predicate<HostileSighting> _includeRouteThreat;
        private readonly Predicate<HostileSighting> _includeWithdrawBlocker;
        private Func<Vector3, Vector3, Vector3> _routeVia;
        // IsDefended's center for _includeDefender.
        private Vector3 _defenderCenter;
        private Vector3 _routeOrigin;
        private Vector3 _routeDestination;
        private Vector3 _routeSegment;
        private float _routeDestinationRadius;
        private bool _routeEscaping;
        private string _objectiveSafetyReason;

        public EnemyRouteSafety(PlayerSlot owner, IPlayerRoster playerRoster, AiWorldSnapshot worldSnapshot,
            IReinforcementZoneSource zones, TeamAiPicture teamPicture, IVisionService vision,
            IShipNavigationService navigation, IHazardService hazards, EnemyZoneObjectiveCollector zoneObjectives,
            EnemyStationPressureTracker stationPressure, EnemyRecoveryAnchor recovery, HostileIntelModel intel,
            IEntityLocator entityLocator, EnemyGroupForces group)
        {
            _owner = owner;
            _playerRoster = playerRoster;
            _worldSnapshot = worldSnapshot;
            _zones = zones;
            _teamPicture = teamPicture;
            _vision = vision;
            _navigation = navigation;
            _hazards = hazards;
            _zoneObjectives = zoneObjectives;
            _stationPressure = stationPressure;
            _recovery = recovery;
            _intel = intel;
            _entityLocator = entityLocator;
            _group = group;
            _includeDefender = IncludeDefender;
            _includeRouteThreat = IncludeRouteThreat;
            _includeWithdrawBlocker = IncludeWithdrawBlocker;
        }

        /// <summary>Why the last objective check failed; empty when it passed.</summary>
        internal string ObjectiveSafetyReason => _objectiveSafetyReason;

        /// <summary>G6.3 route for the context; created on first use.</summary>
        internal Func<Vector3, Vector3, Vector3> RouteVia => _routeVia ??= GetRouteVia;

        /// <summary>
        /// A capture move whose straight line passes a hostile-held center goes first to a waypoint beside it:
        /// <see cref="CENTER_ROUTE_MARGIN"/> beyond twice the center radius, on the side the group comes from. A
        /// target inside the center, or a group already inside its keep-out circle, keeps the direct line.
        /// </summary>
        internal Vector3 RouteAroundHostileCenter(Vector3 origin, Vector3 target)
        {
            ReinforcementZone center = EnemyZoneGeometry.GetCenter(_zones.Zones);
            if (center == null || center.Owner.IsNone || !_playerRoster.IsHostile(_owner.Id, center.Owner) ||
                EnemyZoneGeometry.IsInZone(center, target))
            {
                return target;
            }

            Vector3 middle = ToVector(ToPoint(center.Center));
            float keepOut = 2f * center.Radius + CENTER_ROUTE_MARGIN;
            if (PlanarGeometry.Distance(origin, middle) <= keepOut)
            {
                return target;
            }

            Vector3 line = target - origin;
            line.y = 0f;
            float length = line.magnitude;
            if (length < 1f)
            {
                return target;
            }

            Vector3 direction = line / length;
            Vector3 toMiddle = middle - origin;
            toMiddle.y = 0f;
            float along = Vector3.Dot(toMiddle, direction);
            if (along <= 0f || along >= length)
            {
                return target;
            }

            Vector3 closest = origin + direction * along;
            Vector3 side = closest - middle;
            side.y = 0f;
            if (side.magnitude >= keepOut)
            {
                return target;
            }

            Vector3 normal = side.sqrMagnitude > 1f ? side.normalized : new Vector3(-direction.z, 0f, direction.x);
            return middle + normal * keepOut;
        }

        /// <summary>
        /// Known hostile units near the structure plus the armed structures covering it are more than this group
        /// can attack.
        /// </summary>
        internal bool IsDefended(long entityId, Vector3 position, float now, bool kept = false)
        {
            if (_teamPicture.TryGetStructureThreat(entityId, out ForceComposition cachedThreat))
            {
                _objectiveThreat.CopyFrom(cachedThreat);
            }
            else
            {
                _teamPicture.EnsureRefreshed(now);
                _defenderCenter = position;
                _teamPicture.BuildKnownFromConfident(_objectiveThreat, _includeDefender);
            }
            _zoneObjectives.AddStaticDefenders(_objectiveThreat, position);
            // P1 (battle 132426: raid targets held 3.1 s median, 101 switches `defended`): a target already picked
            // counts as defended only once the group falls SWITCH_MARGIN below the attack ratio.
            float required = EnemyAiDifficultyProfile.Get(_owner.Difficulty).RequiredAttackRatio *
                (kept ? 1f - EnemyTargetCommitment.SWITCH_MARGIN : 1f);
            return !_objectiveThreat.IsEmpty && CombatMatchup.Advantage(_group.OwnForce, _objectiveThreat) < required;
        }

        /// <summary>
        /// The AI's own danger of an ion storm, per storm the point lies in. It was the storm's navigation path cost (8);
        /// 2026-12-07 ships stopped routing around hazards (path cost 0), which silently turned every AI storm check off.
        /// </summary>
        public const float ION_RISK = 8f;
        /// <summary>A rest point inside an ion storm moves out in steps of this length, at most <see cref="HAZARD_EXIT_STEPS"/>.</summary>
        private const float HAZARD_EXIT_STEP = 150f;
        private const int HAZARD_EXIT_STEPS = 40;

        /// <summary><see cref="ION_RISK"/> per shield-disabling hazard (ion storm) at <paramref name="position"/>.</summary>
        internal float GetIonRisk(Vector3 position)
        {
            float risk = 0f;
            IReadOnlyList<IHazardSource> hazards = _hazards.Sources;
            for (int i = 0; i < hazards.Count; i++)
            {
                IHazardSource hazard = hazards[i];
                if (hazard.Data.DisablesShields && hazard.Contains(position, 0f, false))
                {
                    risk += ION_RISK;
                }
            }
            return risk;
        }

        internal bool IsInIonStorm(Vector3 position) => GetIonRisk(position) > 0f;

        /// <summary>Any hazard (nebula or ion storm) covers the point.</summary>
        internal bool IsInHazard(Vector3 position)
        {
            IReadOnlyList<IHazardSource> hazards = _hazards.Sources;
            for (int i = 0; i < hazards.Count; i++)
            {
                if (hazards[i].Contains(position, 0f, false))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// User 2026-12-07: a fight in an ion storm strips both sides' shields. The group avoids one only when it relies
        /// on shields more than the target does (<paramref name="targetShieldShare"/> = shields ÷ hull + shields).
        /// </summary>
        internal bool AvoidsIonFight(Vector3 position, float targetShieldShare) =>
            IsInIonStorm(position) && _group.ShieldShare > targetShieldShare;

        /// <summary>
        /// A rest point (gather, hold, defense point) inside an ion storm moves toward <paramref name="toward"/> until it
        /// leaves the storm: shields do not recover there. Unchanged when outside or when no exit is found.
        /// </summary>
        internal Vector3 MoveOutOfIonStorm(Vector3 point, Vector3 toward)
        {
            if (!IsInIonStorm(point))
            {
                return point;
            }

            Vector3 direction = toward - point;
            direction.y = 0f;
            if (direction.sqrMagnitude < 1f)
            {
                return point;
            }

            direction.Normalize();
            for (int step = 1; step <= HAZARD_EXIT_STEPS; step++)
            {
                Vector3 candidate = point + direction * (step * HAZARD_EXIT_STEP);
                if (!IsInIonStorm(candidate))
                {
                    return candidate;
                }
            }
            return point;
        }

        internal bool IsObjectiveSafe(Vector3 origin, Vector3 destination, float radius, bool escaping,
            float safetyScale = 1f, string objectiveId = null)
        {
            _objectiveSafetyReason = "";
            if (_group.OwnShips.Count == 0)
            {
                _objectiveSafetyReason = "no ships are available.";
                return false;
            }
            float clearance = escaping ? 0f : float.MaxValue;
            bool alreadyInside = false;
            foreach (IShipEntity ship in _group.OwnShips)
            {
                clearance = escaping ? Mathf.Max(clearance, ship.NavigationRadius) :
                    Mathf.Min(clearance, ship.NavigationRadius);
                float distance = EnemyZoneGeometry.PlanarDistance(ship.WorldPosition, destination);
                if (escaping && distance > EnemyRecoveryAnchor.LOCAL_ANCHOR_RANGE)
                {
                    _objectiveSafetyReason = "retreat destination is too far from a ship in this group.";
                    return false;
                }
                alreadyInside |= distance <= radius;
            }
            // Strategic areas ignore transient reservations (including this fleet's own positions).
            // Tactical formation placement still enforces ship clearance on the issued orders.
            if (!escaping && !alreadyInside &&
                _navigation.IsPositionClear(destination, clearance, includeReservations: false) &&
                !_navigation.IsPositionClear(destination, clearance, includeReservations: true))
            {
                _group.AppendCaptureReason("transientReservation: ship reservations, including own fleet, ignored for strategic fit.");
            }

            if (!alreadyInside && !_navigation.IsPositionClear(destination, clearance, includeReservations: false))
            {
                bool hasClearPoint = false;
                for (int i = 0; i < 4; i++)
                {
                    float angle = i * Mathf.PI * 0.5f;
                    Vector3 point = destination + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius * 0.5f;
                    hasClearPoint |= _navigation.IsPositionClear(point, clearance, includeReservations: false);
                }
                if (!hasClearPoint)
                {
                    _objectiveSafetyReason = "obstacle: no clear point fits the capturing ships.";
                    return false;
                }
            }
            if (GetIonRisk(destination) > GetIonRisk(origin))
            {
                _objectiveSafetyReason = "destination ion cost exceeds the current position.";
                return false;
            }
            // A retreat ends where reinforcements land and shields recover: never inside a nebula or ion storm.
            if (escaping && IsInHazard(destination))
            {
                _objectiveSafetyReason = "retreat destination lies in a hazard.";
                return false;
            }
            if (!escaping && objectiveId != null && EnemyZoneGeometry.PlanarDistance(origin, destination) <= Mathf.Epsilon)
            {
                ForceComposition cachedThreat = _teamPicture.GetOrBuildObjectiveThreat(objectiveId, destination, radius);
                return IsThreatSafe(cachedThreat, safetyScale, escaping);
            }
            return IsRouteSafe(origin, destination, radius, escaping, safetyScale);
        }

        /// <summary>
        /// Hard reachability only: a clear point in the objective fits the group. Hazards never block a capture.
        /// Hostile strength is the zone verdict's job.
        /// </summary>
        internal bool IsDestinationReachable(Vector3 origin, Vector3 destination, float radius)
        {
            _objectiveSafetyReason = "";
            if (_group.OwnShips.Count == 0)
            {
                _objectiveSafetyReason = "no ships are available.";
                return false;
            }
            float clearance = float.MaxValue;
            bool alreadyInside = false;
            foreach (IShipEntity ship in _group.OwnShips)
            {
                clearance = Mathf.Min(clearance, ship.NavigationRadius);
                alreadyInside |= EnemyZoneGeometry.PlanarDistance(ship.WorldPosition, destination) <= radius;
            }
            if (!alreadyInside && !_navigation.IsPositionClear(destination, clearance, includeReservations: false))
            {
                bool hasClearPoint = false;
                for (int i = 0; i < 4; i++)
                {
                    float angle = i * Mathf.PI * 0.5f;
                    Vector3 point = destination + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius * 0.5f;
                    hasClearPoint |= _navigation.IsPositionClear(point, clearance, includeReservations: false);
                }
                if (!hasClearPoint)
                {
                    _objectiveSafetyReason = "obstacle: no clear point fits the capturing ships.";
                    return false;
                }
            }
            // User 2026-12-07: captures stay as they are in hazards; no ion test here (it read 0 since hazards stopped
            // costing path, so capture behaviour is unchanged).
            return true;
        }

        internal Vector3? FindRetreatAnchor(Vector3 origin, GameEntity ownBase)
        {
            if (_group.OwnShips.Count == 0)
            {
                return null;
            }

            return _recovery.FindRetreatAnchor(origin, ownBase != null,
                (position, radius) => IsObjectiveSafe(origin, position, radius, true));
        }

        /// <summary>
        /// Where an outmatched group pulls back to: the nearest uncontested team-held zone with no known hostile near
        /// it, otherwise home. Null (fight in place) while defending the station or a held zone, with no local fight,
        /// when already at the point, or when a force the group cannot beat stands ahead on the way back (cut off).
        /// </summary>
        /// <param name="losingFight">The fight turned against the group (<see cref="EnemyStrategicDecisionModel.IsLosingFight(float, float)"/>):
        /// it pulls back even under fire.</param>
        internal Vector3? FindWithdrawPoint(Vector3 origin, Vector3 home, bool losingFight = false)
        {
            if (_group.OwnShips.Count == 0 || _group.LocalThreatForce.IsEmpty || _stationPressure.HasPressure)
            {
                return null;
            }
            // N4 (2026-11-30 battle): a fleet already under the hostiles' guns dies on the way out (9 ships lost
            // retreating at 150 s); it fights where it stands instead. A fight already lost is left anyway (user
            // 2026-12-05: staying blocked every losing-fight pull-back, 19 of 32 in the spectator runs).
            if (!losingFight && IsFleetUnderFire(BattleClock.CurrentElapsed))
            {
                return null;
            }

            foreach (AiWorldSnapshot.Entry station in _worldSnapshot.Bases)
            {
                if (_playerRoster.IsAllied(_owner.Id, station.Owner) &&
                    EnemyZoneGeometry.PlanarDistance(origin, station.Position) <= LOCAL_ENGAGEMENT_RADIUS)
                {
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
                    return null;
                }

                if (_zoneObjectives.HasHostileNear(zone.Center, zone.Radius))
                {
                    continue;
                }
                // A withdrawal ends where reinforcements land and shields recover: not at a relay inside a hazard.
                if (IsInHazard(zone.Center))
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
            if (!best.HasValue || bestDistance <= FleetCohesion.RADIUS || IsCutOff(origin, best.Value))
            {
                return null;
            }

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
            _teamPicture.BuildKnownFromConfident(_objectiveThreat, _includeWithdrawBlocker);
            return !_objectiveThreat.IsEmpty && CombatMatchup.Advantage(_group.OwnForce, _objectiveThreat) <=
                EnemyAiDifficultyProfile.Get(_owner.Difficulty).RetreatAdvantage;
        }

        private bool IncludeDefender(HostileSighting sighting)
        {
            Vector3 offset = ToVector(sighting.Position) - _defenderCenter;
            offset.y = 0f;
            return _playerRoster.IsHostile(_owner.Id, sighting.Owner) &&
                offset.sqrMagnitude <= LOCAL_ENGAGEMENT_RADIUS * LOCAL_ENGAGEMENT_RADIUS;
        }

        /// <summary>
        /// G6.3: the destination when the straight route is safe or short; else the first waypoint beside the route
        /// midpoint from which both legs are safe; else the destination (the transit order fights through).
        /// </summary>
        private Vector3 GetRouteVia(Vector3 origin, Vector3 destination)
        {
            Vector3 segment = destination - origin;
            segment.y = 0f;
            float length = segment.magnitude;
            if (length < 2f * LOCAL_ENGAGEMENT_RADIUS)
            {
                return destination;
            }

            string reason = _objectiveSafetyReason;
            try
            {
                if (IsRouteSafe(origin, destination, 0f, false))
                {
                    return destination;
                }

                Vector3 side = new Vector3(-segment.z, 0f, segment.x) / length;
                Vector3 middle = origin + segment * 0.5f;
                foreach (float offset in DETOUR_OFFSETS)
                {
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        Vector3 via = middle + side * (sign * offset * LOCAL_ENGAGEMENT_RADIUS);
                        if (_navigation.IsPositionClear(via, 0f, includeReservations: false) &&
                            IsRouteSafe(origin, via, 0f, false) && IsRouteSafe(via, destination, 0f, false))
                        {
                            return via;
                        }
                    }
                }

                return destination;
            }
            finally
            {
                _objectiveSafetyReason = reason;
            }
        }

        /// <summary>Known hostiles at the origin, along the route or near the destination are beatable.</summary>
        private bool IsRouteSafe(Vector3 origin, Vector3 destination, float radius, bool escaping, float safetyScale = 1f)
        {
            _routeOrigin = origin;
            _routeDestination = destination;
            _routeSegment = destination - origin;
            _routeSegment.y = 0f;
            _routeDestinationRadius = LOCAL_ENGAGEMENT_RADIUS + radius;
            _routeEscaping = escaping;
            if (IsInsideStaticDefense(origin, destination, radius))
            {
                _objectiveSafetyReason = "hostile: the route or destination is inside a visible static defense range.";
                return false;
            }
            _teamPicture.BuildKnownFromConfident(_objectiveThreat, _includeRouteThreat);
            if (escaping && !_objectiveThreat.IsEmpty)
            {
                _objectiveSafetyReason = "hostile: the retreat route crosses a known force.";
                return false;
            }
            return IsThreatSafe(_objectiveThreat, safetyScale, escaping);
        }

        /// <summary>
        /// Armed hostile structures (satellites, defend platforms) are not units, so intel never lists them. G6.3: a
        /// relay a hostile human holds spawns fresh ships, so the route keeps out of it unless it is the destination.
        /// </summary>
        private bool IsInsideStaticDefense(Vector3 origin, Vector3 destination, float radius)
        {
            IReadOnlyList<AiWorldSnapshot.Entry> structures = _worldSnapshot.RaidStructures;
            Vector3 segment = destination - origin;
            segment.y = 0f;
            float lengthSquared = segment.sqrMagnitude;
            IReadOnlyList<ReinforcementZone> zones = _zones.Zones;
            for (int i = 0; i < zones.Count; i++)
            {
                ReinforcementZone zone = zones[i];
                if (zone.Owner.IsNone || !_playerRoster.IsHostile(_owner.Id, zone.Owner) ||
                    _playerRoster.Get(zone.Owner).IsAi ||
                    EnemyZoneGeometry.PlanarDistance(destination, zone.Center) <= zone.Radius + radius)
                {
                    continue;
                }

                Vector3 offset = zone.Center - origin;
                offset.y = 0f;
                float t = lengthSquared > 0f ? Mathf.Clamp01(Vector3.Dot(offset, segment) / lengthSquared) : 0f;
                if (EnemyZoneGeometry.PlanarDistance(zone.Center, origin + segment * t) <= zone.Radius + radius)
                {
                    return true;
                }
            }
            for (int i = 0; i < structures.Count; i++)
            {
                AiWorldSnapshot.Entry entry = structures[i];
                if (!EnemyStructureScan.IsArmedHostileStructure(entry, _playerRoster, _vision, _owner.Id))
                {
                    continue;
                }

                Vector3 offset = entry.Position - origin;
                offset.y = 0f;
                float t = lengthSquared > 0f ? Mathf.Clamp01(Vector3.Dot(offset, segment) / lengthSquared) : 0f;
                if (EnemyZoneGeometry.PlanarDistance(entry.Position, origin + segment * t) <=
                    EnemyZoneObjectiveCollector.STATIC_DEFENSE_REACH + radius)
                {
                    return true;
                }
            }
            return false;
        }

        private bool IsThreatSafe(ForceComposition threat, float safetyScale, bool escaping)
        {
            if (threat.IsEmpty)
            {
                return true;
            }

            float advantage = CombatMatchup.Advantage(_group.GroupScoped ? _group.OwnForce : _group.LocalOwnForce, threat);
            float threshold = EnemyAiDifficultyProfile.Get(_owner.Difficulty).RetreatAdvantage * safetyScale;
            if (advantage > threshold)
            {
                return true;
            }

            _objectiveSafetyReason = $"hostile: known route/local force advantage {advantage:F2} <= safety threshold {threshold:F2}.";
            return false;
        }

        private bool IncludeRouteThreat(HostileSighting sighting)
        {
            if (!_playerRoster.IsHostile(_owner.Id, sighting.Owner))
            {
                return false;
            }

            Vector3 position = ToVector(sighting.Position);
            Vector3 offset = position - _routeOrigin;
            offset.y = 0f;
            float lengthSquared = _routeSegment.sqrMagnitude;
            float t = lengthSquared > 0f ? Mathf.Clamp01(Vector3.Dot(offset, _routeSegment) / lengthSquared) : 0f;
            // Hostiles behind a withdrawing fleet can be left behind; hostiles on its approach cannot.
            if (_routeEscaping && Vector3.Dot(offset, _routeSegment) < 0f)
            {
                return false;
            }

            bool nearDestination = EnemyZoneGeometry.PlanarDistance(position, _routeDestination) <= _routeDestinationRadius;
            bool alongRoute = EnemyZoneGeometry.PlanarDistance(position, _routeOrigin + _routeSegment * t) <= LOCAL_ENGAGEMENT_RADIUS;
            return nearDestination || alongRoute;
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
                        !_entityLocator.TryGetEntity(sighting.EntityId, out GameEntity hostile) ||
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
