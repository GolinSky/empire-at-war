using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using UnityEngine;
using static EmpireAtWar.Battle.Navigation.FormationConversion;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Cached per-team strategic picture: confident hostile sightings, stable capture-objective candidates,
    /// and precomputed hostile force compositions near structures and capture objectives.
    /// </summary>
    public sealed class TeamAiPicture
    {
        private const float THREAT_RADIUS = 1000f;
        private const float THREAT_RADIUS_SQUARED = THREAT_RADIUS * THREAT_RADIUS;
        /// <summary>A station's own size, added to the armada threat reach around it.</summary>
        private const float STATION_ASSET_RADIUS = 500f;
        /// <summary>
        /// A zone the team lost stays an armada asset this long, so an intercept already running continues into a
        /// retake (2026-11-27: the answer stopped the moment the relay flipped, and the relay was never retaken).
        /// </summary>
        public const float LOST_ZONE_RETAKE_SECONDS = 120f;
        private readonly HashSet<ReinforcementZone> _teamHeldZones = new HashSet<ReinforcementZone>();
        private readonly Dictionary<ReinforcementZone, float> _zoneLostAt = new Dictionary<ReinforcementZone, float>();

        private readonly IPlayerRoster _roster;
        private readonly IReinforcementZoneSource _zones;
        private readonly UnitCombatProfileCatalog _catalog;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly HostileIntelModel _intel;
        private readonly List<HostileSighting> _confidentSightings = new List<HostileSighting>();
        private readonly HashSet<long> _countedLosses = new HashSet<long>();
        private readonly Dictionary<PlayerId, int> _centerFailures = new Dictionary<PlayerId, int>();
        private readonly List<EnemyCaptureObjective> _baseCaptureObjectives = new List<EnemyCaptureObjective>();
        private readonly List<string> _zoneIds = new List<string>();
        private readonly Dictionary<long, ForceComposition> _structureThreats = new Dictionary<long, ForceComposition>();
        private readonly Dictionary<string, ForceComposition> _objectiveThreats = new Dictionary<string, ForceComposition>();
        private readonly List<ForceComposition> _pooledForces = new List<ForceComposition>();
        private readonly HostileArmadaTracker _armadas = new HostileArmadaTracker();
        private readonly List<Vector3> _armadaShips = new List<Vector3>();
        private readonly List<int> _armadaSightings = new List<int>();
        private readonly List<ArmadaAsset> _armadaAssets = new List<ArmadaAsset>();
        private readonly Action<int, ForceComposition> _addArmadaShip;

        private int _usedPoolCount;
        private int _lastRefreshFrame = -1;
        private float _lastRefreshTime = -1f;

        public TeamId Team { get; }
        public PlayerId RepresentativePlayer { get; private set; }
        public TeamAiCooperation Cooperation { get; } = new TeamAiCooperation();
        public IReadOnlyList<HostileSighting> ConfidentSightings => _confidentSightings;
        public IReadOnlyList<EnemyCaptureObjective> BaseCaptureObjectives => _baseCaptureObjectives;
        /// <summary>Hostile armadas from the confident ship sightings, refreshed with the picture.</summary>
        public IReadOnlyList<HostileArmada> Armadas => _armadas.Armadas;
        /// <summary>P4: hostile value per cell from the confident sightings, faded by confidence; refreshed with the picture.</summary>
        public HostileThreatMap ThreatMap { get; } = new HostileThreatMap();

        public TeamAiPicture(
            TeamId team,
            PlayerId representativePlayer,
            HostileIntelModel intel,
            IPlayerRoster roster,
            IReinforcementZoneSource zones,
            UnitCombatProfileCatalog catalog,
            AiWorldSnapshot worldSnapshot)
        {
            Team = team;
            RepresentativePlayer = representativePlayer;
            _intel = intel;
            _roster = roster;
            _zones = zones;
            _catalog = catalog;
            _worldSnapshot = worldSnapshot;
            _addArmadaShip = AddArmadaShip;
        }

        public void EnsureRefreshed(float now)
        {
            int frame = Time.frameCount;
            if (_lastRefreshFrame == frame && Mathf.Approximately(_lastRefreshTime, now))
            {
                return;
            }

            Refresh(now);
        }

        public void Refresh(float now)
        {
            _lastRefreshFrame = Time.frameCount;
            _lastRefreshTime = now;
            _confidentSightings.Clear();
            ThreatMap.Clear();
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                float confidence = _intel.GetConfidence(sighting, now);
                if (confidence > 0f && _roster.IsHostile(RepresentativePlayer, sighting.Owner))
                {
                    _confidentSightings.Add(sighting);
                    ThreatMap.Add(ToVector(sighting.Position), _catalog.Get(sighting.UnitTypeId).Price * confidence);
                }
            }

            _baseCaptureObjectives.Clear();
            IReadOnlyList<ReinforcementZone> zones = _zones.Zones;
            for (int i = 0; i < zones.Count; i++)
            {
                ReinforcementZone zone = zones[i];
                if (!zone.IsCapturable || _roster.IsAllied(RepresentativePlayer, zone.Owner))
                {
                    continue;
                }

                _baseCaptureObjectives.Add(new EnemyCaptureObjective(
                    GetZoneId(i),
                    EnemyCaptureObjectiveType.ReinforcementZone,
                    zone.Owner,
                    ToVector(ToPoint(zone.Center)),
                    zone.Radius,
                    zone.CaptureProgress));
            }

            _usedPoolCount = 0;
            _structureThreats.Clear();
            _objectiveThreats.Clear();

            IReadOnlyList<AiWorldSnapshot.Entry> raidStructures = _worldSnapshot.RaidStructures;
            for (int i = 0; i < raidStructures.Count; i++)
            {
                AiWorldSnapshot.Entry entry = raidStructures[i];
                if (!_roster.IsHostile(RepresentativePlayer, entry.Owner) || entry.Entity.Status.IsDestroyed)
                {
                    continue;
                }

                ForceComposition threat = NextForce();
                BuildThreatNear(threat, entry.Position, THREAT_RADIUS_SQUARED);
                _structureThreats[entry.Id] = threat;
            }

            for (int i = 0; i < _baseCaptureObjectives.Count; i++)
            {
                EnemyCaptureObjective objective = _baseCaptureObjectives[i];
                ForceComposition threat = NextForce();
                float radius = THREAT_RADIUS + objective.Radius;
                BuildThreatNear(threat, objective.Position, radius * radius);
                _objectiveThreats[objective.Id] = threat;
            }

            RefreshArmadas(now);
        }

        private void RefreshArmadas(float now)
        {
            _armadaShips.Clear();
            _armadaSightings.Clear();
            for (int i = 0; i < _confidentSightings.Count; i++)
            {
                if (!_confidentSightings[i].UnitTypeId.IsShip)
                {
                    continue;
                }

                _armadaShips.Add(ToVector(_confidentSightings[i].Position));
                _armadaSightings.Add(i);
            }
            _armadaAssets.Clear();
            foreach (AiWorldSnapshot.Entry station in _worldSnapshot.Bases)
            {
                if (_roster.IsAllied(RepresentativePlayer, station.Owner))
                {
                    _armadaAssets.Add(new ArmadaAsset(station.Position, STATION_ASSET_RADIUS, ArmadaAssetKind.Station));
                }
            }

            foreach (ReinforcementZone zone in _zones.Zones)
            {
                if (!zone.Owner.IsNone && _roster.IsAllied(RepresentativePlayer, zone.Owner))
                {
                    _teamHeldZones.Add(zone);
                    _zoneLostAt.Remove(zone);
                    _armadaAssets.Add(new ArmadaAsset(zone.Center, zone.Radius, ArmadaAssetKind.HeldZone));
                    continue;
                }
                if (_teamHeldZones.Remove(zone))
                {
                    _zoneLostAt[zone] = now;
                }

                if (_zoneLostAt.TryGetValue(zone, out float lostAt) && now - lostAt < LOST_ZONE_RETAKE_SECONDS)
                {
                    _armadaAssets.Add(new ArmadaAsset(zone.Center, zone.Radius, ArmadaAssetKind.LostZone));
                }
            }
            _armadas.Update(_armadaShips, _addArmadaShip, _armadaAssets, now);
        }

        private void AddArmadaShip(int index, ForceComposition force)
        {
            HostileSighting sighting = _confidentSightings[_armadaSightings[index]];
            force.Add(_catalog.Get(sighting.UnitTypeId), sighting.Hull, sighting.Shields, sighting.OffenseScale);
        }

        public bool TryGetStructureThreat(long entityId, out ForceComposition threat) =>
            _structureThreats.TryGetValue(entityId, out threat);

        public bool TryGetObjectiveThreat(string objectiveId, out ForceComposition threat) =>
            _objectiveThreats.TryGetValue(objectiveId, out threat);

        public ForceComposition GetOrBuildObjectiveThreat(string objectiveId, Vector3 position, float radius)
        {
            if (_objectiveThreats.TryGetValue(objectiveId, out ForceComposition threat))
            {
                return threat;
            }

            threat = NextForce();
            float totalRadius = THREAT_RADIUS + radius;
            BuildThreatNear(threat, position, totalRadius * totalRadius);
            _objectiveThreats[objectiveId] = threat;
            return threat;
        }

        /// <summary>
        /// True the first time a group of the team reports <paramref name="entityId"/> destroyed. A group that was parked
        /// or skipped a cycle still lists ships that left it; without the claim it counted their later deaths too
        /// (spectator battle 20261205_175738: 71 ships counted twice, up to 20 min apart).
        /// </summary>
        public bool ClaimLoss(long entityId) => _countedLosses.Add(entityId);

        /// <summary>
        /// P2b step 5: <paramref name="ai"/>'s own recent failures at the center (its <see cref="EnemyZoneCaution"/>
        /// count, already faded). Returns the team's total, the count every AI of the team plans the center with, so one
        /// AI's failed attack raises the other's caution and both reach the joint plan in the same window.
        /// </summary>
        public int ReportCenterFailures(PlayerId ai, int failures)
        {
            _centerFailures[ai] = failures;
            int total = 0;
            foreach (int count in _centerFailures.Values)
            {
                total += count;
            }

            return total;
        }

        public void BuildKnownFromConfident(ForceComposition force, Predicate<HostileSighting> include)
        {
            force.Clear();
            for (int i = 0; i < _confidentSightings.Count; i++)
            {
                HostileSighting sighting = _confidentSightings[i];
                if (!include(sighting))
                {
                    continue;
                }

                force.Add(_catalog.Get(sighting.UnitTypeId), sighting.Hull, sighting.Shields, sighting.OffenseScale);
            }
        }

        public string GetZoneId(int index)
        {
            while (_zoneIds.Count <= index)
            {
                _zoneIds.Add("zone:" + _zoneIds.Count);
            }

            return _zoneIds[index];
        }

        private void BuildThreatNear(ForceComposition threat, Vector3 center, float radiusSquared)
        {
            threat.Clear();
            for (int i = 0; i < _confidentSightings.Count; i++)
            {
                HostileSighting sighting = _confidentSightings[i];
                Vector3 offset = ToVector(sighting.Position) - center;
                offset.y = 0f;
                if (offset.sqrMagnitude <= radiusSquared)
                {
                    threat.Add(_catalog.Get(sighting.UnitTypeId), sighting.Hull, sighting.Shields, sighting.OffenseScale);
                }
            }
        }

        private ForceComposition NextForce()
        {
            if (_usedPoolCount == _pooledForces.Count)
            {
                _pooledForces.Add(new ForceComposition());
            }

            ForceComposition force = _pooledForces[_usedPoolCount++];
            force.Clear();
            return force;
        }
    }
}
