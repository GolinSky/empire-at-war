using EmpireAtWar.Battle.Entities.SpaceStations;
using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using UnityEngine;
using Random = UnityEngine.Random;

namespace EmpireAtWar.Battle.Entities.Ships
{
    public sealed class ShipSpawnPoints : IShipSpawnPoints
    {
        private const int MAX_RANDOM_SPAWN_ATTEMPTS = 100;
        private const int REAR_SECTOR_ATTEMPTS = 36;
        /// <summary>A forward landing blocks its point this long; the hyperspace jump lasts well under it.</summary>
        public const float FORWARD_LANDING_SECONDS = 2f;
        private static readonly float[] REAR_RING_SCALES = { 1f, 1.5f, 2f, 3f };
        /// <summary>A front-line defense landing stands at most this share of the way from the station to the attackers.</summary>
        private const float FRONT_MAX_SHARE = 0.45f;
        /// <summary>Half the arc around the attackers' bearing a front-line defense landing may use (40°).</summary>
        private const float FRONT_HALF_ARC = 40f * Mathf.Deg2Rad;

        private readonly IReinforcementZoneSource _zoneSource;
        private readonly IReinforcementZonesSystem _zones;
        private readonly IReinforcementSpawnRule _spawnRule;
        private readonly IPlayerRelations _relations;
        private readonly ReinforcementZoneData _data;
        private readonly IEntityLocator _entities;
        private readonly IShipSpawnClearance _clearance;
        private readonly BattleClock _clock;
        private readonly ISpawnFacing _spawnFacing;
        private readonly List<Vector3> _stationPositions = new List<Vector3>();
        private readonly List<(Vector3 Position, float Radius, bool Station)> _targetedAnchors =
            new List<(Vector3, float, bool)>();

        private readonly List<Vector3> _anchors = new List<Vector3>();
        private readonly List<Vector3> _openUnits = new List<Vector3>();
        // Forward points: bounds, hazard, vision and hostile block circle, then the hull; no reachability.
        private readonly Func<Vector3, bool> _isForwardOpen;
        private readonly Func<Vector3, bool> _isForwardClear;
        // Hulls fly at per-type heights, so the 3D hull test lets two types land on one point; forward points also
        // keep the top-down footprint of standing ships and of ships still jumping in apart.
        private readonly List<(Vector3 Position, float Radius, float Until)> _forwardLandings =
            new List<(Vector3, float, float)>();
        private PlayerId _forwardOwner;
        private ShipType _forwardShip;
        private ShipLandingFacing _forwardFacing;
        private float _forwardRadius;

        public ShipSpawnPoints(
            IReinforcementZoneSource zoneSource,
            IReinforcementZonesSystem zones,
            IReinforcementSpawnRule spawnRule,
            IPlayerRelations relations,
            ReinforcementZoneData data,
            IEntityLocator entities, IShipSpawnClearance clearance, BattleClock clock, ISpawnFacing spawnFacing)
        {
            _entities = entities;
            _clearance = clearance;
            _clock = clock;
            _spawnFacing = spawnFacing;
            _zoneSource = zoneSource;
            _zones = zones;
            _spawnRule = spawnRule;
            _relations = relations;
            _data = data;
            _isForwardOpen = point => _spawnRule.IsOpen(_forwardOwner, point);
            _isForwardClear = point => IsHullClear(_forwardOwner, _forwardShip, point, _forwardFacing) &&
                                       IsPlanarFree(point);
        }

        public bool TryGetRandomSpawnPosition(PlayerId owner, ShipType shipType, ShipLandingFacing facing,
            out Vector3 position)
        {
            // The front line first: relays held by the owner's team, where hostiles cannot arrive.
            _anchors.Clear();
            foreach (ReinforcementZone relay in _zoneSource.Zones)
            {
                if (_relations.IsAllied(relay.Owner, owner)) _anchors.Add(relay.Center);
            }

            return TryFindOpenPosition(owner, shipType, _data.RelaySpawnBlockRadius, facing, out position) ||
                   TryGetDefaultZoneSpawnPosition(owner, shipType, facing, out position);
        }

