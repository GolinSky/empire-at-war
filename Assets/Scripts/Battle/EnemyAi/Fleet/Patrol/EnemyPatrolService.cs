using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Combat;
using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using UnityEngine;
using static EmpireAtWar.Battle.Navigation.FormationConversion;

namespace EmpireAtWar.Battle.EnemyAi
{
    public sealed class EnemyPatrolService
    {
        private const int SECTOR_COUNT = 6;
        private const float SAMPLE_SECONDS = 3f;
        private const float COVERAGE_SECONDS = 60f;
        private const float STALL_SECONDS = 30f;
        private readonly PlayerSlot _owner;
        private readonly IMapModelObserver _map;
        private readonly IReinforcementZoneSource _zones;
        private readonly IReadOnlyList<ICaptureSiteDirectory> _siteDirectories;
        private readonly IVisionService _vision;
        private readonly IBattleAreaService _areas;
        private readonly IEntityLocator _entities;
        private readonly IPlayerRoster _players;
        private readonly HostileIntelModel _intel;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly Dictionary<string, EnemyTargetCommitment> _commitments = new Dictionary<string, EnemyTargetCommitment>();
        private readonly Dictionary<string, string> _targets = new Dictionary<string, string>();
        private readonly HashSet<string> _liveIntel = new HashSet<string>();
        private readonly List<string> _expiredIntel = new List<string>();
        private readonly HashSet<string> _visitedTargets = new HashSet<string>();
        private readonly Dictionary<string, (float Distance, float At)> _progress = new Dictionary<string, (float, float)>();
        private readonly Dictionary<string, (string Id, float Until)> _stalledTargets = new Dictionary<string, (string, float)>();
        private readonly List<string> _relayIds = new List<string>();

        public EnemyPatrolMemory Memory { get; }

        public EnemyPatrolService(TeamIntelRegistry registry, PlayerSlot owner, IMapModelObserver map,
            IReinforcementZoneSource zones, IReadOnlyList<ICaptureSiteDirectory> siteDirectories, IVisionService vision,
            IBattleAreaService areas, IEntityLocator entities, IPlayerRoster players,
            AiWorldSnapshot worldSnapshot)
        {
            Memory = registry.GetPatrol(owner.Team);
            _intel = registry.Get(owner.Team);
            _owner = owner;
            _map = map;
            _zones = zones;
            _siteDirectories = siteDirectories;
            _vision = vision;
            _areas = areas;
            _entities = entities;
            _players = players;
            _worldSnapshot = worldSnapshot;
        }

        public void Sample(float now)
        {
            if (now < Memory.NextSampleTime) { ReportVisits(now); return; }
            Memory.NextSampleTime = now + SAMPLE_SECONDS;
            Vector2 min = _map.SizeRange.Min;
            Vector2 max = _map.SizeRange.Max;
            for (int x = 0; x < SECTOR_COUNT; x++)
            {
                for (int z = 0; z < SECTOR_COUNT; z++)
                {
                    Memory.Register($"sector:{x},{z}", new FormationPoint(
                        Mathf.Lerp(min.x, max.x, (x + 0.5f) / SECTOR_COUNT),
                        Mathf.Lerp(min.y, max.y, (z + 0.5f) / SECTOR_COUNT)), EnemyPatrolPointKind.Sector, 1f);
                }
            }

            for (int i = 0; i < _zones.Zones.Count; i++)
            {
                var zone = _zones.Zones[i];
                if (zone.IsCapturable)
                {
                    Memory.Register($"relay:{i}", ToPoint(zone.Center), EnemyPatrolPointKind.Relay, 3f);
                }
            }
            int siteIndex = 0;
            foreach (ICaptureSiteDirectory directory in _siteDirectories)
            {
                foreach (ICaptureSite site in directory.Sites)
                {
                    bool alliedMine = site.Kind == CaptureSiteKind.Mining && _players.IsAllied(_owner.Id, site.Owner);
                    EnemyPatrolPointKind kind = site.Kind switch
                    {
                        CaptureSiteKind.Mining => alliedMine ? EnemyPatrolPointKind.AlliedMine : EnemyPatrolPointKind.Mine,
                        CaptureSiteKind.Dock => EnemyPatrolPointKind.Dock,
                        _ => EnemyPatrolPointKind.Satellite
                    };
                    Memory.Register($"site:{siteIndex++}", ToPoint(site.Center), kind, alliedMine ? 5f : 3f);
                }
            }
            _liveIntel.Clear();
            IReadOnlyList<AiWorldSnapshot.Entry> structures = _worldSnapshot.Structures;
            for (int i = 0; i < structures.Count; i++)
            {
                AiWorldSnapshot.Entry entry = structures[i];
                if (!_players.IsHostile(_owner.Id, entry.Owner))
                {
                    continue;
                }

                string id = $"structure:{entry.Id}";
                _liveIntel.Add(id);
                if (_vision.IsVisible(_owner.Id, entry.Entity) || entry.IsPlayerBase)
                {
                    Memory.Register(id, ToPoint(entry.Position), EnemyPatrolPointKind.HostileStructure, 2f);
                }
            }
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (_intel.GetConfidence(sighting, now) <= 0f)
                {
                    continue;
                }

                bool structure = _entities.TryGetEntity(sighting.EntityId, out IEntity entity) &&
                    entity.Status.ShipClass == ShipClass.Structure;
                EnemyPatrolPoint point = Memory.Register($"intel:{sighting.EntityId}", sighting.Position,
                    structure ? EnemyPatrolPointKind.HostileStructure : EnemyPatrolPointKind.Intel, structure ? 2f : 1f);
                _liveIntel.Add(point.Id);
                if (sighting.SeenAt > point.LastSeenTime)
                {
                    Memory.Observe(point.Id, sighting.SeenAt);
                }
            }
            _expiredIntel.Clear();
            foreach (EnemyPatrolPoint point in Memory.Entries)
            {
                if ((point.Id.StartsWith("intel:") || point.Id.StartsWith("structure:")) &&
                    !_liveIntel.Contains(point.Id))
                {
                    _expiredIntel.Add(point.Id);
                }

                if (!_vision.IsVisible(_owner.Id, ToVector(point.Position)))
                {
                    continue;
                }

                Memory.Observe(point.Id, now);
            }
            foreach (string expired in _expiredIntel)
            {
                Memory.Remove(expired);
            }

