using System.Collections.Generic;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using UnityEngine;
using Random = System.Random;

namespace EmpireAtWar.Battle.Map
{
    /// <summary>
    /// Places the neutral Merchant Space Docks beside a lane, outside every base: one near each side's station, or
    /// one shared dock. All valid spots of a grid are collected before one is drawn, because crowded Small maps
    /// offer only a handful.
    /// </summary>
    public sealed class DockPlacer
    {
        /// <summary>Free gap between the dock's hull and the footprint of any other capture site.</summary>
        public const float SITE_GAP = 150f;
        /// <summary>How much farther than the lane corridor's edge the dock may sit.</summary>
        public const float LANE_BAND_WIDTH = 400f;
        /// <summary>Farthest team's nearest-station distance over the closest team's at a preferred spot.</summary>
        public const float FAIR_DISTANCE_RATIO = 1.2f;
        /// <summary>A side's dock is at least this many times farther from every other side's station than from its own.</summary>
        public const float SIDE_DISTANCE_RATIO = 1.5f;
        private const float GRID_STEP = 100f;
        private const int SALT = 0x444F434B;

        private readonly MapGenerationSettings _settings;
        private readonly float _radius;

        public DockPlacer(MapGenerationSettings settings, float radius)
        {
            _settings = settings;
            _radius = radius;
        }

        /// <summary>Adds one dock to the nodes, or nothing when no spot fits.</summary>
        /// <param name="approach">Dock to the nearest lane; asteroid fields must keep it open like a lane.</param>
        /// <summary>
        /// Adds docks to the nodes: up to <paramref name="limit"/>, at most <see cref="MapSizeSettings.DockCount"/>.
        /// The first takes any valid spot. Each further one takes only a spot equally far from every team, so fewer
        /// may be placed.
        /// </summary>
        /// <param name="approaches">Gets one line per dock to its nearest lane; asteroid fields must keep it open
        /// like a lane.</param>
        /// <returns>False when not even one dock fits.</returns>
        /// <summary>
        /// Adds the docks to the nodes. A two-sided battle on a map with <see cref="MapSizeSettings.DockCount"/> 2
        /// gets one dock just outside each side's base, when <paramref name="limit"/> allows two and both sides
        /// have an equal spot. Every other battle gets one shared dock, equally far from all sides where possible.
        /// </summary>
        /// <param name="approaches">Gets one line per dock to its nearest lane; asteroid fields must keep it open
        /// like a lane.</param>
        /// <returns>False when not even one dock fits.</returns>
        public bool TryPlace(MapSizeSettings size, IReadOnlyList<MapStation> stations,
            IReadOnlyList<PlayerSlot> players, List<MapNode> nodes, IReadOnlyList<MapLane> lanes,
            IReadOnlyList<HazardShape> hazards, IReadOnlyList<FieldVolume> reserved, int seed, int limit,
            List<MapLane> approaches)
        {
            List<Vector3> spots = FindSpots(size, stations, nodes, lanes, hazards, reserved);
            if (spots.Count == 0) return false;
            Random random = new Random(seed ^ SALT);
            List<Vector3> docks = new List<Vector3>();
            if (Mathf.Min(limit, size.DockCount) > 1) AddSideDocks(docks, spots, size, stations, players, random);
            if (docks.Count == 0)
            {
                List<Vector3> fair = spots.FindAll(spot => IsFair(spot, stations, players));
                List<Vector3> choices = fair.Count > 0 ? fair : spots;
                docks.Add(choices[random.Next(choices.Count)]);
            }
            foreach (Vector3 position in docks)
            {
                int pointId = 0;
                foreach (MapNode node in nodes)
                {
                    pointId = Mathf.Max(pointId, node.PointId + 1);
                }
                nodes.Add(new MapNode(MapNodeKind.DockSite, position, PlayerId.None, _radius, pointId) { Mirror = nodes.Count });
                approaches.Add(CreateApproach(position, lanes));
            }
            return true;
        }