        public bool TryGetSpawnPositionNear(PlayerId owner, ShipType shipType, Vector3 target, ShipLandingFacing facing,
            out Vector3 position)
        {
            _targetedAnchors.Clear();
            CollectStationPositions(owner);
            foreach (Vector3 station in _stationPositions)
                _targetedAnchors.Add((station, _data.HomeAreaRadius, true));
            foreach (ReinforcementZone relay in _zoneSource.Zones)
                if (_relations.IsAllied(relay.Owner, owner))
                    _targetedAnchors.Add((relay.Center, _data.RelaySpawnBlockRadius, false));
            if (_zones.TryGetDefaultZoneCenter(owner, out Vector3 home))
                _targetedAnchors.Add((home, _data.HomeAreaRadius, false));

            _targetedAnchors.Sort((a, b) =>
            {
                int byDistance = (a.Position - target).sqrMagnitude.CompareTo((b.Position - target).sqrMagnitude);
                return byDistance != 0 ? byDistance : b.Station.CompareTo(a.Station);
            });
            foreach (var anchor in _targetedAnchors)
            {
                _anchors.Clear();
                _anchors.Add(anchor.Position);
                if (TryFindOpenPosition(owner, shipType, anchor.Radius, facing, out position)) return true;
            }
            position = default;
            return false;
        }

        public bool TryGetSpawnPositionNearUnits(PlayerId owner, ShipType shipType, IReadOnlyList<Vector3> units,
            Vector3 awayFrom, ShipLandingFacing facing, out Vector3 position, out ForwardSpawnAttempt attempt)
        {
            _forwardOwner = owner;
            _forwardShip = shipType;
            _forwardFacing = facing;
            _forwardRadius = _clearance.GetPlanarRadius(shipType);
            float now = _clock.Elapsed;
            _forwardLandings.RemoveAll(landing => landing.Until <= now);
            if (!ForwardSpawnRing.TryFind(OpenUnits(units), awayFrom, _isForwardOpen, _isForwardClear, out position,
                    out attempt)) return false;
            _forwardLandings.Add((position, _forwardRadius, now + FORWARD_LANDING_SECONDS));
            return true;
        }

        public bool TryGetFlankSpawnPosition(PlayerId owner, ShipType shipType, IReadOnlyList<Vector3> units,
            Vector3 enemyCenter, ShipLandingFacing facing, out Vector3 position)
        {
            _forwardOwner = owner;
            _forwardShip = shipType;
            _forwardFacing = facing;
            _forwardRadius = _clearance.GetPlanarRadius(shipType);
            float now = _clock.Elapsed;
            _forwardLandings.RemoveAll(landing => landing.Until <= now);
            if (!ForwardSpawnRing.TryFindFlank(OpenUnits(units), enemyCenter, _isForwardOpen, _isForwardClear,
                    out position))
                return false;
            _forwardLandings.Add((position, _forwardRadius, now + FORWARD_LANDING_SECONDS));
            return true;
        }

        /// <summary>
        /// User 2026-12-07: units standing where nothing may land (a nebula, an ion storm, a hostile block circle) are
        /// no anchors: their ring points nearly always fail and the ship fell back to the far rear.
        /// </summary>
        private IReadOnlyList<Vector3> OpenUnits(IReadOnlyList<Vector3> units)
        {
            _openUnits.Clear();
            for (int i = 0; i < units.Count; i++)
                if (_spawnRule.IsOpen(_forwardOwner, units[i])) _openUnits.Add(units[i]);
            return _openUnits;
        }

        /// <summary>No ship of any height, standing or still landing, overlaps the point seen from above.</summary>
        private bool IsPlanarFree(Vector3 point)
        {
            foreach (var landing in _forwardLandings)
                if (IsWithin(point, landing.Position, _forwardRadius + landing.Radius)) return false;
            foreach (IEntity entity in _entities.Entities)
            {
                if (!entity.TryGetFacade(out IUnitTypeFacade unit) || !unit.UnitTypeId.IsShip ||
                    entity.Status.IsDestroyed) continue;
                Vector3 ship = entity.GetFacade<IEntityTransformFacade>().Transform.position;
                if (IsWithin(point, ship, _forwardRadius + _clearance.GetPlanarRadius(unit.UnitTypeId.ShipType)))
                    return false;
            }
            return true;
        }

        private static bool IsWithin(Vector3 a, Vector3 b, float distance)
        {
            float x = a.x - b.x;
            float z = a.z - b.z;
            return x * x + z * z < distance * distance;
        }

        public float GetHullRadius(ShipType shipType) => _clearance.GetPlanarRadius(shipType);

        public bool TryGetDefaultZoneSpawnPosition(PlayerId owner, ShipType shipType, ShipLandingFacing facing,
            out Vector3 position)
        {
            _anchors.Clear();
            if (_zones.TryGetDefaultZoneCenter(owner, out Vector3 home)) _anchors.Add(home);
            return TryFindOpenPosition(owner, shipType, _data.HomeAreaRadius, facing, out position);
        }

