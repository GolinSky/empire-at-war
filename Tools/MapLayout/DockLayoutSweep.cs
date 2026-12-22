using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using UnityEditor;
using UnityEngine;
using Random = System.Random;

/// <summary>
/// Checks the Merchant Space Dock without the test runner.
/// Sweep: <c>unity command script run --file Tools/MapLayout/DockLayoutSweep.cs --entry DockLayoutSweep.Sweep
/// --args '["Small"]' --timeout 590</c>. Fingerprints: <c>--entry DockLayoutSweep.Fingerprints --args '["out.txt"]'</c>
/// writes one hash per layout generated without a dock; compare the files of two code versions.
/// </summary>
public static class DockLayoutSweep
{
    private const string SITES = "Assets/Prefabs/View/CaptureSites/";
    private const string ZONES = "Assets/Prefabs/View/ReinforcementZones/";
    private static readonly int[] SEEDS = { 0, 7, 19 };
    // One planet per archetype.
    private static readonly PlanetType[] PLANETS =
    {
        PlanetType.Coruscant, PlanetType.Hoth, PlanetType.Mandalore, PlanetType.Endor, PlanetType.Kessel,
        PlanetType.Dagobah, PlanetType.Kamino
    };

    public static string Sweep(string sizeName)
    {
        MapSize mapSize = (MapSize)Enum.Parse(typeof(MapSize), sizeName);
        MapGenerationSettings settings = LoadSettings();
        MapFeatureRadii radii = CreateRadii();
        MapLayoutGenerator generator = new MapLayoutGenerator(settings, radii);
        StringBuilder report = new StringBuilder();
        report.AppendLine("archetype/players: layouts, failures | nearest station min-max | valid spots min-max | fair docks | lane min-max | open ground min");
        int layouts = 0, failures = 0;
        List<string> problems = new List<string>();
        foreach (PlanetType planet in PLANETS)
        for (int count = 2; count <= Math.Min(MapSizeSettings.MaxPlayers(mapSize), settings.Profiles.Get(planet).Archetype.MaximumPlayers); count++)
        {
            Range station = new Range(), spots = new Range(), laneRange = new Range(), open = new Range();
            int cases = 0, failed = 0, fair = 0;
            foreach (bool freeForAll in count == 2 ? new[] { false } : new[] { false, true })
            foreach (int seed in SEEDS)
            {
                string context = $"{planet}/{mapSize}/{count}/ffa={freeForAll}/seed={seed}";
                PlayerSlot[] players = CreatePlayers(count, freeForAll);
                cases++;
                MapLayout layout;
                try { layout = generator.Generate(mapSize, players, new Random(seed), seed, planet, true); }
                catch (InvalidOperationException exception)
                {
                    failed++;
                    problems.Add($"{context}: {exception.Message}");
                    continue;
                }
                MapLayout old = settings.Profiles.Get(planet).Archetype.Kind == MapArchetypeKind.TwinPass
                    ? generator.Generate(mapSize, players, new Random(seed), seed, planet, false) : layout;
                Case check = new Case(settings, radii, mapSize, planet, players, layout, old);
                problems.AddRange(check.FindProblems().Select(problem => $"{context}: {problem}"));
                station.Add(check.NearestStation);
                spots.Add(check.CountSpots());
                laneRange.Add(check.LaneDistance);
                open.Add(check.OpenGround);
                if (check.IsFair) fair++;
            }
            layouts += cases;
            failures += failed;
            report.AppendLine($"{settings.Profiles.Get(planet).Archetype.Kind}/{count}: {cases}, {failed} | {station} | {spots} | {fair} | {laneRange} | {open.Min:F0}");
        }
        report.AppendLine($"{mapSize}: {layouts} layouts, {failures} failed, {problems.Count} problems");
        foreach (string problem in problems) report.AppendLine("PROBLEM " + problem);
        return report.ToString();
    }

