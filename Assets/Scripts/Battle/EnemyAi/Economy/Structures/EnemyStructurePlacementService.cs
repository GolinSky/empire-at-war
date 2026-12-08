using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities.Ships;
using System;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Core;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>Searches safe structure positions from the station or recovery anchor, then allied zones and
    /// visible map space. Unexplored safe space supplies scouting targets when building is blocked. The ring search
    /// (<see cref="EnemyPlacementSearch"/>), the loss memory (<see cref="EnemyPlacementLosses"/>) and the platform
    /// quota (<see cref="EnemyPlatformQuota"/>) live with their owners.</summary>
    public sealed class EnemyStructurePlacementService : IEnemyStructurePlacementService
    {
        private const int RING_COUNT = EnemyPlacementSearch.RING_COUNT;
        private const float RING_SPACING = EnemyPlacementSearch.RING_SPACING;
        private const int POSITIONS_PER_RING = EnemyPlacementSearch.POSITIONS_PER_RING;
        private const float WIDE_SEARCH_SPACING = EnemyPlacementSearch.WIDE_SEARCH_SPACING;
        /// <summary>Second station: a ring around the home station, on the half away from the map center.</summary>
        private const float SECOND_STATION_MIN_DISTANCE = 400f;
        private const float SECOND_STATION_MAX_DISTANCE = 700f;
        private const float SECOND_STATION_RING_SPACING = 100f;
        /// <summary>No miner while a known hostile stands this close to the living base.</summary>
        private const float MINER_HOSTILE_RANGE = 1000f;
        /// <summary>No big platform (Golan III, Empress) with a known hostile this close to its point (W50).</summary>
        public const float BIG_PLATFORM_HOSTILE_RANGE = 1100f;
        /// <summary>
        /// Seconds between two map-wide searches for paid platforms that found no spot anywhere (battle
        /// 20261208_103424: a full search every 5 s per stuck platform, ~5,600 candidates each).
        /// </summary>
        public const float PAID_PLATFORM_MAP_SEARCH_RETRY_SECONDS = 30f;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private const float DEFENSE_BLOCKED_REPORT_INTERVAL = 30f;
        private float _nextDefenseBlockedReport;
#endif

        private static readonly ProfilerMarker _placementMarker = new ProfilerMarker("EnemyAI.Placement.TryGetPosition");
        private static readonly ProfilerMarker _zonesMarker = new ProfilerMarker("EnemyAI.Placement.Zones");
        private static readonly ProfilerMarker _scoutMarker = new ProfilerMarker("EnemyAI.Placement.ScoutTarget");
        private static readonly ProfilerMarker _snapshotMarker = new ProfilerMarker("EnemyAI.Placement.ThreatSnapshot");

        private readonly IReinforcementZonesSystem _zones;
        private readonly IReinforcementZoneSource _zoneSource;
        private readonly AiWorldSnapshot _world;
        private readonly IPlayerRelations _relations;
        private readonly IReinforcementSpawnRule _spawnRule;
        private readonly IStructureSpawnClearance _structureClearance;
        private readonly IVisionService _vision;
        private readonly IBattleAreaService _areas;
        private readonly IHazardService _hazards;

        private readonly PlayerSlot _owner;
        private readonly IMapModelObserver _mapModel;
        private readonly IProductionAccess _productionAccess;
        private readonly IEnemyRecoveryPolicy _recovery;
        private readonly PlacementThreatSnapshot _threats = new PlacementThreatSnapshot();
        private readonly List<Bounds> _capturedZoneBounds = new List<Bounds>();
        private readonly EnemyPlacementSearch _search;
        private readonly EnemyPlacementLosses _losses;
        private readonly EnemyPlatformQuota _quota;
        private readonly EnemyClosedPlatformPlaces _closedPlaces;
        /// <summary>Key of the home station ring among the <see cref="_closedPlaces"/> verdicts.</summary>
        private readonly object _stationRingPlace = new object();
        private bool _bigPlatformSearch;
        private float _nextPaidPlatformMapSearch;
        private bool _siegeSearch;
        private IEntity _trackedBase;
        private Vector3 _trackedBaseCenter;

        private readonly Bounds _stationBounds;
        private readonly Func<Vector3, bool> _acceptPlacement;
        private readonly Func<Vector3, bool> _acceptScoutTarget;

        private string _placementSource;
        private int _placementFrame = -1;
        private int _scoutFrame = -1;
        private int _physicsFrame = -1;
        private bool _hasPlacement;
        private Vector3 _placement;
        private Vector3 _placementOrigin;
        private bool _placementRecovering;
        private bool _hasScoutTarget;
        private Vector3 _scoutTarget;

        public EnemyStructurePlacementService(
            IReinforcementZonesSystem zones,
            IReinforcementSpawnRule spawnRule,
            IStructureSpawnClearance structureClearance,
            IVisionService vision,
            IBattleAreaService areas,
            IMapModelObserver mapModel,
            PlayerSlot owner,
            BoxCollider stationPrefab,
            IProductionAccess productionAccess,
            IEnemyRecoveryPolicy recovery,
            IReinforcementZoneSource zoneSource,
            AiWorldSnapshot world,
            EnemyFactionModel factionModel,
            IPlayerRelations relations,
            IHazardService hazards)
        {
            _owner = owner;
            _hazards = hazards;
            _productionAccess = productionAccess;
            _recovery = recovery;
            _mapModel = mapModel;
            _zones = zones;
            _zoneSource = zoneSource;
            _world = world;
            _relations = relations;
            _spawnRule = spawnRule;
            _structureClearance = structureClearance;
            _vision = vision;
            _areas = areas;
            _stationBounds = PrefabSpawnBounds.GetSpawnBounds(stationPrefab);
            Vector3 stationReach = _stationBounds.extents + new Vector3(
                Mathf.Abs(_stationBounds.center.x), Mathf.Abs(_stationBounds.center.y),
                Mathf.Abs(_stationBounds.center.z));
            float placementRadius = Mathf.Max(structureClearance.Radius, stationReach.magnitude);
            _search = new EnemyPlacementSearch(owner, mapModel, _threats, placementRadius);
            _losses = new EnemyPlacementLosses(placementRadius, GetStationRadius());
            _quota = new EnemyPlatformQuota(owner, zoneSource, world, factionModel, relations, GetRingReach(0f));
            _closedPlaces = new EnemyClosedPlatformPlaces(owner, _search, mapModel, hazards, areas,
                structureClearance.Radius);
            _acceptPlacement = IsPlaceable;
            _acceptScoutTarget = IsUnexplored;
        }

        public bool IsRecovering => _recovery.IsActive;

        /// <summary>
        /// A living own base stands, no known hostile is within <see cref="MINER_HOSTILE_RANGE"/> of it, and the
        /// turtle after a lost base (<see cref="EnemyShipTaskGroupPlanner.TURTLE_SECONDS"/>) is over.
        /// </summary>
        public bool CanPlaceMiner
        {
            get
            {
                if (_recovery.IsActive)
                {
                    return true;
                }

                if (!TryGetStationCenter(out Vector3 center) ||
                    BattleClock.CurrentElapsed < _losses.BaseLostAt + EnemyShipTaskGroupPlanner.TURTLE_SECONDS)
                {
                    return false;
                }

                PrepareSearch();
                // User 2026-12-06: mines are easy money; a station under siege still rebuilds them where the safe
                // placement search finds room (away from the attackers, an owned zone or free space).
                return !_threats.HasThreatWithin(center.x, center.z, MINER_HOSTILE_RANGE) ||
                       TryGetPosition(out Vector3 safe) &&
                       EnemyZoneGeometry.PlanarDistance(safe, center) > MINER_HOSTILE_RANGE;
            }
        }

        public bool TryGetPosition(out Vector3 position)
        {
            using var sample = _placementMarker.Auto();
            int frame = Time.frameCount;
            if (Application.isPlaying && _placementFrame == frame)
            {
                position = _placement;
                return _hasPlacement;
            }

            _hasPlacement = SearchPlacement(out position);
            _placement = position;
            _placementFrame = frame;
            return _hasPlacement;
        }

        public bool TryGetDefensePosition(bool allowExtra, out Vector3 position) =>
            TryGetDefensePosition(allowExtra, false, out position);

        public bool TryGetDefensePosition(bool allowExtra, bool firstOnly, out Vector3 position) =>
            TryGetDefensePosition(allowExtra, firstOnly, false, out position);

        /// <summary>
        /// Held zones count only after <see cref="EnemyPlatformQuota.PLATFORM_ZONE_HOLD_SECONDS"/> of own, uncontested hold; a
        /// <paramref name="bigPlatform"/> point has no known hostile within <see cref="BIG_PLATFORM_HOSTILE_RANGE"/>.
        /// </summary>
        public bool TryGetDefensePosition(bool allowExtra, bool firstOnly, bool bigPlatform, out Vector3 position)
        {
            PrepareSearch();
            _world.EnsureCurrent();
            _quota.UpdateZoneHolds();
            _bigPlatformSearch = bigPlatform;
            try
            {
                // The home station ring first, then every held zone gets its first platform before any zone gets another.
                _placementSource = "stationRing";
                if (TryGetStationRingPosition(firstOnly, allowExtra, out position))
                {
                    return true;
                }

                _placementSource = "heldZone";
                int maxPlatforms = firstOnly ? 1 : EnemyPlatformQuota.MAX_ZONE_PLATFORMS;
                for (int platforms = 0; platforms < maxPlatforms; platforms++)
                {
                    if (TryGetZonePosition(platforms, allowExtra, out position))
                    {
                        return true;
                    }
                }

                RecordDefenseBlocked(allowExtra);
                position = default;
                return false;
            }
            finally
            {
                _bigPlatformSearch = false;
            }
        }

        /// <summary>
        /// The ring around the living base while it holds fewer own armed platforms than
        /// <see cref="EnemyPlatformQuota.GetStationRingWanted"/>.
        /// </summary>
        private bool TryGetStationRingPosition(bool firstOnly, bool allowExtra, out Vector3 position)
        {
            position = default;
            if (!_productionAccess.HasHostBase || _productionAccess.ProductionHost != _owner.Id)
            {
                return false;
            }

            int wanted = _quota.GetStationRingWanted(firstOnly, allowExtra);
            if (!TryGetStationCenter(out Vector3 station))
            {
                return false;
            }

            float radius = GetStationRadius();
            if (_quota.CountPlatforms(station, GetRingReach(radius)) >= wanted ||
                _closedPlaces.IsClosed(_stationRingPlace, station, radius, "stationRing"))
            {
                return false;
            }

            return TryGetPositionNear(station, radius, out position);
        }

        /// <summary>Center first, then captured relays, then home zones, among held zones with exactly <paramref name="platforms"/> platforms.</summary>
        private bool TryGetZonePosition(int platforms, bool allowExtra, out Vector3 position)
        {
            ReinforcementZone center = EnemyZoneGeometry.GetCenter(_zoneSource.Zones);
            if (center != null &&
                TryGetHeldZonePosition(center, platforms, _quota.GetZoneLimit(center, center, allowExtra), out position))
            {
                return true;
            }

            foreach (ReinforcementZone zone in _zoneSource.Zones)
            {
                if (zone != center && zone.IsCapturable &&
                    TryGetHeldZonePosition(zone, platforms, _quota.GetZoneLimit(zone, center, allowExtra), out position))
                {
                    return true;
                }
            }

            foreach (ReinforcementZone zone in _zoneSource.Zones)
            {
                if (!zone.IsCapturable &&
                    TryGetHeldZonePosition(zone, platforms, _quota.GetZoneLimit(zone, center, allowExtra), out position))
                {
                    return true;
                }
            }

            position = default;
            return false;
        }

        // Only a settled zone (held long enough, uncontested) takes a platform (W50).
        private bool TryGetHeldZonePosition(ReinforcementZone zone, int platforms, int limit,
            out Vector3 position)
        {
            position = default;
            if (zone.Owner != _owner.Id || platforms >= limit || !_quota.IsSettledZone(zone) ||
                CountZonePlatforms(zone) != platforms ||
                _closedPlaces.IsClosed(zone, zone.Center, zone.Radius, "heldZone"))
            {
                return false;
            }

            // Place around the relay so the platform covers it without blocking the capture sites.
            return TryGetPositionNear(zone.Center, zone.Radius, out position);
        }

        // The placement rings start outside the zone, so the platforms of this zone are found within their reach.
        private int CountZonePlatforms(ReinforcementZone zone) =>
            _quota.CountPlatforms(zone.Center, Mathf.Max(2f * zone.Radius, GetRingReach(zone.Radius)));

        /// <summary>The outer edge of the <see cref="EnemyPlacementSearch.RING_COUNT"/> placement rings around an anchor.</summary>
        private float GetRingReach(float anchorRadius) =>
            _search.GetFirstRingRadius(anchorRadius) + RING_COUNT * RING_SPACING;

        /// <summary>
        /// The first own armed platform (snapshot order) outside every own repairer's radius gets a repair platform
        /// on the nearest free ring around it, so the newcomer covers it.
        /// </summary>
        public bool TryGetRepairPlatformPosition(out Vector3 position)
        {
            PrepareSearch();
            _world.EnsureCurrent();
            _placementSource = "repairPlatform";
            foreach (AiWorldSnapshot.Entry structure in _world.Structures)
            {
                if (_quota.IsOwnArmedPlatform(structure) && !_quota.IsCoveredByOwnRepairer(structure.Position) &&
                    TryGetPositionNear(structure.Position, 0f, out position))
                {
                    return true;
                }
            }

            position = default;
            return false;
        }

        /// <summary>
        /// A paid platform whose own place has no spot: any place the platform rules allow (the station ring and every
        /// held zone up to their at-cap limits), then the structure search around the base (station, own zones, the
        /// map). A failed map-wide search waits <see cref="PAID_PLATFORM_MAP_SEARCH_RETRY_SECONDS"/> before it runs
        /// again; a placement or a loss ends the wait.
        /// </summary>
        public bool TryGetPaidPlatformPosition(bool bigPlatform, out Vector3 position)
        {
            if (TryGetDefensePosition(true, false, bigPlatform, out position))
            {
                return true;
            }

            if (BattleClock.CurrentElapsed < _nextPaidPlatformMapSearch)
            {
                return false;
            }

            _bigPlatformSearch = bigPlatform;
            try
            {
                if (SearchPlacement(out position))
                {
                    return true;
                }
            }
            finally
            {
                _bigPlatformSearch = false;
            }

            _nextPaidPlatformMapSearch = BattleClock.CurrentElapsed + PAID_PLATFORM_MAP_SEARCH_RETRY_SECONDS;
            return false;
        }

        /// <summary>G5.4: known hostiles this close to an allied station mean it is under siege.</summary>
        public const float ALLY_SIEGE_RANGE = 2000f;
        /// <summary>G5.4: own armed platforms placed at one besieged allied station at most.</summary>
        public const int ALLY_SIEGE_PLATFORMS = 3;

        public bool TryGetAllySiegePlatformPosition(bool repair, out Vector3 position)
        {
            PrepareSearch();
            _world.EnsureCurrent();
            _placementSource = repair ? "allySiegeRepair" : "allySiege";
            float stationRadius = GetStationRadius();
            float reach = GetRingReach(stationRadius);
            foreach (AiWorldSnapshot.Entry station in _world.Bases)
            {
                // The own station counts too (user battle 2026-12-06 12:57: the besieged Rebel station got no
                // platform; every spot near it failed the hostile-reach safety check).
                if (_relations.IsHostile(_owner.Id, station.Owner) ||
                    station.Entity.Status.IsDestroyed ||
                    !_threats.HasThreatWithin(station.Position.x, station.Position.z, ALLY_SIEGE_RANGE))
                {
                    continue;
                }

                if (repair ? _quota.IsCoveredByOwnRepairer(station.Position)
                        : _quota.CountPlatforms(station.Position, reach) >= ALLY_SIEGE_PLATFORMS)
                {
                    continue;
                }

                var hostile = _threats.GetLocalCentroid(station.Position.x, station.Position.z, ALLY_SIEGE_RANGE);
                _search.AwayFrom = new Vector2(hostile.X - station.Position.x, hostile.Z - station.Position.z);
                // A siege platform stands in the station's shadow, away from the attackers; it is placed although
                // hostiles reach the spot (none is "safe" during a siege).
                _siegeSearch = true;
                bool found = TryGetPositionNear(station.Position, stationRadius, out position);
                _siegeSearch = false;
                _search.AwayFrom = null;
                if (found)
                {
                    return true;
                }
            }
            position = default;
            return false;
        }

        /// <summary>Why each held zone below its platform limit offered no position; at most one report per interval.</summary>
        private void RecordDefenseBlocked(bool allowExtra)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!Application.isPlaying || BattleClock.CurrentElapsed < _nextDefenseBlockedReport)
            {
                return;
            }

            ReinforcementZone center = EnemyZoneGeometry.GetCenter(_zoneSource.Zones);
            foreach (ReinforcementZone zone in _zoneSource.Zones)
            {
                if (zone.Owner != _owner.Id)
                {
                    continue;
                }

                int limit = _quota.GetZoneLimit(zone, center, allowExtra);
                int platforms = CountZonePlatforms(zone);
                // A closed zone was reported once when it was dropped (platformPlaceDropped).
                if (platforms >= limit || _closedPlaces.IsClosed(zone, zone.Center, zone.Radius, "heldZone"))
                {
                    continue;
                }

                int outOfBounds = 0, notVisible = 0, blocked = 0, excluded = 0, unsafePositions = 0, occupied = 0;
                int destroyed = 0, hazard = 0, exclusionArea = 0;
                float firstRadius = _search.GetFirstRingRadius(zone.Radius);
                for (int ring = 0; ring < RING_COUNT; ring++)
                {
                    for (int index = 0; index < POSITIONS_PER_RING; index++)
                {
                    float angle = index * (2f * Mathf.PI / POSITIONS_PER_RING);
                    float radius = firstRadius + ring * RING_SPACING;
                    Vector3 candidate = new Vector3(zone.Center.x + Mathf.Cos(angle) * radius, 0f,
                        zone.Center.z + Mathf.Sin(angle) * radius);
                    if (!_search.InBounds(candidate, _mapModel.SizeRange))
                        {
                            outOfBounds++;
                        }
                        else if (!_vision.IsVisible(_owner.Id, candidate))
                        {
                            notVisible++;
                        }
                        else if (_areas.IsBlocked(_owner.Id, candidate))
                        {
                            blocked++;
                        }
                        else if (_losses.IsNearRecentDestroyedPosition(candidate) ||
                             !_spawnRule.IsOpenForStructure(_owner.Id, candidate))
                        {
                            excluded++;
                            if (_losses.IsNearRecentDestroyedPosition(candidate))
                            {
                                destroyed++;
                            }
                            else if (_hazards.BlocksReinforcement(candidate))
                            {
                                hazard++;
                            }
                            else if (_areas.IsStructureExcluded(candidate, _structureClearance.Radius))
                            {
                                exclusionArea++;
                            }
                        }
                        else if (!_search.IsPlacementSafe(candidate))
                        {
                            unsafePositions++;
                        }
                        else if (!IsClear(candidate))
                        {
                            occupied++;
                        }
                    }
                }

                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "defensePlacementBlocked",
                    FormattableString.Invariant($"zone=({zone.Center.x:F1} {zone.Center.z:F1});main={zone.IsMain};capturable={zone.IsCapturable};platforms={platforms};limit={limit};firstRing={firstRadius:F1};candidates={RING_COUNT * POSITIONS_PER_RING};outOfBounds={outOfBounds};notVisible={notVisible};blocked={blocked};excluded={excluded};unsafe={unsafePositions};occupied={occupied};destroyed={destroyed};hazard={hazard};exclusionArea={exclusionArea}"));
                _nextDefenseBlockedReport = BattleClock.CurrentElapsed + DEFENSE_BLOCKED_REPORT_INTERVAL;
            }
