using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Random = System.Random;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Map")]
    public sealed class DockPlacerTests
    {
        private const string SETTINGS_PATH = "Assets/Settings/Data/Models/Map/MapGenerationSettings.asset";
        private const float DOCK_RADIUS = 150f;
        private const float TOLERANCE = 0.1f;

        private static readonly HazardShape[] NO_HAZARDS = Array.Empty<HazardShape>();
        private static readonly FieldVolume[] NO_WALLS = Array.Empty<FieldVolume>();
        private static readonly Vector3[] OPPOSITE_CORNERS = { new Vector3(-1600f, 0f, 1600f), new Vector3(1600f, 0f, -1600f) };
        private static readonly MapLane[] CENTER_LANE = { Lane(new Vector3(-1500f, 0f, 0f), new Vector3(1500f, 0f, 0f)) };
        // A Medium map: one lane from base to base, so each base has spots beside it and so has the middle.
        private static readonly Vector3[] FAR_CORNERS = { new Vector3(-2500f, 0f, 2500f), new Vector3(2500f, 0f, -2500f) };
        private static readonly MapLane[] LANE_BETWEEN_BASES = { Lane(FAR_CORNERS[0], FAR_CORNERS[1]) };

        private MapGenerationSettings _settings;
        private MapSizeSettings _size;
        private DockPlacer _placer;

        [SetUp]
        public void SetUp()
        {
            _settings = AssetDatabase.LoadAssetAtPath<MapGenerationSettings>(SETTINGS_PATH);
            _size = _settings.GetSize(MapSize.Small);
            _placer = new DockPlacer(_settings, DOCK_RADIUS);
        }

        [Test]
        public void EverySpot_KeepsItsDistances()
        {
            MapStation[] stations = Stations(OPPOSITE_CORNERS);
            MapNode relay = new MapNode(MapNodeKind.CapturableZone, new Vector3(600f, 0f, 900f), PlayerId.None, 270f, 3);
            MapNode mine = new MapNode(MapNodeKind.MiningSite, new Vector3(-600f, 0f, -700f), PlayerId.None, 120f, 4);
            FieldVolume wall = new FieldVolume(new Vector3(0f, 0f, 700f), 120f);

            List<Vector3> spots = _placer.FindSpots(_size, stations, new[] { relay, mine }, CENTER_LANE, NO_HAZARDS, new[] { wall });

            Assert.That(spots, Is.Not.Empty);
            float laneEdge = _size.MinLaneWidth * 0.5f + DOCK_RADIUS;
            foreach (Vector3 spot in spots)
            {
                foreach (MapStation station in stations)
                    Assert.That(PlanarGeometry.Distance(spot, station.Position), Is.GreaterThanOrEqualTo(_size.DockStationDistance));
                Assert.That(PlanarGeometry.DistanceToPolyline(spot, CENTER_LANE[0].Points),
                    Is.InRange(laneEdge - TOLERANCE, laneEdge + DockPlacer.LANE_BAND_WIDTH + TOLERANCE));
                Assert.That(PlanarGeometry.Distance(spot, relay.Center), Is.GreaterThanOrEqualTo(relay.Radius + DOCK_RADIUS));
                Assert.That(PlanarGeometry.Distance(spot, mine.Center),
                    Is.GreaterThanOrEqualTo(mine.Radius + DOCK_RADIUS + DockPlacer.SITE_GAP));
                Assert.That(PlanarGeometry.Distance(spot, wall.Center), Is.GreaterThan(wall.Radius + DOCK_RADIUS));
            }
        }

        [Test]
        public void NoSpot_LiesBehindAReservedWall()
        {
            // The lane is straight, so the way from a spot to it is vertical.
            FieldVolume wall = new FieldVolume(new Vector3(0f, 0f, 380f), 120f);

            List<Vector3> spots = _placer.FindSpots(_size, Stations(OPPOSITE_CORNERS), Array.Empty<MapNode>(), CENTER_LANE,
                NO_HAZARDS, new[] { wall });

            Assert.That(spots.Where(spot => spot.z > 0f), Is.Not.Empty);
            foreach (Vector3 spot in spots.Where(spot => spot.z > 0f && Mathf.Abs(spot.x) < 1500f))
                Assert.That(Mathf.Abs(spot.x - wall.Center.x), Is.GreaterThanOrEqualTo(wall.Radius + DOCK_RADIUS - TOLERANCE));
        }

        [Test]
        public void TryPlace_AddsOneNeutralDockOfItsOwnPoint_AndLeadsToTheLane()
        {
            var nodes = new List<MapNode>
            {
                new MapNode(MapNodeKind.MiningSite, new Vector3(-1500f, 0f, -1500f), PlayerId.None, 120f, 7)
            };
            var approaches = new List<MapLane>();

            Assert.That(Place(_size, OPPOSITE_CORNERS, CENTER_LANE, 5, 1, nodes, approaches), Is.True);

            MapNode dock = nodes[1];
            Assert.That(nodes.Count, Is.EqualTo(2));
            Assert.That(dock.Kind, Is.EqualTo(MapNodeKind.DockSite));
            Assert.That(dock.Owner, Is.EqualTo(PlayerId.None));
            Assert.That(dock.HasPocket, Is.False);
            Assert.That(dock.PointId, Is.EqualTo(8));
            Assert.That(approaches.Count, Is.EqualTo(1));
            Assert.That(approaches[0].Points[0], Is.EqualTo(dock.Center));
            Assert.That(PlanarGeometry.DistanceToPolyline(approaches[0].Points[1], CENTER_LANE[0].Points), Is.LessThan(TOLERANCE));
        }

        [Test]
        public void TryPlace_PrefersSpotsEquallyFarFromBothTeams([NUnit.Framework.Range(0, 9)] int seed)
        {
            var nodes = new List<MapNode>();

            Assert.That(Place(_size, OPPOSITE_CORNERS, CENTER_LANE, seed, 1, nodes, new List<MapLane>()), Is.True);

            Assert.That(DistanceRatio(nodes[0].Center, OPPOSITE_CORNERS),
                Is.LessThanOrEqualTo(DockPlacer.FAIR_DISTANCE_RATIO));
        }

        [Test]
        public void TryPlace_WithoutAnEqualSpot_TakesAnyValidOne()
        {
            Vector3[] stations = { new Vector3(-1700f, 0f, -200f), new Vector3(1700f, 0f, 1700f) };
            MapLane[] lanes = { Lane(new Vector3(-1700f, 0f, -1700f), new Vector3(-1500f, 0f, -1700f)) };
            var nodes = new List<MapNode>();

            Assert.That(Place(_size, stations, lanes, 0, 1, nodes, new List<MapLane>()), Is.True);

            Assert.That(DistanceRatio(nodes[0].Center, stations), Is.GreaterThan(DockPlacer.FAIR_DISTANCE_RATIO));
        }

        [Test]
        public void TryPlace_InATwoSidedBattle_PutsOneDockJustOutsideEachBase([NUnit.Framework.Range(0, 4)] int seed)
        {
            MapSizeSettings size = _settings.GetSize(MapSize.Medium);
            Assume.That(size.DockCount, Is.GreaterThan(1));
            var nodes = new List<MapNode>();
            var approaches = new List<MapLane>();

            Assert.That(Place(size, FAR_CORNERS, LANE_BETWEEN_BASES, seed, MapSpec.NO_DOCK_LIMIT, nodes, approaches), Is.True);

            Assert.That(nodes.Count, Is.EqualTo(2));
            Assert.That(approaches.Count, Is.EqualTo(2));
            Assert.That(nodes[0].PointId, Is.Not.EqualTo(nodes[1].PointId));
            for (int i = 0; i < 2; i++)
            {
                float own = PlanarGeometry.Distance(nodes[i].Center, FAR_CORNERS[i]);
                float enemy = PlanarGeometry.Distance(nodes[i].Center, FAR_CORNERS[1 - i]);
                Assert.That(nodes[i].Kind, Is.EqualTo(MapNodeKind.DockSite));
                Assert.That(own, Is.InRange(size.DockStationDistance, size.DockStationDistance + size.DockSideBand));
                Assert.That(enemy, Is.GreaterThanOrEqualTo(own * DockPlacer.SIDE_DISTANCE_RATIO));
                Assert.That(approaches[i].Points[0], Is.EqualTo(nodes[i].Center));
            }
            // Neither side's dock is clearly nearer to its base than the other's.
            float first = PlanarGeometry.Distance(nodes[0].Center, FAR_CORNERS[0]);
            float second = PlanarGeometry.Distance(nodes[1].Center, FAR_CORNERS[1]);
            Assert.That(Mathf.Max(first, second), Is.LessThanOrEqualTo(Mathf.Min(first, second) * DockPlacer.FAIR_DISTANCE_RATIO));
        }

        [Test]
        public void TryPlace_WithALimitOfOne_PlacesOneSharedDock([NUnit.Framework.Range(0, 4)] int seed)
        {
            // A save from when every map had one dock rebuilds that dock, not the two side docks.
            MapSizeSettings size = _settings.GetSize(MapSize.Medium);
            Assume.That(size.DockCount, Is.GreaterThan(1));
            var nodes = new List<MapNode>();

            Assert.That(Place(size, FAR_CORNERS, LANE_BETWEEN_BASES, seed, 1, nodes, new List<MapLane>()), Is.True);

            Assert.That(nodes.Count, Is.EqualTo(1));
            Assert.That(DistanceRatio(nodes[0].Center, FAR_CORNERS), Is.LessThanOrEqualTo(DockPlacer.FAIR_DISTANCE_RATIO));
        }

        [Test]
        public void TryPlace_InAFreeForAll_PlacesOneSharedDock()
        {
            MapSizeSettings size = _settings.GetSize(MapSize.Medium);
            Assume.That(size.DockCount, Is.GreaterThan(1));
            Vector3[] stations = { FAR_CORNERS[0], FAR_CORNERS[1], new Vector3(2500f, 0f, 2500f) };
            var nodes = new List<MapNode>();

            Assert.That(Place(size, stations, LANE_BETWEEN_BASES, 0, MapSpec.NO_DOCK_LIMIT, nodes, new List<MapLane>()), Is.True);

            Assert.That(nodes.Count, Is.EqualTo(1));
        }

        [Test]
        public void TryPlace_WhenOnlyOneSideHasASpotNearItsBase_PlacesOneSharedDock()
        {
            // The only lane passes the first base; a dock there alone would favor that side.
            MapSizeSettings size = _settings.GetSize(MapSize.Medium);
            Assume.That(size.DockCount, Is.GreaterThan(1));
            MapLane[] lanes = { Lane(new Vector3(-2500f, 0f, 700f), new Vector3(-1200f, 0f, 700f)) };
            var nodes = new List<MapNode>();

            Assert.That(Place(size, FAR_CORNERS, lanes, 0, MapSpec.NO_DOCK_LIMIT, nodes, new List<MapLane>()), Is.True);

            Assert.That(nodes.Count, Is.EqualTo(1));
        }

        [Test]
        public void TryPlace_WithoutAnySpot_AddsNothing()
        {
            // A station every 1,500 units leaves no point far enough from all of them.
            Vector3[] stations = (from x in new[] { -1500f, 0f, 1500f }
                from z in new[] { -1500f, 0f, 1500f }
                select new Vector3(x, 0f, z)).ToArray();
            Assume.That(_size.DockStationDistance, Is.GreaterThan(new Vector2(750f, 750f).magnitude));
            var nodes = new List<MapNode>();
            var approaches = new List<MapLane>();

            Assert.That(Place(_size, stations, CENTER_LANE, 0, MapSpec.NO_DOCK_LIMIT, nodes, approaches), Is.False);

            Assert.That(nodes, Is.Empty);
            Assert.That(approaches, Is.Empty);
        }

        [Test]
        public void DockStationDistance_GrowsWithTheMap()
        {
            float small = _settings.GetSize(MapSize.Small).DockStationDistance;
            float medium = _settings.GetSize(MapSize.Medium).DockStationDistance;
            Assert.That(small, Is.GreaterThan(0f));
            Assert.That(medium, Is.GreaterThan(small));
            Assert.That(_settings.GetSize(MapSize.Large).DockStationDistance, Is.GreaterThan(medium));
        }

        [Test]
        public void Generate_WithoutRoomForTheDock_FailsNamingTheDock()
        {
            MapGenerationSettings settings = UnityEngine.Object.Instantiate(_settings);
            try
            {
                SerializedObject serialized = new SerializedObject(settings);
                SerializedProperty sizes = serialized.FindProperty("sizes.keyValue");
                for (int i = 0; i < sizes.arraySize; i++)
                    sizes.GetArrayElementAtIndex(i)
                        .FindPropertyRelative("value.<DockStationDistance>k__BackingField").floatValue = 100000f;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                Assert.That(() => Generate(settings, MapSpec.NO_DOCK_LIMIT),
                    Throws.InvalidOperationException.With.Message.Match("dock=[1-9]"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void Generate_TheDocksChangeNeitherStationsRelaysLanesNorHazards()
        {
            MapLayout without = Generate(_settings, 0);
            MapLayout with = Generate(_settings, MapSpec.NO_DOCK_LIMIT);

            int docks = with.Sites.Count(site => site.Kind == CaptureSiteKind.Dock);
            Assert.That(without.Sites.Any(site => site.Kind == CaptureSiteKind.Dock), Is.False);
            Assert.That(docks, Is.GreaterThan(0));
            Assert.That(with.Sites.Count, Is.EqualTo(without.Sites.Count + docks));
            Assert.That(with.Sites[with.Sites.Count - 1].Kind, Is.EqualTo(CaptureSiteKind.Dock));
            foreach (PlayerSlot player in TestPlayers.CreateDuel().Players)
                Assert.That(with.GetStationPosition(player.Id), Is.EqualTo(without.GetStationPosition(player.Id)));
            Assert.That(with.Zones.Select(zone => zone.Center), Is.EqualTo(without.Zones.Select(zone => zone.Center)));
            Assert.That(with.Lanes.SelectMany(lane => lane.Points), Is.EqualTo(without.Lanes.SelectMany(lane => lane.Points)));
            Assert.That(with.Hazards.Select(hazard => hazard.Bounds), Is.EqualTo(without.Hazards.Select(hazard => hazard.Bounds)));
        }

        private static MapLayout Generate(MapGenerationSettings settings, int dockLimit) =>
            new MapLayoutGenerator(settings, new MapFeatureRadii(270f, 120f, 540f, DOCK_RADIUS)).Generate(
                MapSize.Small, TestPlayers.CreateDuel().Players, new Random(7), 7, TestPlanets.HOTH, dockLimit);

        private bool Place(MapSizeSettings size, IReadOnlyList<Vector3> stations, IReadOnlyList<MapLane> lanes, int seed,
            int limit, List<MapNode> nodes, List<MapLane> approaches) => _placer.TryPlace(size, Stations(stations),
            Players(stations.Count), nodes, lanes, NO_HAZARDS, NO_WALLS, seed, limit, approaches);

        private static float DistanceRatio(Vector3 dock, IReadOnlyList<Vector3> stations)
        {
            float[] distances = stations.Select(station => PlanarGeometry.Distance(dock, station)).ToArray();
            return distances.Max() / distances.Min();
        }

        private static MapStation[] Stations(IReadOnlyList<Vector3> positions) => positions.Select((position, index) =>
            new MapStation(TestFactions.REPUBLIC, new PlayerId(index), position, 396f)).ToArray();

        private static PlayerSlot[] Players(int count) => Enumerable.Range(0, count).Select(index => new PlayerSlot(
            new PlayerId(index), new TeamId(index), TestFactions.REPUBLIC, PlayerController.Ai, EnemyAiDifficulty.Medium,
            index)).ToArray();

        private static MapLane Lane(Vector3 start, Vector3 end) => new MapLane(new[] { start, end });
    }
}