            ReportVisits(now);
            if (now >= Memory.NextCoverageTime)
            {
                Memory.NextCoverageTime = now + COVERAGE_SECONDS;
                int seen = 0, total = 0;
                float maxStaleness = 0f, poiMax = 0f;
                string stalest = "none";
                foreach (EnemyPatrolPoint point in Memory.Entries)
                {
                    float age = point.Staleness(now);
                    if (point.IsSector)
                    {
                        total++;
                        if (point.LastSeenTime >= 0f)
                        {
                            seen++;
                        }

                        maxStaleness = Mathf.Max(maxStaleness, age);
                    }
                    else if (age > poiMax) { poiMax = age; stalest = point.Id; }
                }
                Log("patrolCoverage", $"sectorsSeen={seen}/{total};maxStaleness={maxStaleness:F1};poiMaxStaleness={poiMax:F1};stalestPoi={stalest}");
            }
        }

        public bool TryGetTarget(string unit, Vector3 origin, Func<Vector3, bool> isSafe, out Vector3 target)
        {
            float now = BattleClock.CurrentElapsed;
            Sample(now);
            FormationPoint start = ToPoint(origin);
            EnemyPatrolPoint current = null;
            if (_targets.TryGetValue(unit, out string currentId))
            {
                Memory.TryGet(currentId, out current);
            }

            bool stalled = false;
            if (current != null && _progress.TryGetValue(unit, out var progress))
            {
                float distance = current.Travel(start);
                if (distance < progress.Distance - 1f)
                {
                    _progress[unit] = (distance, now);
                }
                else
                {
                    stalled = now - progress.At >= STALL_SECONDS;
                }
            }
            if (stalled)
            {
                _stalledTargets[unit] = (current.Id, now + STALL_SECONDS);
            }

            _stalledTargets.TryGetValue(unit, out var blocked);
            bool Eligible(EnemyPatrolPoint point) => point.Staleness(now) > SAMPLE_SECONDS &&
                (point.Id != blocked.Id || now >= blocked.Until) &&
                !_areas.IsBlocked(_owner.Id, ToVector(point.Position)) && isSafe(ToVector(point.Position));
            EnemyPatrolPoint best = Memory.Select(start, now, Eligible, out float runnerUp);
            if (!_commitments.TryGetValue(unit, out EnemyTargetCommitment commitment))
            {
                commitment = new EnemyTargetCommitment();
                _commitments.Add(unit, commitment);
            }
            bool valid = current != null && Eligible(current);
            string selected = commitment.Select(best == null ? null : best.Id, best == null ? 0f : best.Score(start, now),
                current == null ? null : current.Id, current == null ? 0f : current.Score(start, now), valid, now,
                stalled ? "stalled" : current != null && current.Staleness(now) <= SAMPLE_SECONDS ? "visited" : "unsafe");
            target = default;
            if (commitment.Changed)
            {
                _visitedTargets.Remove(unit);
                Log("objectiveSwitch", $"domain=patrol;fromId={commitment.LastFromId};toId={commitment.LastToId};fromScore={commitment.LastFromScore:F3};toScore={commitment.LastToScore:F3};margin={EnemyTargetCommitment.SWITCH_MARGIN:F2};heldSeconds={commitment.LastHeldSeconds:F1};cause={commitment.LastCause}");
            }
            if (selected == null) { _targets.Remove(unit); return false; }
            _targets[unit] = selected;
            Memory.TryGet(selected, out EnemyPatrolPoint chosen);
            if (commitment.Changed)
            {
                _progress[unit] = (chosen.Travel(start), now);
            }

            target = ToVector(chosen.Position);
            if (commitment.Changed)
            {
                Log("patrolTarget", $"unit={unit};target={chosen.Id};poiKind={EnemyPatrolPointKindLabels.ToLabel(chosen.Kind)};staleness={chosen.Staleness(now):F1};value={chosen.Value:F1};travel={chosen.Travel(start):F1};score={chosen.Score(start, now):F3};runnerUp={runnerUp:F3}");
            }

            return true;
        }


