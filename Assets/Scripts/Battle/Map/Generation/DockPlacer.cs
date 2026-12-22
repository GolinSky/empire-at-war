using System.Collections.Generic;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using UnityEngine;
using Random = System.Random;

namespace EmpireAtWar.Battle.Map
{
    /// <summary>
    /// Places the neutral Merchant Space Dock beside a lane, far from every station. All valid spots of a grid are
    /// collected before one is drawn, because crowded Small maps offer only a handful.
    /// </summary>
    public sealed class DockPlacer
    {
        /// <summary>Free gap between the dock's hull and the footprint of any other capture site.</summary>
        public const float SITE_GAP = 150f;
        /// <summary>How much farther than the lane corridor's edge the dock may sit.</summary>
        public const float LANE_BAND_WIDTH = 400f;
        /// <summary>Farthest team's nearest-station distance over the closest team's at a preferred spot.</summary>
        public const float FAIR_DISTANCE_RATIO = 1.2f;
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
        public bool TryPlace(MapSizeSettings size, IReadOnlyList<MapStation> stations,
            IReadOnlyList<PlayerSlot> players, List<MapNode> nodes, IReadOnlyList<MapLane> lanes,
            IReadOnlyList<HazardShape> hazards, IReadOnlyList<FieldVolume> reserved, int seed, out MapLane approach)
        {
            approach = null;
            List<Vector3> spots = FindSpots(size, stations, nodes, lanes, hazards, reserved);
            if (spots.Count == 0) return false;
            List<Vector3> fair = spots.FindAll(spot => IsFair(spot, stations, players));
            List<Vector3> choices = fair.Count > 0 ? fair : spots;
            Vector3 position = choices[new Random(seed ^ SALT).Next(choices.Count)];
            int pointId = 0;
            foreach (MapNode node in nodes)
            {
                pointId = Mathf.Max(pointId, node.PointId + 1);
            }
            nodes.Add(new MapNode(MapNodeKind.DockSite, position, PlayerId.None, _radius, pointId) { Mirror = nodes.Count });
            approach = CreateApproach(position, lanes);
            return true;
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
