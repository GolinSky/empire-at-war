using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace EmpireAtWar.Battle.Map
{
    public sealed class HazardPlacer
    {
        private const int HAZARD_SALT = 0x4E454255;
        private const int MAX_PAIR_ATTEMPTS = 6000;
        private const int SINGLE_PAIR_ATTEMPTS = 600;
        private const int SINGLE_PAIR_SWEEP_ATTEMPTS = 128;
        private const int MAX_CANDIDATE_PAIRS = 64;
        private const float RELAY_SEGMENT_MIN_SHARE = 0.35f;
        private const float RELAY_SEGMENT_MAX_SHARE = 0.65f;
        private const float SHRINK_FLOOR = 0.5f;
        // Orbital Ring's central ion storm radius as a share of the map side.
        private const float CENTRAL_STORM_SHARE = 0.13f;
        // Share of maps that also get a zone on the centre, when nothing sits there.
        private const float CENTER_ZONE_CHANCE = 0.3f;
        private const int CENTER_RADIUS_STEPS = 4;
        // Keeps the map centre open between the two single-pair zones.
        private const float ISLAND_MIN_OFFSET = 0.15f;
        private const float ISLAND_MAX_OFFSET = 0.42f;
        // Distance-grid resolution as a share of the map side, clamped in metres.
        private const float CELL_SHARE = 1f / 400f;
        private const float MIN_CELL_SIZE = 8f;
        private const float MAX_CELL_SIZE = 20f;
        private readonly MapGenerationSettings _settings;
        private readonly PointOfInterestPlacer _points;

        public HazardPlacer(MapGenerationSettings settings, PointOfInterestPlacer points)
        {
            _settings = settings;
            _points = points;
        }

        /// <param name="reserved">Shortcut walls already placed; zones keep clear of them.</param>
        public IReadOnlyList<HazardSpot> Place(MapSizeSettings size, IReadOnlyList<MapStation> stations,
            IReadOnlyList<MapNode> nodes, IReadOnlyList<FieldVolume> reserved, int seed)
        {
            List<HazardSpot> result = new List<HazardSpot>();
            if (_settings.Hazards.Count == 0 || size.HazardCount == 0)
                return result;

            Random random = new Random(seed ^ HAZARD_SALT);
            int firstPreset = random.Next(_settings.Hazards.Count);
            Vector2 middle = (size.Bounds.Min + size.Bounds.Max) * 0.5f;
            Vector3 center = new Vector3(middle.x, 0f, middle.y);
            float side = Mathf.Min(size.Bounds.Max.x - size.Bounds.Min.x, size.Bounds.Max.y - size.Bounds.Min.y);
            float cellSize = Mathf.Clamp(side * CELL_SHARE, MIN_CELL_SIZE, MAX_CELL_SIZE);
            bool centralStorm = size.IsArchetypeLayout && size.Archetype == MapArchetypeKind.OrbitalRing;
            if (centralStorm)
            {
                SpaceHazardData stormData = null;
                foreach (SpaceHazardData preset in _settings.Hazards)
                    if (preset.HazardType == HazardType.IonStorm) stormData = preset;
                if (ReferenceEquals(stormData, null))
                    throw new System.InvalidOperationException("Orbital Ring requires an Ion Storm hazard preset.");
                // The storm wraps the central planet; it shrinks toward the planet until the off-centre main relay is clear.
                float planetShare = size.CentralObstacleRadius / side;
                for (int step = 0; step < CENTER_RADIUS_STEPS && result.Count == 0; step++)
                {
                    float share = Mathf.Lerp(CENTRAL_STORM_SHARE, planetShare, step / (CENTER_RADIUS_STEPS - 1f));
                    HazardSpot storm = HazardCloudGenerator.CreateRound(stormData, center, side * share, cellSize);
                    if (Fits(storm, size, stations, nodes, reserved, true)) result.Add(storm);
                }
                if (result.Count == 0) return result;
            }
            Vector3 splitAxis = GetSplitAxis(stations, center);
            // A single pair sits on the line between the teams, so each zone is fair on its own.
            bool islands = size.HazardCount == 2;
            List<MapNode> relayTargets = new List<MapNode>();
            for (int i = 0; i < nodes.Count; i++)
                if (nodes[i].Kind == MapNodeKind.CapturableZone && !nodes[i].IsMain && nodes[i].Mirror >= i)
                    relayTargets.Add(nodes[i]);
            SpaceHazardData data = _settings.Hazards[firstPreset];
            List<HazardSpot> candidates = new List<HazardSpot>();
            List<int> selected = new List<int>();
            List<bool[]> conflicts = new List<bool[]>();
            int attempts = islands ? SINGLE_PAIR_ATTEMPTS : MAX_PAIR_ATTEMPTS;
            for (int attempt = 0; attempt < attempts; attempt++)
            {
                // Search the smallest configured zone explicitly when random candidates miss a narrow gap.
                int sweepIndex = attempt - (SINGLE_PAIR_ATTEMPTS - SINGLE_PAIR_SWEEP_ATTEMPTS);
                bool sweep = islands && sweepIndex >= 0;
                bool preferRelay = relayTargets.Count > 0 && attempt < attempts / 2 &&
                    candidates.Count < MAX_CANDIDATE_PAIRS;
                float radius = side * (sweep ? size.HazardRadiusShare.x : Range(random, size.HazardRadiusShare));
                // Crowded maps: over the last third of attempts, zones shrink toward SHRINK_FLOOR of the minimum radius.
                if (attempt >= attempts * 2 / 3)
                    radius = side * size.HazardRadiusShare.x * Mathf.Lerp(1f, SHRINK_FLOOR,
                        Mathf.InverseLerp(attempts * 2f / 3f, attempts - 1f, attempt));
                Vector3 position;
                if (size.IsArchetypeLayout)
                {
                    Quaternion orientation = Quaternion.Euler(0f, size.SkeletonAngle, 0f);
                    Vector3 axis = orientation * Vector3.right;
                    Vector3 normal = orientation * Vector3.forward;
                    float along = Mathf.Lerp(-0.32f, 0.32f, (float)random.NextDouble()) * side;
                    float across = Mathf.Lerp(0.15f, 0.32f, (float)random.NextDouble()) * side;
                    position = center + axis * along + normal * across;
                    bool plugs = size.Archetype == MapArchetypeKind.AsteroidBelt ||
                        size.Archetype == MapArchetypeKind.TwinPass;
                    if (plugs && attempt < attempts / 2 && candidates.Count < MAX_CANDIDATE_PAIRS / 2)
                    {
                        float pass = size.Archetype == MapArchetypeKind.AsteroidBelt ? 0.31f : 0.36f;
                        position = center + axis * side * (pass + Mathf.Lerp(-0.06f, 0.06f, (float)random.NextDouble())) +
                            normal * side * Mathf.Lerp(-0.08f, 0.08f, (float)random.NextDouble());
                    }
                }
                else if (preferRelay)
                {
                    float progress = Mathf.Lerp(RELAY_SEGMENT_MIN_SHARE, RELAY_SEGMENT_MAX_SHARE,
                        (float)random.NextDouble());
                    position = Vector3.Lerp(center, relayTargets[attempt % relayTargets.Count].Center, progress);
                }
                else if (islands)
                {
                    float offset = side * Mathf.Lerp(ISLAND_MIN_OFFSET, ISLAND_MAX_OFFSET, sweep
                        ? sweepIndex / (float)(SINGLE_PAIR_SWEEP_ATTEMPTS - 1) : (float)random.NextDouble());
                    position = center + splitAxis * offset;
                }
                else
                {
                    Vector2 minimum = size.Bounds.Min + Vector2.one * radius;
                    Vector2 maximum = size.Bounds.Max - Vector2.one * radius;
                    if (minimum.x > maximum.x || minimum.y > maximum.y) continue;
                    position = new Vector3(Mathf.Lerp(minimum.x, maximum.x, (float)random.NextDouble()), 0f,
                        Mathf.Lerp(minimum.y, maximum.y, (float)random.NextDouble()));
                }
                HazardSpot first = HazardCloudGenerator.CreateRound(data, position, radius, cellSize);
                HazardSpot second = first.Mirror(center);
                if (!Fits(first, size, stations, nodes, reserved) || !Fits(second, size, stations, nodes, reserved) ||
                    first.GetClearance(second) <= 0f ||
                    centralStorm && (Overlaps(first, result[0]) || Overlaps(second, result[0])))
                    continue;
                candidates.Add(first);
                candidates.Add(second);
                bool[] conflictRow = new bool[conflicts.Count];
                for (int pair = 0; pair < conflictRow.Length; pair++)
                    conflictRow[pair] = Overlaps(first, candidates[pair * 2]) || Overlaps(first, candidates[pair * 2 + 1]) ||
                        Overlaps(second, candidates[pair * 2]) || Overlaps(second, candidates[pair * 2 + 1]);
                conflicts.Add(conflictRow);
                // Backtrack over valid pairs: an early wide zone must not permanently exclude a later pair.
                if (!SelectPairs(conflicts, selected, 0, size.HazardCount / 2))
                {
                    if (candidates.Count >= MAX_CANDIDATE_PAIRS * 2) break;
                    continue;
                }
                for (int pair = 0; pair < selected.Count; pair++)
                {
                    SpaceHazardData firstData = _settings.Hazards[(firstPreset + pair) % _settings.Hazards.Count];
                    SpaceHazardData secondData = islands
                        ? _settings.Hazards[(firstPreset + 1) % _settings.Hazards.Count] : firstData;
                    result.Add(candidates[selected[pair] * 2].WithData(firstData));
                    result.Add(candidates[selected[pair] * 2 + 1].WithData(secondData));
                }
                break;
            }
            if (!centralStorm && result.Count == size.HazardCount)
                TryAddCenterZone(size, stations, nodes, reserved, center, side, cellSize, random, result);
            return result;
        }

        // A zone on the map centre is point-symmetric on its own, so it stays fair to every team.
        private void TryAddCenterZone(MapSizeSettings size, IReadOnlyList<MapStation> stations,
            IReadOnlyList<MapNode> nodes, IReadOnlyList<FieldVolume> reserved, Vector3 center, float side,
            float cellSize, Random random,
            List<HazardSpot> result)
        {
            if (random.NextDouble() >= CENTER_ZONE_CHANCE) return;
            SpaceHazardData data = _settings.Hazards[random.Next(_settings.Hazards.Count)];
            for (int step = 0; step < CENTER_RADIUS_STEPS; step++)
            {
                float share = Mathf.Lerp(size.HazardRadiusShare.y, size.HazardRadiusShare.x,
                    step / (CENTER_RADIUS_STEPS - 1f));
                HazardSpot spot = HazardCloudGenerator.CreateRound(data, center, side * share, cellSize);
                if (!Fits(spot, size, stations, nodes, reserved)) continue;
                bool clear = true;
                foreach (HazardSpot placed in result)
                    if (Overlaps(spot, placed))
                    {
                        clear = false;
                        break;
                    }
                if (!clear) continue;
                result.Add(spot);
                return;
            }
        }

        private static bool Overlaps(HazardSpot first, HazardSpot second)
        {
            Bounds a = first.GetReach();
            Bounds b = second.GetReach();
            if (a.min.x > b.max.x || a.max.x < b.min.x || a.min.z > b.max.z || a.max.z < b.min.z)
                return false;
            return first.GetClearance(second) <= 0f;
        }

        private static bool SelectPairs(IReadOnlyList<bool[]> conflicts, List<int> selected, int start, int count)
        {
            if (selected.Count == count)
                return true;
            for (int i = start; i < conflicts.Count; i++)
            {
                bool clear = true;
                foreach (int chosen in selected)
                    if (conflicts[i][chosen])
                    {
                        clear = false;
                        break;
                    }
                if (!clear) continue;
                selected.Add(i);
                if (SelectPairs(conflicts, selected, i + 1, count)) return true;
                selected.RemoveAt(selected.Count - 1);
            }
            return false;
        }

        private static Vector3 GetSplitAxis(IReadOnlyList<MapStation> stations, Vector3 center)
        {
            Vector3 teamAxis = stations.Count == 2
                ? stations[0].Position - center
                : (stations[0].Position + stations[1].Position) * 0.5f - center;
            teamAxis.y = 0f;
            // Use corner signs so mixed-faction station radii cannot skew the fair axis.
            if (stations.Count == 2)
                teamAxis = new Vector3(Mathf.Sign(teamAxis.x), 0f, Mathf.Sign(teamAxis.z));
            else if (Mathf.Abs(teamAxis.x) > Mathf.Abs(teamAxis.z))
                teamAxis = new Vector3(Mathf.Sign(teamAxis.x), 0f, 0f);
            else
                teamAxis = new Vector3(0f, 0f, Mathf.Sign(teamAxis.z));
            return new Vector3(-teamAxis.z, 0f, teamAxis.x).normalized;
        }

        private bool Fits(HazardSpot spot, MapSizeSettings size, IReadOnlyList<MapStation> stations,
            IReadOnlyList<MapNode> nodes, IReadOnlyList<FieldVolume> reserved, bool allowCentralObstacle = false)
        {
            Bounds reach = spot.GetReach();
            if (reach.min.x < size.Bounds.Min.x || reach.max.x > size.Bounds.Max.x ||
                reach.min.z < size.Bounds.Min.y || reach.max.z > size.Bounds.Max.y)
                return false;
            if (!allowCentralObstacle && size.CentralObstacleRadius > 0f && spot.GetClearance(new Vector3(
                    (size.Bounds.Min.x + size.Bounds.Max.x) * 0.5f, 0f,
                    (size.Bounds.Min.y + size.Bounds.Max.y) * 0.5f)) <= size.CentralObstacleRadius)
                return false;
            foreach (FieldVolume wall in size.StructuralFields)
                if (spot.GetClearance(wall.Center) <= wall.Radius + size.FieldCellSize)
                    return false;
            foreach (FieldVolume wall in reserved)
                if (spot.GetClearance(wall.Center) <= wall.Radius + size.FieldCellSize)
                    return false;
            foreach (MapStation station in stations)
                if (spot.GetClearance(station.Position) <= station.Radius + _settings.ZoneClearance)
                    return false;
            foreach (MapNode node in nodes)
                if (spot.GetClearance(node.Center) <= _points.GetOuterRadius(node, size))
                    return false;
            return true;
        }

        private static float Range(Random random, Vector2 range)
        {
            return Mathf.Lerp(range.x, range.y, (float)random.NextDouble());
        }
    }
}