        /// <summary>
        /// P6 stealth scout (user 2026-12-09: scout where many enemies are): a capturable zone held by a hostile player
        /// whose relay point is not freshly seen. The held target stays until it is seen (arrival) or unreachable; then
        /// the zone with the most hostile ships whose sighting is stale (older than <see cref="IntelConfidence.FRESH_AGE"/>)
        /// wins, ties going to the zone seen longest ago.
        /// </summary>
        /// <param name="currentId">The relay point the scout holds; null for none.</param>
        /// <param name="staleShips">Stale hostile ship sightings inside the chosen zone.</param>
        public bool TryGetStealthScoutTarget(string currentId, Func<Vector3, bool> isReachable, out string targetId,
            out Vector3 target, out int staleShips)
        {
            float now = BattleClock.CurrentElapsed;
            Sample(now);
            targetId = null;
            target = default;
            staleShips = 0;
            float bestStaleness = 0f;
            for (int i = 0; i < _zones.Zones.Count; i++)
            {
                ReinforcementZone zone = _zones.Zones[i];
                string id = RelayId(i);
                if (!zone.IsCapturable || !_players.IsHostile(_owner.Id, zone.Owner) ||
                    !Memory.TryGet(id, out EnemyPatrolPoint point) || point.Staleness(now) <= SAMPLE_SECONDS)
                {
                    continue;
                }

                int stale = CountStaleShips(zone, now);
                float staleness = point.Staleness(now);
                bool held = id == currentId;
                bool better = targetId == null || stale > staleShips || stale == staleShips && staleness > bestStaleness;
                if ((held || better) && isReachable(ToVector(point.Position)))
                {
                    targetId = id;
                    target = ToVector(point.Position);
                    staleShips = stale;
                    bestStaleness = staleness;
                    if (held)
                    {
                        return true;
                    }
                }
            }

            return targetId != null;
        }

        /// <summary>The point was in own vision within the last sample interval (a scout reached it).</summary>
        public bool WasJustSeen(string pointId) => Memory.TryGet(pointId, out EnemyPatrolPoint point) &&
            point.Staleness(BattleClock.CurrentElapsed) <= SAMPLE_SECONDS;

        // The relay point ids of Sample, built once per zone index.
        private string RelayId(int index)
        {
            while (_relayIds.Count <= index)
            {
                _relayIds.Add($"relay:{_relayIds.Count}");
            }

            return _relayIds[index];
        }

        private int CountStaleShips(ReinforcementZone zone, float now)
        {
            int count = 0;
            foreach (HostileSighting sighting in _intel.Sightings)
            {
                if (sighting.UnitTypeId.IsShip && now - sighting.SeenAt > IntelConfidence.FRESH_AGE &&
                    _players.IsHostile(_owner.Id, sighting.Owner) && zone.Contains(ToVector(sighting.Position)))
                {
                    count++;
                }
            }

            return count;
        }

        public void Release(string unit)
        {
            _targets.Remove(unit);
            _commitments.Remove(unit);
            _visitedTargets.Remove(unit);
            _progress.Remove(unit);
            _stalledTargets.Remove(unit);
        }

        private void ReportVisits(float now)
        {
            foreach (KeyValuePair<string, string> target in _targets)
            {
                if (!_visitedTargets.Contains(target.Key) && Memory.TryGet(target.Value, out EnemyPatrolPoint point) &&
                    point.LastSeenTime >= 0f && now - point.LastSeenTime <= SAMPLE_SECONDS &&
                    _vision.IsVisible(_owner.Id, ToVector(point.Position)))
                {
                    _visitedTargets.Add(target.Key);
                    Log("patrolVisit", $"target={point.Id};stalenessBefore={point.LastVisitStaleness:F1};unit={target.Key}");
                }
            }
        }

        // Invariant culture: a comma decimal separator breaks number parsing in the CSV.
        private void Log(string kind, FormattableString reason) =>
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, kind, FormattableString.Invariant(reason));
    }
}