        public bool TryGetStationSpawnPosition(PlayerId owner, ShipType shipType, ShipLandingFacing facing,
            out Vector3 position)
        {
            CollectStationPositions(owner);
            // The station nearest the home zone is the usual arrival point; later ones take over when it is lost or blocked.
            Vector3 reference = _zones.TryGetDefaultZoneCenter(owner, out Vector3 home) ? home : Vector3.zero;
            _stationPositions.Sort((a, b) => (a - reference).sqrMagnitude.CompareTo((b - reference).sqrMagnitude));
            foreach (Vector3 station in _stationPositions)
            {
                _anchors.Clear();
                _anchors.Add(station);
                if (TryFindOpenPosition(owner, shipType, _data.HomeAreaRadius, facing, out position)) return true;
            }

            position = default;
            return false;
        }

        public bool TryGetRearSpawnPosition(PlayerId owner, ShipType shipType, Vector3 anchor,
            PlacementThreatSnapshot threats, bool requireThreatSafety, ShipLandingFacing facing, out Vector3 position)
        {
            float baseRadius = _data.HomeAreaRadius;
            float maxRadius = baseRadius * REAR_RING_SCALES[REAR_RING_SCALES.Length - 1];
            var centroid = threats.GetLocalCentroid(anchor.x, anchor.z, maxRadius);
            Vector2 towardThreat = new Vector2(centroid.X - anchor.x, centroid.Z - anchor.z);
            float threatAngle = towardThreat.sqrMagnitude > 1e-6f
                ? Mathf.Atan2(towardThreat.y, towardThreat.x)
                : 0f;
            float rearAngle = threatAngle + Mathf.PI;

            for (int sector = 0; sector < 3; sector++)
            {
                for (int ring = 0; ring < REAR_RING_SCALES.Length; ring++)
                {
                    float inner = ring == 0 ? 0f : REAR_RING_SCALES[ring - 1] * baseRadius;
                    float outer = REAR_RING_SCALES[ring] * baseRadius;
                    float innerSq = inner * inner;
                    float outerSq = outer * outer;
                    for (int attempt = 0; attempt < REAR_SECTOR_ATTEMPTS; attempt++)
                    {
                        float distance = Mathf.Sqrt(Random.Range(innerSq, outerSq));
                        float angle = SampleSectorAngle(sector, rearAngle, threatAngle);
                        position = new Vector3(
                            anchor.x + Mathf.Cos(angle) * distance,
                            0f,
                            anchor.z + Mathf.Sin(angle) * distance);
                        if ((!requireThreatSafety || threats.IsSafe(position.x, position.z, 0f)) &&
                            CanLand(owner, shipType, position, facing))
                        {
                            return true;
                        }
                    }
                }
            }

            position = default;
            return false;
        }

        public bool TryGetWideDefenseSpawnPosition(PlayerId owner, ShipType shipType, Vector3 anchor,
            PlacementThreatSnapshot threats, ShipLandingFacing facing, out Vector3 position)
        {
            float baseRadius = _data.HomeAreaRadius;
            float maxRadius = baseRadius * REAR_RING_SCALES[REAR_RING_SCALES.Length - 1];
            var centroid = threats.GetLocalCentroid(anchor.x, anchor.z, maxRadius);
            var threatCenter = new Vector2(centroid.X, centroid.Z);
            Vector2 towardThreat = threatCenter - new Vector2(anchor.x, anchor.z);
            float threatAngle = towardThreat.sqrMagnitude > 1e-6f
                ? Mathf.Atan2(towardThreat.y, towardThreat.x)
                : 0f;
            float rearAngle = threatAngle + Mathf.PI;

            bool found = false;
            float bestDistance = float.NegativeInfinity;
            position = default;
            for (int sector = 0; sector < 3; sector++)
            {
                for (int ring = REAR_RING_SCALES.Length - 1; ring >= 0; ring--)
                {
                    float inner = ring == 0 ? 0f : REAR_RING_SCALES[ring - 1] * baseRadius;
                    float outer = REAR_RING_SCALES[ring] * baseRadius;
                    float innerSq = inner * inner;
                    float outerSq = outer * outer;
                    for (int attempt = 0; attempt < REAR_SECTOR_ATTEMPTS; attempt++)
                    {
                        float distance = Mathf.Sqrt(Random.Range(innerSq, outerSq));
                        float angle = SampleSectorAngle(sector, rearAngle, threatAngle);
                        var candidate = new Vector3(
                            anchor.x + Mathf.Cos(angle) * distance,
                            0f,
                            anchor.z + Mathf.Sin(angle) * distance);
                        if (!CanLaunchDefense(owner, shipType, candidate, facing)) continue;
                        float threatDistance = (new Vector2(candidate.x, candidate.z) - threatCenter).sqrMagnitude;
                        if (threatDistance <= bestDistance) continue;
                        bestDistance = threatDistance;
                        position = candidate;
                        found = true;
                    }
                }

                if (found) return true;
            }

            return false;
        }


