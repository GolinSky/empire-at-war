using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace EmpireAtWar.Battle.Map
{
    public sealed class HazardPlacer
    {
        private const int HAZARD_SALT = 0x4E454255;
        private const int STORM_ATTEMPTS = 400;
        private const int NEBULA_RADIUS_STEPS = 4;
        // A nebula never shrinks below this many relay capture radii, so the relay keeps gas around it.
        private const float NEBULA_MIN_RELAY_SCALE = 2f;
        // Storms sit in the middle stretch of a lane, away from the relays the lane connects.
        private const float LANE_MIN_SHARE = 0.3f;
        private const float LANE_MAX_SHARE = 0.7f;
        private const float STORM_SHRINK_FLOOR = 0.6f;
        // Orbital Ring's central ion storm radius as a share of the map side; it wraps the central planet.
        private const float CENTRAL_STORM_SHARE = 0.13f;
        // Chance a flagged planet's first nebula covers the main relay; unflagged planets never do.
        private const float MAIN_RELAY_NEBULA_CHANCE = 0.25f;
        // Distance-grid resolution as a share of the map side, clamped in metres.
        private const float CELL_SHARE = 1f / 400f;
        private const float MIN_CELL_SIZE = 8f;
        private const float MAX_CELL_SIZE = 20f;
        private readonly MapGenerationSettings _settings;

        public HazardPlacer(MapGenerationSettings settings)
        {
            _settings = settings;
        }

        /// <summary>Nebulas cover an outer relay with wide gas around it; ion storms sit across lanes as obstacles.
        /// Half the zones (rounded up) are nebulas.</summary>
        /// <param name="mayCoverMainRelay">The planet allows a nebula on the main relay (rare roll).</param>
        public IReadOnlyList<HazardSpot> Place(MapSizeSettings size, IReadOnlyList<MapStation> stations,
            IReadOnlyList<MapNode> nodes, IReadOnlyList<MapLane> lanes, bool mayCoverMainRelay, int seed)
        {
            List<HazardSpot> result = new List<HazardSpot>();
            if (_settings.Hazards.Count == 0 || size.HazardCount == 0)
                return result;

            SpaceHazardData nebulaData = GetPreset(HazardType.Nebula);
            SpaceHazardData stormData = GetPreset(HazardType.IonStorm);
            Random random = new Random(seed ^ HAZARD_SALT);
            Vector2 middle = (size.Bounds.Min + size.Bounds.Max) * 0.5f;
            Vector3 center = new Vector3(middle.x, 0f, middle.y);
            float side = Mathf.Min(size.Bounds.Max.x - size.Bounds.Min.x, size.Bounds.Max.y - size.Bounds.Min.y);
            float cellSize = Mathf.Clamp(side * CELL_SHARE, MIN_CELL_SIZE, MAX_CELL_SIZE);
            int nebulaCount = (size.HazardCount + 1) / 2;
            int stormCount = size.HazardCount - nebulaCount;
            bool centralStorm = size.IsArchetypeLayout && size.Archetype == MapArchetypeKind.OrbitalRing;
            if (centralStorm && stormCount > 0)
            {
                HazardSpot storm = HazardCloudGenerator.CreateRound(stormData, center, side * CENTRAL_STORM_SHARE, cellSize);
                if (Fits(storm, size, stations, result)) result.Add(storm);
                stormCount--;
            }

            // Nebula targets: the outer relays, shuffled. A flagged planet may, on a rare roll, put its first nebula
            // on the main relay instead, when the center is free.
            bool onMainRelay = mayCoverMainRelay && !centralStorm && random.NextDouble() < MAIN_RELAY_NEBULA_CHANCE;
            List<MapNode> relays = new List<MapNode>();
            foreach (MapNode node in nodes)
                if (node.Kind == MapNodeKind.CapturableZone && !node.IsMain)
                    relays.Add(node);
            for (int i = relays.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (relays[i], relays[j]) = (relays[j], relays[i]);
            }
            if (onMainRelay)
                foreach (MapNode node in nodes)
                    if (node.IsMain)
                        relays.Insert(0, node);
            int placedNebulas = 0;
            foreach (MapNode relay in relays)
            {
                if (placedNebulas == nebulaCount) break;
                float largest = side * Range(random, size.NebulaRadiusShare);
                float smallest = Mathf.Min(largest, relay.Radius * NEBULA_MIN_RELAY_SCALE);
                for (int step = 0; step < NEBULA_RADIUS_STEPS; step++)
                {
                    float radius = Mathf.Lerp(largest, smallest, step / (NEBULA_RADIUS_STEPS - 1f));
                    HazardSpot nebula = HazardCloudGenerator.CreateRound(nebulaData, relay.Center, radius, cellSize);
                    if (!Fits(nebula, size, stations, result)) continue;
                    result.Add(nebula);
                    placedNebulas++;
                    break;
                }
            }

            // Ion storms: the middle of a lane, so the route runs straight through the storm.
            int placedStorms = 0;
            for (int attempt = 0; attempt < STORM_ATTEMPTS && placedStorms < stormCount && lanes.Count > 0; attempt++)
            {
                float radius = side * Range(random, size.HazardRadiusShare);
                if (attempt >= STORM_ATTEMPTS * 2 / 3)
                    radius = side * size.HazardRadiusShare.x * Mathf.Lerp(1f, STORM_SHRINK_FLOOR,
                        Mathf.InverseLerp(STORM_ATTEMPTS * 2f / 3f, STORM_ATTEMPTS - 1f, attempt));
                Vector3 position = SampleLane(lanes[random.Next(lanes.Count)],
                    Mathf.Lerp(LANE_MIN_SHARE, LANE_MAX_SHARE, (float)random.NextDouble()));
                HazardSpot storm = HazardCloudGenerator.CreateRound(stormData, position, radius, cellSize);
                if (!Fits(storm, size, stations, result)) continue;
                result.Add(storm);
                placedStorms++;
            }
            return result;
        }

        private SpaceHazardData GetPreset(HazardType type)
        {
            foreach (SpaceHazardData preset in _settings.Hazards)
                if (preset.HazardType == type) return preset;
            throw new System.InvalidOperationException($"Map generation requires a {type} hazard preset.");
        }

        private static Vector3 SampleLane(MapLane lane, float share)
        {
            IReadOnlyList<Vector3> points = lane.Points;
            float length = 0f;
            for (int i = 1; i < points.Count; i++)
                length += Vector3.Distance(points[i - 1], points[i]);
            float target = length * share;
            for (int i = 1; i < points.Count; i++)
            {
                float segment = Vector3.Distance(points[i - 1], points[i]);
                if (target <= segment && segment > 0f)
                    return Vector3.Lerp(points[i - 1], points[i], target / segment);
                target -= segment;
            }
            return points[points.Count - 1];
        }

        // Zones keep their center on the map, stay off home stations and never overlap each other; relays, sites,
        // fields and the planet do not stop them, and a big nebula may reach past the map edge.
        private bool Fits(HazardSpot spot, MapSizeSettings size, IReadOnlyList<MapStation> stations,
            IReadOnlyList<HazardSpot> placed)
        {
            Vector3 middle = spot.Center;
            if (middle.x < size.Bounds.Min.x || middle.x > size.Bounds.Max.x ||
                middle.z < size.Bounds.Min.y || middle.z > size.Bounds.Max.y)
                return false;
            foreach (MapStation station in stations)
                if (spot.GetClearance(station.Position) <= station.Radius + _settings.ZoneClearance)
                    return false;
            foreach (HazardSpot other in placed)
                if (spot.GetClearance(other) <= 0f)
                    return false;
            return true;
        }

        private static float Range(Random random, Vector2 range)
        {
            return Mathf.Lerp(range.x, range.y, (float)random.NextDouble());
        }
    }
}