        // Draws one spot near the first side's base that has an equal partner near the other side's base, and adds both.
        private static void AddSideDocks(List<Vector3> docks, List<Vector3> spots, MapSizeSettings size,
            IReadOnlyList<MapStation> stations, IReadOnlyList<PlayerSlot> players, Random random)
        {
            List<TeamId> teams = new List<TeamId>();
            foreach (MapStation station in stations)
            {
                TeamId team = MapTeamLookup.GetTeam(station.Owner, players);
                if (!teams.Contains(team)) teams.Add(team);
            }
            if (teams.Count != 2) return;
            List<SideSpot> first = FindSideSpots(spots, size, stations, players, teams[0]);
            List<SideSpot> second = FindSideSpots(spots, size, stations, players, teams[1]);
            List<(Vector3, Vector3)> pairs = new List<(Vector3, Vector3)>();
            foreach (SideSpot spot in first)
            {
                float closest = float.MaxValue;
                Vector3 partner = default;
                foreach (SideSpot other in second)
                {
                    if (!IsEqual(spot.Own, other.Own) || !IsEqual(spot.Enemy, other.Enemy)) continue;
                    float difference = Mathf.Abs(spot.Own - other.Own) + Mathf.Abs(spot.Enemy - other.Enemy);
                    if (difference >= closest) continue;
                    closest = difference;
                    partner = other.Position;
                }
                if (closest < float.MaxValue) pairs.Add((spot.Position, partner));
            }
            if (pairs.Count == 0) return;
            (Vector3 own, Vector3 enemy) = pairs[random.Next(pairs.Count)];
            docks.Add(own);
            docks.Add(enemy);
        }

        // Spots just outside the side's base that lie clearly nearer to it than to any other station.
        private static List<SideSpot> FindSideSpots(List<Vector3> spots, MapSizeSettings size,
            IReadOnlyList<MapStation> stations, IReadOnlyList<PlayerSlot> players, TeamId side)
        {
            List<SideSpot> result = new List<SideSpot>();
            foreach (Vector3 spot in spots)
            {
                float own = float.MaxValue;
                float enemy = float.MaxValue;
                foreach (MapStation station in stations)
                {
                    float distance = PlanarGeometry.Distance(spot, station.Position);
                    if (MapTeamLookup.GetTeam(station.Owner, players).Equals(side)) own = Mathf.Min(own, distance);
                    else enemy = Mathf.Min(enemy, distance);
                }
                if (own <= size.DockStationDistance + size.DockSideBand && enemy >= own * SIDE_DISTANCE_RATIO)
                    result.Add(new SideSpot(spot, own, enemy));
            }
            return result;
        }

        private static bool IsEqual(float a, float b) =>
            Mathf.Max(a, b) <= Mathf.Min(a, b) * FAIR_DISTANCE_RATIO;

        private readonly struct SideSpot
        {
            public readonly Vector3 Position;
            /// <summary>Distance to the nearest station of the spot's side.</summary>
            public readonly float Own;
            /// <summary>Distance to the nearest station of the other side.</summary>
            public readonly float Enemy;

            public SideSpot(Vector3 position, float own, float enemy)
            {
                Position = position;
                Own = own;
                Enemy = enemy;
            }
        }

        /// <summary>Every grid spot that keeps the dock's clearances.</summary>
        public List<Vector3> FindSpots(MapSizeSettings size, IReadOnlyList<MapStation> stations,
            IReadOnlyList<MapNode> nodes, IReadOnlyList<MapLane> lanes, IReadOnlyList<HazardShape> hazards,
            IReadOnlyList<FieldVolume> reserved)
        {
            List<Vector3> spots = new List<Vector3>();
            float inset = _radius + _settings.ZoneClearance;
            for (float x = size.Bounds.Min.x + inset; x <= size.Bounds.Max.x - inset; x += GRID_STEP)
            for (float z = size.Bounds.Min.y + inset; z <= size.Bounds.Max.y - inset; z += GRID_STEP)
            {
                Vector3 spot = new Vector3(x, 0f, z);
                if (Fits(spot, size, stations, nodes, lanes, hazards, reserved)) spots.Add(spot);
            }
            return spots;
        }