    public static string Fingerprints(string path)
    {
        MapLayoutGenerator generator = new MapLayoutGenerator(LoadSettings(), CreateRadii());
        StringBuilder text = new StringBuilder();
        foreach (PlanetType planet in PLANETS)
        foreach ((MapSize size, int count) in new[] { (MapSize.Small, 2), (MapSize.Small, 3), (MapSize.Small, 4), (MapSize.Medium, 4), (MapSize.Large, 4) })
        foreach (int seed in SEEDS)
            text.AppendLine($"{planet}/{size}/{count}/{seed}=" + Fingerprint(
                generator.Generate(size, CreatePlayers(count, false), new Random(seed), seed, planet, false), count));
        File.WriteAllText(path, text.ToString());
        return text.Length.ToString();
    }

    private static MapGenerationSettings LoadSettings() => AssetDatabase.LoadAssetAtPath<MapGenerationSettings>(
        "Assets/Settings/Data/Models/Map/MapGenerationSettings.asset");

    private static MapFeatureRadii CreateRadii()
    {
        CaptureSiteComponent mine = AssetDatabase.LoadAssetAtPath<CaptureSiteComponent>(SITES + "CaptureSite.prefab");
        float mineRadius = AssetDatabase.LoadAssetAtPath<CaptureSiteData>("Assets/Settings/Data/Models/CaptureSites/CaptureSiteData.asset")
            .GetSettings(CaptureSiteKind.Mining).Radius * Mathf.Max(mine.transform.lossyScale.x, mine.transform.lossyScale.z);
        return new MapFeatureRadii(AssetDatabase.LoadAssetAtPath<ReinforcementZoneComponent>(ZONES + "ReinforcementZone.prefab").Radius,
            mineRadius, AssetDatabase.LoadAssetAtPath<ReinforcementZoneComponent>(ZONES + "MainReinforcementZone.prefab").Radius,
            AssetDatabase.LoadAssetAtPath<CaptureSiteComponent>(SITES + "MerchantDockCaptureSite.prefab").HullRadius);
    }

    private static PlayerSlot[] CreatePlayers(int count, bool freeForAll) => Enumerable.Range(0, count).Select(i =>
        new PlayerSlot(new PlayerId(i), new TeamId(freeForAll ? i : i % 2), i % 2 == 0 ? FactionType.Republic : FactionType.Separatist,
            i == 0 ? PlayerController.Human : PlayerController.Ai, EnemyAiDifficulty.Medium, i)).ToArray();

