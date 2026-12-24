using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using UnityEditor;
using UnityEngine;
using Random = System.Random;

/// <summary>
/// Checks the Merchant Space Docks without the test runner.
/// Sweep: <c>unity command script run --file Tools/MapLayout/DockLayoutSweep.cs --entry DockLayoutSweep.Sweep
/// --args '["Small","2","4"]' --timeout 590</c> (size, fewest and most players). Trial:
/// <c>--entry DockLayoutSweep.Trial --args '["Large","2","600","2","3"]'</c> runs the same sweep with another dock
/// count and side band, on a copy of the settings. Large takes over 590 s for all rosters: sweep two or three player
/// counts per run. Every run also writes its report to <c>Logs/DockLayoutSweep/</c>.
/// Fingerprints: <c>--entry DockLayoutSweep.Fingerprints --args '["out.txt","0"]'</c> writes one hash per layout
/// generated with that dock limit (0 = no dock, 1 = the single dock of older saves); compare the files of two code
/// versions.
/// </summary>
public static class DockLayoutSweep
{
    private const string SITES = "Assets/Prefabs/View/CaptureSites/";
    private const string ZONES = "Assets/Prefabs/View/ReinforcementZones/";
    private const string REPORTS = "Logs/DockLayoutSweep";
    private static readonly int[] SEEDS = { 0, 7, 19 };
    // One planet per archetype.
    private static readonly PlanetType[] PLANETS =
    {
        PlanetType.Coruscant, PlanetType.Hoth, PlanetType.Mandalore, PlanetType.Endor, PlanetType.Kessel,
        PlanetType.Dagobah, PlanetType.Kamino
    };

    public static string Sweep(string sizeName, string fromPlayers, string toPlayers) =>
        Run((MapSize)Enum.Parse(typeof(MapSize), sizeName), LoadSettings(), int.Parse(fromPlayers), int.Parse(toPlayers), "sweep");

