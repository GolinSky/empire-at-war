using System;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using System.Collections.Generic;
using UnityEngine;
using static EmpireAtWar.Battle.Navigation.FormationConversion;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// <see cref="EnemySquadronCommander"/>'s roaming wings: the patrol wing with its spawn beacon, and the scout.
    /// </summary>
    internal sealed class EnemyWingPatrol
    {
        /// <summary>Group A gives one wing to the patrol only while it keeps more than this many.</summary>
        private const int PATROL_SPARE_GROUP_WINGS = 4;
        /// <summary>The patrol wing reacts to hostile ships this close (its vision plus known intel).</summary>
        private const float PATROL_SIGHT_RADIUS = 1200f;
        private const float BEACON_STEP = 200f;
        private const float BEACON_RELAY_CLEARANCE = 1000f;
        private const float BEACON_SHIP_CLEARANCE = 1200f;
        private const float BEACON_HOLD_SECONDS = 60f;
        private const float BEACON_ARRIVED_RADIUS = 150f;

        private readonly EnemyWingAssignments _assignments;
        private readonly PlayerSlot _owner;
        private readonly IReadOnlyList<IEnemyCaptureObjectiveSource> _captureSources;
        private readonly IReinforcementZoneSource _zones;
        private readonly IEntityLocator _entityLocator;
        private readonly IPlayerRoster _playerRoster;
        private readonly IEnemyStructurePlacementService _structurePlacement;
        private readonly HostileIntelModel _intel;
        private readonly EnemyPatrolService _patrol;
        private readonly EnemyPatrolSafety _patrolSafety;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly List<ISquadronFacade> _scoutPool = new List<ISquadronFacade>();
        private readonly List<Vector3> _seenShips = new List<Vector3>();
        private Vector3? _beacon;
        private float _beaconUntil;

        internal EnemyWingPatrol(
            EnemyWingAssignments assignments,
            PlayerSlot owner,
            IReadOnlyList<IEnemyCaptureObjectiveSource> captureSources,
            IReinforcementZoneSource zones,
            IEntityLocator entityLocator,
            IPlayerRoster playerRoster,
            IEnemyStructurePlacementService structurePlacement,
            HostileIntelModel intel,
            EnemyPatrolService patrol,
            EnemyPatrolSafety patrolSafety,
            AiWorldSnapshot worldSnapshot)
        {
            _assignments = assignments;
            _owner = owner;
            _captureSources = captureSources;
            _zones = zones;
            _entityLocator = entityLocator;
            _playerRoster = playerRoster;
            _structurePlacement = structurePlacement;
            _intel = intel;
            _patrol = patrol;
            _patrolSafety = patrolSafety;
            _worldSnapshot = worldSnapshot;
        }

        internal bool TryGetSpawnBeacon(out Vector3 position)
        {
            position = _beacon ?? default;
            return _assignments.PatrolWing != null && _beacon.HasValue &&
                   PlanarDistanceSquared(_assignments.PatrolWing.WorldPosition, position) <=
                   BEACON_ARRIVED_RADIUS * BEACON_ARRIVED_RADIUS;
        }

        /// <summary>
        /// From level 2 one fighter or interceptor wing patrols: a free ungrouped wing first (a purchase made for it),
        /// else a spare wing of group A while it keeps more than <see cref="PATROL_SPARE_GROUP_WINGS"/>.
        /// </summary>
        internal void UpdatePatrolWing()
        {
            if (!_assignments.WingPatrolEnabled)
            {
                ReleasePatrolWing("disabled");
                return;
            }
            if (_assignments.PatrolWing != null) return;
            Dictionary<ISquadronFacade, CommandedSquadron> squadrons = _assignments.Squadrons;
            foreach (KeyValuePair<ISquadronFacade, CommandedSquadron> pair in squadrons)
                if (EnemyWingAssignments.IsFree(pair.Value) && !pair.Value.IsHangarLaunched &&
                    !_assignments.IsGrouped(pair.Key) && IsPatrolClass(pair.Value.Profile.ShipClass))
                {
                    AssignPatrolWing(pair.Key, "free");
                    return;
                }
            EnemyWingGroup centreGroup = _assignments.CentreGroup;
            if (centreGroup.Members.Count <= PATROL_SPARE_GROUP_WINGS) return;
            for (int i = centreGroup.Members.Count - 1; i >= 0; i--)
            {
                ISquadronFacade wing = centreGroup.Members[i];
                if (squadrons[wing].IsHangarLaunched || !IsPatrolClass(squadrons[wing].Profile.ShipClass)) continue;
                centreGroup.Members.RemoveAt(i);
                AssignPatrolWing(wing, "groupA");
                return;
            }
        }

        internal void ReleasePatrolWing(string reason)
        {
            ISquadronFacade patrolWing = _assignments.PatrolWing;
            if (patrolWing == null) return;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "patrolWing",
                $"wing={patrolWing.EntityId};action=released;reason={reason}");
            _patrol.Release($"squadron:{patrolWing.EntityId}");
            _assignments.PatrolWing = null;
            _beacon = null;
        }

        /// <summary>
        /// The patrol wing visits stale map points. When it meets hostile ships it pulls back toward home to a spawn
        /// beacon (outside hostile block circles, away from hostile relays and the ships) and holds there, so new
        /// ships can arrive beside it.
        /// </summary>
        internal void IssuePatrolOrder(ISquadronFacade wing)
        {
            float now = Time.time;
            CollectSeenShips(now);
            if (_beacon is Vector3 held && (now >= _beaconUntil || !IsBeaconSafe(held))) _beacon = null;
            if (_beacon == null && SeesHostileShip(wing.WorldPosition) &&
                TryFindBeacon(wing.WorldPosition, out Vector3 beacon))
            {
                _beacon = beacon;
                _beaconUntil = now + BEACON_HOLD_SECONDS;
                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "spawnBeacon", FormattableString.Invariant(
                    $"wing={wing.EntityId};beacon=({beacon.x:F0} {beacon.z:F0});ships={_seenShips.Count}"));
            }
            if (_beacon is Vector3 point)
            {
                _entityLocator.GetEntity(wing.EntityId).GetFacade<IMoveFacade>().MoveTo(point);
                return;
            }
            Vector3 origin = wing.WorldPosition;
            if (_patrol.TryGetTarget($"squadron:{wing.EntityId}", origin,
                    target => _patrolSafety.IsObjectiveSafe(wing.EntityId, origin, target, 0f, false),
                    out Vector3 patrolTarget))
                wing.AttackMoveTo(patrolTarget);
            else
                wing.AttackMoveTo(_assignments.GetHome(_worldSnapshot, _owner.Id));
        }

        /// <summary>
        /// One non-escort squadron scouts: first a zone the ships wait to attack (W68), then for build space when none
        /// is visible, otherwise to refresh the team's most valuable stale intel, or to find the enemy at its nearest base
        /// when nothing is known. A zone scout may take a group A wing and the last capture wing.
        /// </summary>
        internal void AssignScout(int captureWings)
        {
            ISquadronFacade previous = _assignments.Scout;
            _assignments.Scout = null;
            EnemyWingGroup centreGroup = _assignments.CentreGroup;
            Dictionary<ISquadronFacade, CommandedSquadron> squadrons = _assignments.Squadrons;
            // Ungrouped wings scout when they are surplus. Group wings scout only for build space, while group A
            // keeps at least one wing capturing.
            _scoutPool.Clear();
            _scoutPool.AddRange(_assignments.CaptureSquadrons);
            int keep = captureWings;
            if (_scoutPool.Count == 0 && !_structurePlacement.TryGetPosition(out _) &&
                _structurePlacement.TryGetScoutTarget(out _))
            {
                foreach (ISquadronFacade wing in centreGroup.Members)
                    if (!_assignments.Raids.ContainsKey(wing)) _scoutPool.Add(wing);
                keep = 1;
            }
            if (_assignments.ZoneScoutTarget.HasValue)
            {
                if (_scoutPool.Count == 0)
                    foreach (ISquadronFacade wing in centreGroup.Members)
                        if (!_assignments.Raids.ContainsKey(wing)) _scoutPool.Add(wing);
                keep = 0;
            }
            if (_scoutPool.Count == 0 ||
                _assignments.CaptureAssignments.HasTargets && _scoutPool.Count <= keep ||
                _assignments.StationDefense.HasValue)
            {
                if (previous != null) _patrol.Release($"squadron:{previous.EntityId}");
                return;
            }

            float closest = float.MaxValue;
            foreach (ISquadronFacade squadron in _scoutPool)
            {
                float distance = (squadron.WorldPosition - _assignments.ScoutTarget).sqrMagnitude;
                if (!squadrons[squadron].IsHangarLaunched && distance < closest)
                {
                    closest = distance;
                    _assignments.Scout = squadron;
                }
            }
            if (previous != null && _scoutPool.Contains(previous) && !squadrons[previous].IsHangarLaunched)
                _assignments.Scout = previous;
            ISquadronFacade candidate = _assignments.Scout;
            if (_assignments.Scout != null)
            {
                bool found = TryGetScoutTarget(_assignments.Scout, out Vector3 scoutTarget);
                _assignments.ScoutTarget = scoutTarget;
                if (!found) _assignments.Scout = null;
            }
            if (previous != null && previous != _assignments.Scout && previous != candidate)
                _patrol.Release($"squadron:{previous.EntityId}");
        }

        private static bool IsPatrolClass(ShipClass shipClass) =>
            shipClass == ShipClass.Fighter || shipClass == ShipClass.Interceptor;

        private void AssignPatrolWing(ISquadronFacade wing, string source)
        {
            _assignments.PatrolWing = wing;
            _beacon = null;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "patrolWing",
                $"wing={wing.EntityId};action=assigned;source={source}");
        }

        private void CollectSeenShips(float now)
        {
            _seenShips.Clear();
            foreach (HostileSighting sighting in _intel.Sightings)
                if (sighting.UnitTypeId.IsShip && _playerRoster.IsHostile(_owner.Id, sighting.Owner) &&
                    _intel.GetConfidence(sighting, now) > 0f)
                    _seenShips.Add(ToVector(sighting.Position));
        }

        private bool SeesHostileShip(Vector3 position)
        {
            foreach (Vector3 ship in _seenShips)
                if (PlanarDistanceSquared(ship, position) <= PATROL_SIGHT_RADIUS * PATROL_SIGHT_RADIUS) return true;
            return false;
        }

        /// <summary>The first point toward home, in <see cref="BEACON_STEP"/> steps, that is a safe beacon.</summary>
        private bool TryFindBeacon(Vector3 origin, out Vector3 beacon)
        {
            Vector3 toHome = _assignments.GetHome(_worldSnapshot, _owner.Id) - origin;
            toHome.y = 0f;
            float length = toHome.magnitude;
            Vector3 direction = length > 0f ? toHome / length : Vector3.zero;
            for (float travelled = 0f; travelled <= length; travelled += BEACON_STEP)
            {
                beacon = origin + direction * travelled;
                beacon.y = 0f;
                if (IsBeaconSafe(beacon)) return true;
            }
            beacon = default;
            return false;
        }

        private bool IsBeaconSafe(Vector3 point)
        {
            if (!_patrolSafety.IsOutsideHostileBlock(point)) return false;
            foreach (ReinforcementZone zone in _zones.Zones)
                if (_playerRoster.IsHostile(_owner.Id, zone.Owner) &&
                    PlanarDistanceSquared(zone.Center, point) < BEACON_RELAY_CLEARANCE * BEACON_RELAY_CLEARANCE)
                    return false;
            foreach (Vector3 ship in _seenShips)
                if (PlanarDistanceSquared(ship, point) < BEACON_SHIP_CLEARANCE * BEACON_SHIP_CLEARANCE) return false;
            return true;
        }

        private bool TryGetScoutTarget(ISquadronFacade scout, out Vector3 target)
        {
            if (_assignments.ZoneScoutTarget is Vector3 zone)
            {
                target = zone;
                return true;
            }
            Vector3 origin = scout.WorldPosition;
            foreach (IEnemyCaptureObjectiveSource source in _captureSources)
                if (source is AllyAiMarkerSource markers &&
                    markers.TryGetScoutTarget(out target)) return true;
            if (!_structurePlacement.TryGetPosition(out _) &&
                _structurePlacement.TryGetScoutTarget(out target))
            {
                return true;
            }

            if (_patrol.TryGetTarget($"squadron:{scout.EntityId}", origin,
                    point => _patrolSafety.IsObjectiveSafe(scout.EntityId, origin, point, 0f, false), out target))
            {
                return true;
            }

            target = default;
            return _intel.Sightings.Count == 0 && TryGetNearestHostileBase(out target);
        }

        private bool TryGetNearestHostileBase(out Vector3 position)
        {
            position = default;
            float closest = float.MaxValue;
            Vector3 origin = default;
            foreach (ISquadronFacade squadron in _assignments.Squadrons.Keys)
            {
                origin = squadron.WorldPosition;
                break;
            }

            // Station locations are part of the map, so the AI may head for them without having seen them.
            IReadOnlyList<AiWorldSnapshot.Entry> bases = _worldSnapshot.Bases;
            for (int i = 0; i < bases.Count; i++)
            {
                AiWorldSnapshot.Entry entry = bases[i];
                if (!_playerRoster.IsHostile(_owner.Id, entry.Owner))
                {
                    continue;
                }

                float distance = (entry.Position - origin).sqrMagnitude;
                if (distance < closest)
                {
                    closest = distance;
                    position = entry.Position;
                }
            }

            return closest < float.MaxValue;
        }

        private static float PlanarDistanceSquared(Vector3 a, Vector3 b)
        {
            Vector3 offset = a - b;
            offset.y = 0f;
            return offset.sqrMagnitude;
        }
    }
}