    private static string Fingerprint(MapLayout layout, int players)
    {
        StringBuilder text = new StringBuilder();
        CultureInfo culture = CultureInfo.InvariantCulture;
        void Add(Vector3 value) => text.Append(value.ToString("R", culture)).Append(';');
        Add(layout.PlanetPosition);
        for (int i = 0; i < players; i++) Add(layout.GetStationPosition(new PlayerId(i)));
        foreach (ZoneSpot zone in layout.Zones) { Add(zone.Center); text.Append(zone.Owner).Append(zone.IsCapturable); }
        foreach (SiteSpot site in layout.Sites) { Add(site.Center); text.Append(site.Kind).Append(site.Owner).Append(site.PointId); }
        foreach (MapLane lane in layout.Lanes) foreach (Vector3 point in lane.Points) Add(point);
        foreach (HazardShape hazard in layout.Hazards) { Add(hazard.Bounds.center); Add(hazard.Bounds.size); }
        foreach (AsteroidField field in layout.Fields)
        {
            foreach (FieldVolume volume in field.Volumes) { Add(volume.Center); text.Append(volume.Radius.ToString("R", culture)); }
            foreach (AsteroidSpot rock in field.Rocks) { Add(rock.Position); Add(rock.Rotation); text.Append(rock.Scale.ToString("R", culture)).Append(rock.Size); }
        }
        foreach (AsteroidSpot rock in layout.DecorRocks) { Add(rock.Position); Add(rock.Rotation); }
        foreach (MapDecorationSpot decoration in layout.Decorations) { Add(decoration.Position); text.Append(decoration.Scale.ToString("R", culture)); }
        using (SHA256 hash = SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(text.ToString()))).Replace("-", "");
    }

    /// <summary>Measures one finished layout; the generator's own nodes are rebuilt from it to count the valid spots.</summary>
    private sealed class Case
    {
        private readonly MapGenerationSettings _settings;
        private readonly MapFeatureRadii _radii;
        private readonly MapSizeSettings _size;
        private readonly MapSize _mapSize;
        private readonly MapLayout _layout;
        private readonly MapLayout _old;
        private readonly MapStation[] _stations;
        private readonly SiteSpot _dock;

        public float NearestStation { get; }
        public float LaneDistance { get; }
        /// <summary>Smallest gap between a field volume and the line from dock to lane.</summary>
        public float OpenGround { get; }
        public bool IsFair { get; }

        public Case(MapGenerationSettings settings, MapFeatureRadii radii, MapSize mapSize, PlanetType planet,
            PlayerSlot[] players, MapLayout layout, MapLayout old)
        {
            _old = old;
            _settings = settings;
            _radii = radii;
            _mapSize = mapSize;
            _layout = layout;
            MapSizeSettings size = settings.GetSize(mapSize);
            PlanetMapProfileEntry profile = settings.Profiles.Get(planet);
            if (profile.Archetype.Kind != MapArchetypeKind.OpenField || players.Length > 4) size = size.ForArchetype(profile, players.Length);
            size.ConfigureStructuralFields(radii.MainZone, settings.ZoneClearance);
            _size = size;
            _stations = players.Select(player => new MapStation(player.Faction, player.Id, layout.GetStationPosition(player.Id),
                settings.GetStationRadius(player.Faction))).ToArray();
            _dock = layout.Sites[layout.Sites.Count - 1];
            float[] teams = players.GroupBy(player => player.Team).Select(team =>
                team.Min(player => PlanarGeometry.Distance(_dock.Center, layout.GetStationPosition(player.Id)))).ToArray();
            NearestStation = teams.Min();
            IsFair = teams.Max() <= teams.Min() * DockPlacer.FAIR_DISTANCE_RATIO;
            LaneDistance = layout.Lanes.Min(lane => PlanarGeometry.DistanceToPolyline(_dock.Center, lane.Points));
            MapLane nearest = layout.Lanes.OrderBy(lane => PlanarGeometry.DistanceToPolyline(_dock.Center, lane.Points)).First();
            Vector3[] approach = { _dock.Center, PlanarGeometry.GetClosestPoint(_dock.Center, nearest.Points) };
            OpenGround = layout.Fields.SelectMany(field => field.Volumes).Where(volume => volume.Radius > 0f)
                .Select(volume => PlanarGeometry.DistanceToPolyline(volume.Center, approach) - volume.Radius).DefaultIfEmpty(9999f).Min();
        }

        public IEnumerable<string> FindProblems()
        {
            float radius = _radii.Dock, corridor = _size.MinLaneWidth * 0.5f;
            if (_layout.Sites.Count(site => site.Kind == CaptureSiteKind.Dock) != 1 || _dock.Kind != CaptureSiteKind.Dock)
                yield return "expected one dock, last in the site list";
            if (NearestStation < _size.DockStationDistance) yield return $"station at {NearestStation:F0}";
            if (LaneDistance < corridor + radius - 0.1f || LaneDistance > corridor + radius + DockPlacer.LANE_BAND_WIDTH + 0.1f)
                yield return $"lane at {LaneDistance:F0}";
            foreach (ZoneSpot zone in _layout.Zones)
                if (PlanarGeometry.Distance(zone.Center, _dock.Center) < (zone.IsMain ? _radii.MainZone : _radii.Zone) + radius)
                    yield return "inside a relay circle";
            foreach (HazardShape hazard in _layout.Hazards)
                if (hazard.SignedDistance(_dock.Center) <= radius) yield return "inside a hazard";
            if (_layout.PlanetObstacleRadius > 0f && PlanarGeometry.Distance(_dock.Center, _layout.PlanetPosition) <
                _layout.PlanetObstacleRadius + radius + corridor)
                yield return "too close to the planet";
            foreach (SiteSpot site in _layout.Sites.Take(_layout.Sites.Count - 1))
            {
                float footprint = site.Kind == CaptureSiteKind.Mining ? _radii.MiningSite : _settings.SatelliteFootprintRadius;
                if (PlanarGeometry.Distance(site.Center, _dock.Center) < footprint + radius) yield return "overlaps a site";
            }
            if (OpenGround < 100f) yield return $"asteroids {OpenGround:F0} from the line to the lane";
            foreach (FieldVolume wall in _size.StructuralFields)
                if (IsCovered(_old, wall.Center) && !IsCovered(_layout, wall.Center))
                    yield return "the way to the dock opened a structural wall";
        }

        private static bool IsCovered(MapLayout layout, Vector3 point) => layout.Fields.SelectMany(field => field.Volumes)
            .Any(volume => PlanarGeometry.Distance(volume.Center, point) < volume.Radius);

        public int CountSpots()
        {
            List<MapNode> nodes = new List<MapNode>();
            foreach (ZoneSpot zone in _layout.Zones)
                nodes.Add(new MapNode(zone.IsCapturable ? MapNodeKind.CapturableZone : MapNodeKind.DefaultZone, zone.Center, zone.Owner,
                    zone.IsMain ? _radii.MainZone : _radii.Zone,
                    // A relay shares its point with the mines inside it; the shortcut walls ignore the main relay's own sites.
                    _layout.Sites.Where(site => site.Kind == CaptureSiteKind.Mining && zone.IsCapturable)
                        .OrderBy(site => PlanarGeometry.Distance(site.Center, zone.Center)).Select(site => site.PointId).DefaultIfEmpty(-1).First())
                    { IsMain = zone.IsMain });
            Vector3 center = PlanarGeometry.GetCenter(_size.Bounds);
            for (int i = 0; i < nodes.Count; i++)
            {
                int mirror = nodes.FindIndex(node => node.Kind == nodes[i].Kind && PlanarGeometry.Distance(node.Center, PlanarGeometry.Reflect(nodes[i].Center, center)) < 1f);
                nodes[i].Mirror = mirror < 0 ? i : mirror;
            }
            // Free pads come after the dock, so they never limited it.
            foreach (SiteSpot site in _layout.Sites.Take(_layout.Sites.Count - 1 - _size.FreeSatelliteCount))
                nodes.Add(new MapNode(site.Kind == CaptureSiteKind.Mining ? MapNodeKind.MiningSite : MapNodeKind.SatelliteSite, site.Center, site.Owner,
                    site.Kind == CaptureSiteKind.Mining ? _radii.MiningSite : _settings.SatelliteFootprintRadius, site.PointId) { Mirror = nodes.Count });
            List<FieldVolume> reserved = new List<FieldVolume>();
            if (!_size.IsArchetypeLayout)
            {
                MainLineBlocker blocker = new MainLineBlocker(_settings);
                if (!blocker.TryReserve(_size, _stations, nodes, _layout.Lanes.ToList(), Array.Empty<HazardShape>(), out reserved) && _mapSize == MapSize.Small)
                    blocker.TryReserve(_size, _stations, nodes, _layout.Lanes.ToList(), Array.Empty<HazardShape>(), out reserved, true);
            }
            List<Vector3> spots = new DockPlacer(_settings, _radii.Dock).FindSpots(_size, _stations, nodes, _layout.Lanes, _layout.Hazards, reserved);
            if (!spots.Any(spot => PlanarGeometry.Distance(spot, _dock.Center) < 0.1f))
                throw new InvalidOperationException("The rebuilt nodes do not reproduce the generated dock.");
            return spots.Count;
        }
    }

    private struct Range
    {
        private bool _hasValue;
        public float Min { get; private set; }
        public float Max { get; private set; }

        public void Add(float value)
        {
            Min = _hasValue ? Mathf.Min(Min, value) : value;
            Max = _hasValue ? Mathf.Max(Max, value) : value;
            _hasValue = true;
        }

        public override string ToString() => $"{Min:F0}-{Max:F0}";
    }
}