#endif
        }

        /// <summary>
        /// A ring of <see cref="SECOND_STATION_MIN_DISTANCE"/>–<see cref="SECOND_STATION_MAX_DISTANCE"/> around the
        /// home station on the half away from the map center (the corner side); the point farthest from known
        /// hostiles wins. None there → the own held outer zone nearest home. Never nearer a hostile station than the
        /// home station is.
        /// </summary>
        public bool TryGetSecondStationPosition(out Vector3 position)
        {
            PrepareSearch();
            _world.EnsureCurrent();
            if (!TryGetStationCenter(out Vector3 home))
            {
                position = default;
                return false;
            }
            Vector2 mapCenter = (_mapModel.SizeRange.Min + _mapModel.SizeRange.Max) * 0.5f;
            Vector2 corner = new Vector2(home.x - mapCenter.x, home.z - mapCenter.y);
            bool found = false;
            float bestDistance = float.NegativeInfinity;
            position = default;
            for (float radius = SECOND_STATION_MIN_DISTANCE; radius <= SECOND_STATION_MAX_DISTANCE;
                 radius += SECOND_STATION_RING_SPACING)
            {
                int count = Mathf.Max(POSITIONS_PER_RING, Mathf.CeilToInt(2f * Mathf.PI * radius / WIDE_SEARCH_SPACING));
                for (int index = 0; index < count; index++)
                {
                    float angle = index * (2f * Mathf.PI / count);
                    Vector2 offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                    if (Vector2.Dot(offset, corner) <= 0f)
                    {
                        continue;
                    }

                    Vector3 candidate = new Vector3(home.x + offset.x, 0f, home.z + offset.y);
                    if (!_search.InBounds(candidate, _mapModel.SizeRange) || !IsSecondStationPoint(candidate, home))
                    {
                        continue;
                    }

                    float hostileDistance = _recovery.GetNearestHostileDistance(candidate);
                    if (hostileDistance <= bestDistance)
                    {
                        continue;
                    }

                    bestDistance = hostileDistance;
                    position = candidate;
                    found = true;
                }
            }
            if (found)
            {
                _placementSource = "homeCorner";
                return true;
            }

            ReinforcementZone center = EnemyZoneGeometry.GetCenter(_zoneSource.Zones);
            ReinforcementZone nearest = null;
            foreach (ReinforcementZone zone in _zoneSource.Zones)
            {
                if (zone != center && zone.IsCapturable && zone.Owner == _owner.Id &&
                    (nearest == null || EnemyZoneGeometry.PlanarDistanceSquared(zone.Center, home) <
                        EnemyZoneGeometry.PlanarDistanceSquared(nearest.Center, home)))
                {
                    nearest = zone;
                }
            }

            _placementSource = "heldZone";
            if (nearest != null && TryGetPositionNear(nearest.Center, nearest.Radius, out position) &&
                !IsNearerHostileStation(position, home))
            {
                return true;
            }

            position = default;
            return false;
        }

        private bool IsSecondStationPoint(Vector3 candidate, Vector3 home) =>
            IsPlaceable(candidate) && !IsNearerHostileStation(candidate, home);

        private bool IsNearerHostileStation(Vector3 candidate, Vector3 home)
        {
            foreach (AiWorldSnapshot.Entry station in _world.Bases)
            {
                if (_relations.IsHostile(_owner.Id, station.Owner) &&
                    EnemyZoneGeometry.PlanarDistanceSquared(candidate, station.Position) < EnemyZoneGeometry.PlanarDistanceSquared(home, station.Position))
                {
                    return true;
                }
            }

            return false;
        }

        private bool SearchPlacement(out Vector3 position)
        {
            bool recovering = _recovery.IsActive;
            Vector3 origin;
            if (recovering)
            {
                if (!_recovery.TryGetBuildAnchor(out origin))
                {
                    position = default;
                    return false;
                }
            }
            else if (!TryGetStationCenter(out origin))
            {
                position = default;
                return false;
            }

            PrepareSearch();
            if (_hasPlacement && _placementRecovering == recovering && _placementOrigin == origin &&
                _search.InBounds(_placement, _mapModel.SizeRange) && IsPlaceable(_placement))
            {
                position = _placement;
                return true;
            }

            _placementOrigin = origin;
            _placementRecovering = recovering;
            float originRadius = recovering ? 0f : GetStationRadius();
            _placementSource = recovering ? "anchor" : "station";
            // Around the base, only the half facing away from known hostiles.
            if (!recovering && _threats.HasThreatWithin(origin.x, origin.z, 2f * MINER_HOSTILE_RANGE))
            {
                var hostile = _threats.GetLocalCentroid(origin.x, origin.z, 2f * MINER_HOSTILE_RANGE);
                _search.AwayFrom = new Vector2(hostile.X - origin.x, hostile.Z - origin.z);
            }
            bool nearOrigin = TryGetPositionNear(origin, originRadius, out position);
            _search.AwayFrom = null;
            if (nearOrigin)
            {
                return true;
            }

            using (_zonesMarker.Auto())
            {
                if (recovering)
                {
                    _recovery.CopySafeAlliedZoneBounds(_capturedZoneBounds);
                }
                else
                {
                    _zones.CopyOwnedCapturableZoneBounds(_owner.Id, _capturedZoneBounds);
                }

                _placementSource = recovering ? "allyZone" : "ownZone";
                foreach (Bounds zone in _capturedZoneBounds)
                {
                    if (TryGetPositionNear(zone.center, zone.extents.x, out position))
                    {
                        return true;
                    }
                }
            }

            _placementSource = "map";
            return _search.TrySearchMap(origin, originRadius, _acceptPlacement, "placement", out position);
        }

        public bool TryGetScoutTarget(out Vector3 position)
        {
            using var sample = _scoutMarker.Auto();
            int frame = Time.frameCount;
            if (Application.isPlaying && _scoutFrame == frame)
            {
                position = _scoutTarget;
                return _hasScoutTarget;
            }

            Vector3 origin;
            if (_recovery.IsActive && _recovery.TryGetBuildAnchor(out Vector3 anchor))
            {
                origin = anchor;
            }
            else if (!TryGetStationCenter(out origin))
            {
                position = default;
                _hasScoutTarget = false;
                _scoutTarget = position;
                _scoutFrame = frame;
                return false;
            }
            PrepareSearch();
            _hasScoutTarget = _search.TrySearchMap(origin, GetStationRadius(), _acceptScoutTarget, "scout", out position);
            _scoutTarget = position;
            _scoutFrame = frame;
            return _hasScoutTarget;
        }

        private void PrepareSearch()
        {
            _search.ResetCounters();
            if (!Application.isPlaying)
            {
                _physicsFrame = -1;
            }

            using var sample = _snapshotMarker.Auto();
            _recovery.FillPlacementThreats(_threats);
        }

        private bool IsClear(Vector3 candidate)
        {
            int frame = Time.frameCount;
            if (_physicsFrame != frame)
            {
                Physics.SyncTransforms();
                _physicsFrame = frame;
            }

            return _structureClearance.IsClear(candidate);
        }

        private void InvalidateSearches()
        {
            _placementFrame = -1;
            _scoutFrame = -1;
            _physicsFrame = -1;
            _nextPaidPlatformMapSearch = 0f;
        }

        public void RecordPlacement(string request, Vector3 position)
        {
            InvalidateSearches();
            string anchor = _recovery.TryGetBuildAnchor(out Vector3 point)
                ? FormattableString.Invariant($"({point.x:F1} {point.z:F1})") : "none";
            float destroyedDistance = _losses.GetNearestDestroyedDistance(position);

            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "placement",
                FormattableString.Invariant($"request={request};pos=({position.x:F1} {position.z:F1});source={_placementSource};anchor={anchor};nearestHostile={_recovery.GetNearestHostileDistance(position):F1};nearestDestroyed={destroyedDistance:F1};recoveryMode={_recovery.IsActive}"));
        }

        public void RecordDeferred(string request, float refund) =>
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "placementDeferred",
                FormattableString.Invariant($"request={request};reason={(_recovery.IsActive ? _recovery.DeferredReason : "noSafeCandidate")};refund={refund:F1}"));

        public void HoldPlatformSpot(UnitRequest request, Vector3 position, bool repair) =>
            _quota.HoldSpot(request, position, repair);

        public bool TryReleasePlatformSpot(UnitRequest request, out Vector3 position, out bool repair) =>
            _quota.TryReleaseSpot(request, out position, out repair);

        public void RecordStationBuilt(Vector3 position)
        {
            InvalidateSearches();
            _recovery.OnStationBuilt(position);
        }

        public void RecordDestroyedPosition(Vector3 position)
        {
            InvalidateSearches();
            _losses.RecordDestroyed(position);
        }

        public void Reset()
        {
            InvalidateSearches();
            _hasPlacement = false;
            _losses.Clear();
            _quota.ClearZoneHolds();
            _closedPlaces.Clear();
            _quota.ClearSpots();
            _trackedBase = null;
        }

        /// <summary>
        /// Center of the host's living production base (the station that builds now). A base seen here before and
        /// destroyed since closes its area (<see cref="EnemyPlacementLosses.IsInLostBaseArea"/>) and starts the miner pause.
        /// </summary>
        private bool TryGetStationCenter(out Vector3 center)
        {
            bool hasBase = _productionAccess.TryGetProductionBase(out IEntity productionBase) &&
                           productionBase.Owner == _productionAccess.ProductionHost;
            if (_trackedBase != null && (!hasBase || productionBase != _trackedBase) &&
                _trackedBase.Status.IsDestroyed)
            {
                _losses.RecordBaseLost(_trackedBaseCenter, BattleClock.CurrentElapsed);
                InvalidateSearches();
                _hasPlacement = false;
            }
            if (!hasBase)
            {
                _trackedBase = null;
                center = default;
                return false;
            }
            center = productionBase.GetFacade<IEntityTransformFacade>().Transform.position + _stationBounds.center;
            _trackedBase = productionBase;
            _trackedBaseCenter = center;
            return true;
        }

        private float GetStationRadius() =>
            new Vector2(_stationBounds.extents.x, _stationBounds.extents.z).magnitude;

        private bool IsPlaceable(Vector3 candidate) =>
            !_losses.IsNearRecentDestroyedPosition(candidate) &&
            !_losses.IsInLostBaseArea(candidate) &&
            _spawnRule.IsOpenForStructure(_owner.Id, candidate) &&
            (_siegeSearch || _search.IsPlacementSafe(candidate)) &&
            (!_bigPlatformSearch || !_threats.HasThreatWithin(candidate.x, candidate.z, BIG_PLATFORM_HOSTILE_RANGE)) &&
            IsClear(candidate);

        /// <summary>Hidden by fog but not covered by a hostile or neutral blocker, so a scout can open it.</summary>
        private bool IsUnexplored(Vector3 candidate) =>
            !_vision.IsVisible(_owner.Id, candidate) && !_areas.IsBlocked(_owner.Id, candidate) &&
            _search.IsPlacementSafe(candidate);

        private bool TryGetPositionNear(Vector3 anchor, float anchorRadius, out Vector3 position) =>
            _search.TryGetPositionNear(anchor, anchorRadius, _acceptPlacement, out position);
    }
}