    public static string Trial(string sizeName, string count, string band, string fromPlayers, string toPlayers)
    {
        MapGenerationSettings settings = UnityEngine.Object.Instantiate(LoadSettings());
        try
        {
            SerializedObject serialized = new SerializedObject(settings);
            SerializedProperty sizes = serialized.FindProperty("sizes.keyValue");
            for (int i = 0; i < sizes.arraySize; i++)
            {
                SerializedProperty size = sizes.GetArrayElementAtIndex(i);
                size.FindPropertyRelative("value.<DockCount>k__BackingField").intValue = int.Parse(count, CultureInfo.InvariantCulture);
                size.FindPropertyRelative("value.<DockSideBand>k__BackingField").floatValue = float.Parse(band, CultureInfo.InvariantCulture);
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return Run((MapSize)Enum.Parse(typeof(MapSize), sizeName), settings, int.Parse(fromPlayers), int.Parse(toPlayers),
                $"trial-{count}-{band}");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(settings);
        }
    }

    private static string Run(MapSize mapSize, MapGenerationSettings settings, int fromPlayers, int toPlayers, string name)
    {
        MapFeatureRadii radii = CreateRadii();
        MapLayoutGenerator generator = new MapLayoutGenerator(settings, radii);
        StringBuilder report = new StringBuilder();
        report.AppendLine("archetype/players: layouts, failures | docks placed (count x layouts) | layouts whose stations differ from the one-dock map | nearest station min-max | valid spots min-max | shared docks equally far/shared docks | lane min-max | open ground min | dock gap min | side dock: nearest enemy station min");
        int layouts = 0, failures = 0;
        List<string> problems = new List<string>();
        SortedDictionary<int, int> totalPlaced = new SortedDictionary<int, int>();
        foreach (PlanetType planet in PLANETS)
        for (int count = Math.Max(2, fromPlayers); count <= Math.Min(toPlayers, Math.Min(MapSizeSettings.MaxPlayers(mapSize), settings.Profiles.Get(planet).Archetype.MaximumPlayers)); count++)
        {
            Range station = new Range(), spots = new Range(), laneRange = new Range(), open = new Range(), gap = new Range(), enemy = new Range();
            SortedDictionary<int, int> placed = new SortedDictionary<int, int>();
            int cases = 0, failed = 0, fair = 0, docks = 0, moved = 0;
            foreach (bool freeForAll in count == 2 ? new[] { false } : new[] { false, true })
            foreach (int seed in SEEDS)
            {
                string context = $"{planet}/{mapSize}/{count}/ffa={freeForAll}/seed={seed}";
                PlayerSlot[] players = CreatePlayers(count, freeForAll);
                cases++;
                MapLayout layout;
                try { layout = generator.Generate(mapSize, players, new Random(seed), seed, planet, MapSpec.NO_DOCK_LIMIT); }
                catch (InvalidOperationException exception)
                {
                    failed++;
                    problems.Add($"{context}: {exception.Message}");
                    continue;
                }
                MapLayout old = settings.Profiles.Get(planet).Archetype.Kind == MapArchetypeKind.TwinPass
                    ? generator.Generate(mapSize, players, new Random(seed), seed, planet, 0) : layout;
                // A further dock that left no room for the free pads sent the generator to another attempt.
                MapLayout single = generator.Generate(mapSize, players, new Random(seed), seed, planet, 1);
                if (players.Any(player => layout.GetStationPosition(player.Id) != single.GetStationPosition(player.Id))) moved++;
                Case check = new Case(settings, radii, mapSize, planet, players, layout, old);
                problems.AddRange(check.FindProblems().Select(problem => $"{context}: {problem}"));
                spots.Add(check.CountSpots());
                placed[check.Docks.Count] = placed.TryGetValue(check.Docks.Count, out int same) ? same + 1 : 1;
                totalPlaced[check.Docks.Count] = totalPlaced.TryGetValue(check.Docks.Count, out int total) ? total + 1 : 1;
                if (check.Docks.Count > 1) gap.Add(check.SmallestDockGap);
                foreach (DockCheck dock in check.Docks)
                {
                    station.Add(dock.NearestStation);
                    laneRange.Add(dock.LaneDistance);
                    open.Add(dock.OpenGround);
                    if (check.Docks.Count > 1)
                    {
                        enemy.Add(dock.NearestOtherSide);
                        continue;
                    }
                    docks++;
                    if (dock.IsFair) fair++;
                }
            }
            layouts += cases;
            failures += failed;
            report.AppendLine($"{settings.Profiles.Get(planet).Archetype.Kind}/{count}: {cases}, {failed} | {Format(placed)} | {moved} | {station} | {spots} | {fair}/{docks} | {laneRange} | {open.Min:F0} | {gap.Min:F0} | {enemy.Min:F0}");
        }
        report.AppendLine($"{mapSize}: {layouts} layouts, {failures} failed, {problems.Count} problems, docks placed {Format(totalPlaced)}");
        foreach (string problem in problems) report.AppendLine("PROBLEM " + problem);
        // The command line gives up after its timeout while the Editor works on; the file keeps the report.
        Directory.CreateDirectory(REPORTS);
        File.WriteAllText($"{REPORTS}/{name}-{mapSize}-{fromPlayers}-{toPlayers}.txt", report.ToString());
        return report.ToString();
    }

    public static string Fingerprints(string path, string dockLimit)
    {
        MapLayoutGenerator generator = new MapLayoutGenerator(LoadSettings(), CreateRadii());
        int limit = int.Parse(dockLimit, CultureInfo.InvariantCulture);
        StringBuilder text = new StringBuilder();
        foreach (PlanetType planet in PLANETS)
        foreach ((MapSize size, int count) in new[] { (MapSize.Small, 2), (MapSize.Small, 3), (MapSize.Small, 4), (MapSize.Medium, 4), (MapSize.Large, 4) })
        foreach (int seed in SEEDS)
            text.AppendLine($"{planet}/{size}/{count}/{seed}=" + Fingerprint(
                generator.Generate(size, CreatePlayers(count, false), new Random(seed), seed, planet, limit), count));
        File.WriteAllText(path, text.ToString());
        return text.Length.ToString();
    }

    private static string Format(SortedDictionary<int, int> placed) =>
        string.Join(" ", placed.Select(pair => $"{pair.Key}x{pair.Value}"));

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
        new PlayerSlot(new PlayerId(i), new TeamId(freeForAll ? i : i % 2), i % 2 == 0 ? KnownFactions.REPUBLIC : KnownFactions.SEPARATIST,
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

    private sealed class DockCheck
    {
        public SiteSpot Site;
        /// <summary>Team of the nearest station.</summary>
        public TeamId Side;
        /// <summary>Nearest station of any other team.</summary>
        public float NearestOtherSide;
        public float NearestStation;
        public float LaneDistance;
        /// <summary>Smallest gap between a field volume and the line from dock to lane.</summary>
        public float OpenGround;
        public bool IsFair;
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

        public List<DockCheck> Docks { get; } = new List<DockCheck>();
        public float SmallestDockGap { get; } = float.MaxValue;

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
            foreach (SiteSpot site in layout.Sites.Where(site => site.Kind == CaptureSiteKind.Dock))
            {
                var sides = players.GroupBy(player => player.Team).Select(team => (Team: team.Key, Distance:
                    team.Min(player => PlanarGeometry.Distance(site.Center, layout.GetStationPosition(player.Id)))))
                    .OrderBy(side => side.Distance).ToArray();
                float[] teams = sides.Select(side => side.Distance).ToArray();
                MapLane nearest = layout.Lanes.OrderBy(lane => PlanarGeometry.DistanceToPolyline(site.Center, lane.Points)).First();
                Vector3[] approach = { site.Center, PlanarGeometry.GetClosestPoint(site.Center, nearest.Points) };
                foreach (DockCheck other in Docks)
                    SmallestDockGap = Mathf.Min(SmallestDockGap, PlanarGeometry.Distance(site.Center, other.Site.Center));
                Docks.Add(new DockCheck
                {
                    Site = site,
                    Side = sides[0].Team,
                    NearestOtherSide = teams[1],
                    NearestStation = teams.Min(),
                    IsFair = teams.Max() <= teams.Min() * DockPlacer.FAIR_DISTANCE_RATIO,
                    LaneDistance = layout.Lanes.Min(lane => PlanarGeometry.DistanceToPolyline(site.Center, lane.Points)),
                    OpenGround = layout.Fields.SelectMany(field => field.Volumes).Where(volume => volume.Radius > 0f)
                        .Select(volume => PlanarGeometry.DistanceToPolyline(volume.Center, approach) - volume.Radius).DefaultIfEmpty(9999f).Min()
                });
            }
        }

        public IEnumerable<string> FindProblems()
        {
            float radius = _radii.Dock, corridor = _size.MinLaneWidth * 0.5f;
            int others = _layout.Sites.Count - Docks.Count;
            if (Docks.Count < 1 || Docks.Count > _size.DockCount ||
                _layout.Sites.Skip(others).Any(site => site.Kind != CaptureSiteKind.Dock))
                yield return $"expected 1 to {_size.DockCount} docks, last in the site list; got {Docks.Count}";
            if (Docks.Count == 2)
            {
                if (Docks[0].Side == Docks[1].Side) yield return "both docks are near the same side";
                float nearer = Mathf.Min(Docks[0].NearestStation, Docks[1].NearestStation);
                float farther = Mathf.Max(Docks[0].NearestStation, Docks[1].NearestStation);
                if (farther > nearer * DockPlacer.FAIR_DISTANCE_RATIO) yield return $"side docks {nearer:F0} and {farther:F0} from their bases";
            }
            for (int i = 0; i < Docks.Count; i++)
            {
                DockCheck dock = Docks[i];
                Vector3 center = dock.Site.Center;
                if (Docks.Count == 2 && dock.NearestStation > _size.DockStationDistance + _size.DockSideBand + 0.1f)
                    yield return $"side dock {dock.NearestStation:F0} from its base";
                if (Docks.Count == 2 && dock.NearestOtherSide < dock.NearestStation * DockPlacer.SIDE_DISTANCE_RATIO)
                    yield return $"side dock {dock.NearestStation:F0} from its base, {dock.NearestOtherSide:F0} from the enemy";
                if (dock.NearestStation < _size.DockStationDistance) yield return $"station at {dock.NearestStation:F0}";
                if (dock.LaneDistance < corridor + radius - 0.1f || dock.LaneDistance > corridor + radius + DockPlacer.LANE_BAND_WIDTH + 0.1f)
                    yield return $"lane at {dock.LaneDistance:F0}";
                foreach (ZoneSpot zone in _layout.Zones)
                    if (PlanarGeometry.Distance(zone.Center, center) < (zone.IsMain ? _radii.MainZone : _radii.Zone) + radius)
                        yield return "inside a relay circle";
                foreach (HazardShape hazard in _layout.Hazards)
                    if (hazard.SignedDistance(center) <= radius) yield return "inside a hazard";
                if (_layout.PlanetObstacleRadius > 0f && PlanarGeometry.Distance(center, _layout.PlanetPosition) <
                    _layout.PlanetObstacleRadius + radius + corridor)
                    yield return "too close to the planet";
                foreach (SiteSpot site in _layout.Sites.Take(others))
                {
                    float footprint = site.Kind == CaptureSiteKind.Mining ? _radii.MiningSite : _settings.SatelliteFootprintRadius;
                    if (PlanarGeometry.Distance(site.Center, center) < footprint + radius) yield return "overlaps a site";
                }
                if (dock.OpenGround < 100f) yield return $"asteroids {dock.OpenGround:F0} from the line to the lane";
            }
            foreach (FieldVolume wall in _size.StructuralFields)
                if (IsCovered(_old, wall.Center) && !IsCovered(_layout, wall.Center))
                    yield return "the way to a dock opened a structural wall";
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
            // Free pads come after the docks, so they never limited them.
            foreach (SiteSpot site in _layout.Sites.Take(_layout.Sites.Count - Docks.Count - _size.FreeSatelliteCount))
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
            foreach (DockCheck dock in Docks)
                if (!spots.Any(spot => PlanarGeometry.Distance(spot, dock.Site.Center) < 0.1f))
                    throw new InvalidOperationException("The rebuilt nodes do not reproduce a generated dock.");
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