        private bool Fits(Vector3 spot, MapSizeSettings size, IReadOnlyList<MapStation> stations,
            IReadOnlyList<MapNode> nodes, IReadOnlyList<MapLane> lanes, IReadOnlyList<HazardShape> hazards,
            IReadOnlyList<FieldVolume> reserved)
        {
            float corridor = size.MinLaneWidth * 0.5f;
            foreach (MapStation station in stations)
            {
                if (PlanarGeometry.Distance(spot, station.Position) < size.DockStationDistance) return false;
            }
            if (size.CentralObstacleRadius > 0f && PlanarGeometry.Distance(spot, PlanarGeometry.GetCenter(size.Bounds)) <
                size.CentralObstacleRadius + _radius + corridor)
                return false;
            foreach (FieldVolume wall in size.StructuralFields)
            {
                if (PlanarGeometry.Distance(spot, wall.Center) < wall.Radius + _radius + corridor) return false;
            }
            foreach (FieldVolume wall in reserved)
            {
                if (PlanarGeometry.Distance(spot, wall.Center) < wall.Radius + _radius + _settings.ZoneClearance) return false;
            }
            foreach (MapNode node in nodes)
            {
                bool isRelay = node.Kind is MapNodeKind.DefaultZone or MapNodeKind.CapturableZone;
                if (PlanarGeometry.Distance(spot, node.Center) < node.Radius + _radius + (isRelay ? 0f : SITE_GAP)) return false;
            }

            // Beside a lane, never on it: the narrowest corridor stays open, and the lane stays within reach.
            MapLane approach = CreateApproach(spot, lanes);
            float laneDistance = PlanarGeometry.Distance(approach.Points[0], approach.Points[1]);
            if (laneDistance < corridor + _radius || laneDistance > corridor + _radius + LANE_BAND_WIDTH) return false;
            // No wall between dock and lane: the approach would cut through it or end at it.
            foreach (FieldVolume wall in size.StructuralFields)
            {
                if (PlanarGeometry.DistanceToPolyline(wall.Center, approach.Points) < wall.Radius + corridor) return false;
            }
            foreach (FieldVolume wall in reserved)
            {
                if (PlanarGeometry.DistanceToPolyline(wall.Center, approach.Points) < wall.Radius + _radius) return false;
            }
            foreach (HazardShape hazard in hazards)
            {
                if (hazard.SignedDistance(spot) <= _radius + hazard.CellSize) return false;
            }
            return true;
        }

        private static bool IsFair(Vector3 spot, IReadOnlyList<MapStation> stations, IReadOnlyList<PlayerSlot> players)
        {
            Dictionary<TeamId, float> nearest = new Dictionary<TeamId, float>();
            foreach (MapStation station in stations)
            {
                TeamId team = MapTeamLookup.GetTeam(station.Owner, players);
                float distance = PlanarGeometry.Distance(spot, station.Position);
                if (!nearest.TryGetValue(team, out float closest) || distance < closest) nearest[team] = distance;
            }
            float minimum = float.MaxValue;
            float maximum = 0f;
            foreach (float distance in nearest.Values)
            {
                minimum = Mathf.Min(minimum, distance);
                maximum = Mathf.Max(maximum, distance);
            }
            return maximum <= minimum * FAIR_DISTANCE_RATIO;
        }

        private static MapLane CreateApproach(Vector3 dock, IReadOnlyList<MapLane> lanes)
        {
            Vector3 nearest = dock;
            float distance = float.MaxValue;
            foreach (MapLane lane in lanes)
            {
                Vector3 point = PlanarGeometry.GetClosestPoint(dock, lane.Points);
                float candidate = PlanarGeometry.Distance(dock, point);
                if (candidate >= distance) continue;
                distance = candidate;
                nearest = point;
            }
            return new MapLane(new[] { dock, nearest });
        }
    }
}