        /// <summary>
        /// Anchors and line ships of a besieged station land in front of it (user 2026-12-07: capitals spawned behind
        /// the station lost time moving to the fight): within <see cref="FRONT_HALF_ARC"/> of the attackers' bearing,
        /// at most <see cref="FRONT_MAX_SHARE"/> of the way to their center, so nearer the station than the attackers.
        /// The normal spawn rule first, then the station-defense rule.
        /// </summary>
        public bool TryGetFrontDefenseSpawnPosition(PlayerId owner, ShipType shipType, Vector3 anchor,
            PlacementThreatSnapshot threats, ShipLandingFacing facing, out Vector3 position)
        {
            position = default;
            float maxRadius = _data.HomeAreaRadius * REAR_RING_SCALES[REAR_RING_SCALES.Length - 1];
            var centroid = threats.GetLocalCentroid(anchor.x, anchor.z, maxRadius);
            Vector2 towardThreat = new Vector2(centroid.X - anchor.x, centroid.Z - anchor.z);
            float threatDistance = towardThreat.magnitude;
            if (threatDistance < 1f) return false;
            float threatAngle = Mathf.Atan2(towardThreat.y, towardThreat.x);
            float maxFront = Mathf.Min(threatDistance * FRONT_MAX_SHARE, maxRadius);
            float minFront = Mathf.Min(_data.HomeAreaRadius * 0.5f, maxFront);
            Vector2 threat = new Vector2(centroid.X, centroid.Z);
            Vector2 station = new Vector2(anchor.x, anchor.z);
            for (int pass = 0; pass < 2; pass++)
            {
                for (int attempt = 0; attempt < REAR_SECTOR_ATTEMPTS * 2; attempt++)
                {
                    float distance = Random.Range(minFront, maxFront);
                    float angle = threatAngle + Random.Range(-FRONT_HALF_ARC, FRONT_HALF_ARC);
                    var candidate = new Vector3(anchor.x + Mathf.Cos(angle) * distance, 0f,
                        anchor.z + Mathf.Sin(angle) * distance);
                    Vector2 point = new Vector2(candidate.x, candidate.z);
                    if ((point - threat).sqrMagnitude <= (point - station).sqrMagnitude) continue;
                    if (pass == 0
                            ? !CanLand(owner, shipType, candidate, facing)
                            : !CanLaunchDefense(owner, shipType, candidate, facing)) continue;
                    position = candidate;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Carriers, artillery and other weak ships of a besieged station land behind it beside an allied repair source
        /// (repair platform or satellite) that is farther from the attackers than the station, inside 80% of its repair
        /// radius, on threat-safe points the normal spawn rule allows.
        /// </summary>
        public bool TryGetRepairCoverSpawnPosition(PlayerId owner, ShipType shipType, Vector3 anchor,
            PlacementThreatSnapshot threats, ShipLandingFacing facing, out Vector3 position)
        {
            position = default;
            float maxRadius = _data.HomeAreaRadius * REAR_RING_SCALES[REAR_RING_SCALES.Length - 1];
            var centroid = threats.GetLocalCentroid(anchor.x, anchor.z, maxRadius);
            Vector2 threat = new Vector2(centroid.X, centroid.Z);
            Vector2 station = new Vector2(anchor.x, anchor.z);
            bool hasThreat = (threat - station).sqrMagnitude > 1f;
            float stationThreatSq = (threat - station).sqrMagnitude;
            foreach (IEntity entity in _entities.Entities)
            {
                if (!_relations.IsAllied(entity.Owner, owner) || entity.Status.IsDestroyed ||
                    !entity.TryGetFacade(out IRepairSourceFacade repair) || !repair.CanRepair) continue;
                Vector2 source = new Vector2(repair.Position.x, repair.Position.z);
                if ((source - station).sqrMagnitude > maxRadius * maxRadius ||
                    hasThreat && (source - threat).sqrMagnitude < stationThreatSq) continue;
                float reach = repair.Profile.Radius * 0.8f;
                float away = hasThreat ? Mathf.Atan2(source.y - threat.y, source.x - threat.x) : 0f;
                for (int attempt = 0; attempt < REAR_SECTOR_ATTEMPTS; attempt++)
                {
                    float distance = Mathf.Sqrt(Random.value) * reach;
                    float angle = hasThreat
                        ? away + Random.Range(-Mathf.PI * 0.5f, Mathf.PI * 0.5f)
                        : Random.Range(-Mathf.PI, Mathf.PI);
                    var candidate = new Vector3(source.x + Mathf.Cos(angle) * distance, 0f,
                        source.y + Mathf.Sin(angle) * distance);
                    if (!threats.IsSafe(candidate.x, candidate.z, 0f) ||
                        !CanLand(owner, shipType, candidate, facing)) continue;
                    position = candidate;
                    return true;
                }
            }
            return false;
        }

        private static float SampleSectorAngle(int sector, float rearAngle, float threatAngle)
        {
            switch (sector)
            {
                case 0:
                    return rearAngle + Random.Range(-Mathf.PI * 0.5f, Mathf.PI * 0.5f);
                case 1:
                    float side = Random.value < 0.5f ? -1f : 1f;
                    return rearAngle + side * Random.Range(Mathf.PI * 0.5f, Mathf.PI * 0.75f);
                default:
                    return threatAngle + Random.Range(-Mathf.PI * 0.25f, Mathf.PI * 0.25f);
            }
        }

        public void ReserveDefenseLanding(object token, PlayerId owner, ShipType shipType, Vector3 position,
            ShipLandingFacing facing)
        {
            if (facing.IsStation)
            {
                _clearance.ReserveLanding(token, owner, shipType, position);
            }
            else
            {
                _clearance.ReserveLanding(token, shipType, position, facing.GetRotation(_spawnFacing, owner, position));
            }
        }

        public Quaternion GetLandingRotation(PlayerId owner, Vector3 position, ShipLandingFacing facing,
            out Vector3? faceAt)
        {
            faceAt = facing.TryGetTarget(_spawnFacing, owner, position, out Vector3 target) ? (Vector3?)target : null;
            return facing.GetRotation(_spawnFacing, owner, position);
        }

        public void ReleaseDefenseLanding(object token) => _clearance.ReleaseLanding(token);

        private void CollectStationPositions(PlayerId owner)
        {
            _stationPositions.Clear();
            foreach (IEntity entity in _entities.Entities)
                if (entity.Owner == owner && entity.IsPlayerBase() && !entity.Status.IsDestroyed)
                    _stationPositions.Add(entity.GetFacade<IEntityTransformFacade>().Transform.position);
        }

        private bool TryFindOpenPosition(PlayerId owner, ShipType shipType, float searchRadius, ShipLandingFacing facing,
            out Vector3 position)
        {
            if (_anchors.Count > 0)
            {
                for (int attempt = 0; attempt < MAX_RANDOM_SPAWN_ATTEMPTS; attempt++)
                {
                    Vector2 offset = Random.insideUnitCircle * searchRadius;
                    position = _anchors[Random.Range(0, _anchors.Count)] + new Vector3(offset.x, 0f, offset.y);
                    position.y = 0f;
                    if (CanLand(owner, shipType, position, facing)) return true;
                }
            }

            position = default;
            return false;
        }

        // The hull is tested turned as the ship will land at this point; the station heading keeps the station tests.
        private bool CanLand(PlayerId owner, ShipType shipType, Vector3 position, ShipLandingFacing facing) =>
            facing.IsStation
                ? _spawnRule.CanSpawnShip(owner, shipType, position)
                : _spawnRule.CanSpawnShip(owner, shipType, position, facing.GetRotation(_spawnFacing, owner, position));

        private bool CanLaunchDefense(PlayerId owner, ShipType shipType, Vector3 position, ShipLandingFacing facing) =>
            facing.IsStation
                ? _spawnRule.CanLaunchStationDefenseShip(owner, shipType, position)
                : _spawnRule.CanLaunchStationDefenseShip(owner, shipType, position,
                    facing.GetRotation(_spawnFacing, owner, position));

        private bool IsHullClear(PlayerId owner, ShipType shipType, Vector3 position, ShipLandingFacing facing) =>
            facing.IsStation
                ? _clearance.IsClear(owner, shipType, position)
                : _clearance.IsClear(shipType, position, facing.GetRotation(_spawnFacing, owner, position));
    }
}
