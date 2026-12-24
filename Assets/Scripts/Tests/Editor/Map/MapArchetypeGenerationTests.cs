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
    [TestFixture(false, Category = "MapGeneration", Explicit = true)]
    [TestFixture(true, Category = "MapExhaustive", Explicit = true)]
    public sealed class MapArchetypeGenerationTests
    {
        private readonly bool _exhaustive;
        private MapGenerationSettings _settings;
        private MapLayoutGenerator _generator;
        private float _dockRadius;

        public MapArchetypeGenerationTests(bool exhaustive) => _exhaustive = exhaustive;

        [SetUp]
        public void SetUp()
        {
            _settings = AssetDatabase.LoadAssetAtPath<MapGenerationSettings>(
                "Assets/Settings/Data/Models/Map/MapGenerationSettings.asset");
            CaptureSiteData sites = AssetDatabase.LoadAssetAtPath<CaptureSiteData>(
                "Assets/Settings/Data/Models/CaptureSites/CaptureSiteData.asset");
            CaptureSiteComponent mine = AssetDatabase.LoadAssetAtPath<CaptureSiteComponent>(
                "Assets/Prefabs/View/CaptureSites/CaptureSite.prefab");
            float radius = sites.GetSettings(CaptureSiteKind.Mining).Radius *
                Mathf.Max(Mathf.Abs(mine.transform.lossyScale.x), Mathf.Abs(mine.transform.lossyScale.z));
            _dockRadius = AssetDatabase.LoadAssetAtPath<CaptureSiteComponent>(
                "Assets/Prefabs/View/CaptureSites/MerchantDockCaptureSite.prefab").HullRadius;
            _generator = new MapLayoutGenerator(_settings, new MapFeatureRadii(
                AssetDatabase.LoadAssetAtPath<ReinforcementZoneComponent>(
                    "Assets/Prefabs/View/ReinforcementZones/ReinforcementZone.prefab").Radius, radius,
                AssetDatabase.LoadAssetAtPath<ReinforcementZoneComponent>(
                    "Assets/Prefabs/View/ReinforcementZones/MainReinforcementZone.prefab").Radius,
                _dockRadius));
        }

        public static IEnumerable<TestCaseData> Cases()
        {
            PlanetType[] planets = { PlanetType.Coruscant, PlanetType.Hoth, PlanetType.Mandalore,
                PlanetType.Endor, PlanetType.Kessel, PlanetType.Dagobah, PlanetType.Kamino };
            foreach (PlanetType planet in planets)
            foreach (MapSize size in Enum.GetValues(typeof(MapSize)))
            for (int count = 2; count <= MapSizeSettings.MaxPlayers(size); count++)
                yield return new TestCaseData(planet, size, count);
        }

        [TestCaseSource(nameof(Cases))]
        public void Archetypes_SupportEveryAllowedRoster(PlanetType planet, MapSize mapSize, int count)
        {
            int[] seeds = _exhaustive ? Enumerable.Range(0, 20).ToArray() : new[] { 0, 7, 19 };
            foreach (int seed in seeds)
            {
                PlayerSlot[] players = CreatePlayers(count, seed % 2 == 1);
                MapLayout layout = _generator.Generate(mapSize, players, new Random(seed), seed, planet, MapSpec.NO_DOCK_LIMIT);
                string context = $"{planet}/{mapSize}/{count}/seed={seed}";
                Assert.That(layout.Zones.Count(zone => zone.IsMain), Is.EqualTo(1), context);
                foreach (PlayerSlot player in players)
                {
                    Vector3 station = layout.GetStationPosition(player.Id);
                    AssertInside(layout, station, context);
                    foreach (PlayerSlot other in players)
                        if (other.Id != player.Id)
                            Assert.That(PlanarGeometry.Distance(station, layout.GetStationPosition(other.Id)),
                                Is.GreaterThan(_settings.GetStationRadius(player.Faction) +
                                    _settings.GetStationRadius(other.Faction)), context);
                }
                for (int home = 0; home < count; home++)
                    Assert.That(layout.Sites.Count(site => site.PointId == home),
                        Is.EqualTo(1 + _settings.HomeSatelliteCount), context + " home mine and satellites");
                foreach (ZoneSpot zone in layout.Zones)
                {
                    AssertInside(layout, zone.Center, context);
                    AssertEndpoint(layout, zone.Center, context);
                }
                MapSizeSettings size = _settings.GetSize(mapSize);
                PlanetMapProfileEntry profile = _settings.Profiles.Get(planet);
                if (profile.Archetype.Kind != MapArchetypeKind.OpenField || count > 4)
                    size = size.ForArchetype(profile, count);
                Vector3 main = layout.Zones.Single(zone => zone.IsMain).Center;
                ZoneSpot[] outer = layout.Zones.Where(zone => zone.IsCapturable && !zone.IsMain).ToArray();
                Assert.That(outer.Length, Is.EqualTo(2 * size.AdditionalZonePairCount), context + " outer relays");
                foreach (ZoneSpot zone in outer)
                {
                    Assert.That(PlanarGeometry.Distance(zone.Center, main) + 0.01f,
                        Is.GreaterThanOrEqualTo(size.AdditionalZoneMainDistance), context + " outer to main");
                    foreach (ZoneSpot other in outer)
                        if (!other.Center.Equals(zone.Center))
                            Assert.That(PlanarGeometry.Distance(zone.Center, other.Center) + 0.01f,
                                Is.GreaterThanOrEqualTo(size.AdditionalZoneSpacing), context + " outer spacing");
                }
                foreach (SiteSpot site in layout.Sites)
                {
                    AssertInside(layout, site.Center, context);
                    if (site.Kind == CaptureSiteKind.Dock)
                        AssertDock(layout, site, size, players, context);
                    else if (IsFreePad(layout, site))
                        AssertFreePad(layout, site, size, players, context);
                    else
                        AssertEndpoint(layout, site.Center, context);
                }
                Assert.That(layout.Sites.Count(site => IsFreePad(layout, site)), Is.EqualTo(size.FreeSatelliteCount),
                    context + " free pads");
                int docks = layout.Sites.Count(site => site.Kind == CaptureSiteKind.Dock);
                Assert.That(docks, Is.InRange(1, size.DockCount), context + " docks");
                Assert.That(layout.Sites.Skip(layout.Sites.Count - docks).All(site => site.Kind == CaptureSiteKind.Dock),
                    Is.True, context + " the docks come last, so older site indices keep their meaning");
                float clearance = (Mathf.Min(size.MinLaneWidth, size.PocketEntranceWidth) - size.FieldCellSize) * 0.5f;
                float minimumClearance = float.PositiveInfinity;
                foreach (AsteroidField field in layout.Fields)
                foreach (FieldVolume volume in field.Volumes)
                foreach (MapLane lane in layout.Lanes)
                    minimumClearance = Mathf.Min(minimumClearance,
                        PlanarGeometry.DistanceToPolyline(volume.Center, lane.Points) - volume.Radius);
                Assert.That(minimumClearance, Is.GreaterThanOrEqualTo(clearance - 0.1f), context + " blocked lane");
            }
        }

        [Test]
        public void TwinPass_SeparatesBoundarySlotsWhenContiguousTeamsCannotFitRelays()
        {
            PlayerSlot[] players = CreatePlayers(4, false);
            MapLayout layout = _generator.Generate(MapSize.Small, players, new Random(0), 0, PlanetType.Mandalore, MapSpec.NO_DOCK_LIMIT);
            MapSizeSettings size = _settings.GetSize(MapSize.Small).ForArchetype(
                _settings.Profiles.Get(PlanetType.Mandalore), players.Length);
            Quaternion inverse = Quaternion.Euler(0f, -size.SkeletonAngle, 0f);
            Vector3 center = PlanarGeometry.GetCenter(size.Bounds);
            // The failing grouped order is 0,2 | 1,3. The nearest boundary exchange is 0,1 | 2,3.
            Assert.That((inverse * (layout.GetStationPosition(players[0].Id) - center)).x, Is.LessThan(0f));
            Assert.That((inverse * (layout.GetStationPosition(players[1].Id) - center)).x, Is.LessThan(0f));
            Assert.That((inverse * (layout.GetStationPosition(players[2].Id) - center)).x, Is.GreaterThan(0f));
            Assert.That((inverse * (layout.GetStationPosition(players[3].Id) - center)).x, Is.GreaterThan(0f));
            foreach (SiteSpot site in layout.Sites)
            {
                if (site.PointId < 0 || site.PointId >= players.Length) continue;
                PlayerSlot owner = players[site.PointId];
                foreach (PlayerSlot enemy in players)
                    if (enemy.Team != owner.Team)
                        Assert.That(PlanarGeometry.Distance(site.Center, layout.GetStationPosition(enemy.Id)),
                            Is.GreaterThanOrEqualTo(size.AdditionalZoneStationDistance));
            }
            foreach (ZoneSpot zone in layout.Zones)
            {
                if (zone.IsCapturable) continue;
                PlayerSlot owner = players.Single(player => player.Id == zone.Owner);
                foreach (PlayerSlot enemy in players)
                    if (enemy.Team != owner.Team)
                        Assert.That(PlanarGeometry.Distance(zone.Center, layout.GetStationPosition(enemy.Id)),
                            Is.GreaterThanOrEqualTo(size.AdditionalZoneStationDistance));
            }
        }

        [Test]
        public void LargeRosters_KeepBaseOuterRelayCount()
        {
            foreach (PlanetType planet in (PlanetType[])Enum.GetValues(typeof(PlanetType)))
            foreach (MapSize mapSize in Enum.GetValues(typeof(MapSize)))
            {
                PlanetMapProfileEntry profile = _settings.Profiles.Get(planet);
                int expected = _settings.GetSize(mapSize).AdditionalZonePairCount +
                    profile.Archetype.AdditionalRelayPairs + profile.AdditionalRelayPairs;
                for (int count = 2; count <= MapSizeSettings.MaxPlayers(mapSize); count++)
                    Assert.That(_settings.GetSize(mapSize).ForArchetype(profile, count).AdditionalZonePairCount,
                        Is.EqualTo(expected), $"{planet}/{mapSize}/{count}");
            }
        }

        [Test]
        public void Profiles_CoverEveryPlanetExactlyOnce()
        {
            PlanetType[] planets = (PlanetType[])Enum.GetValues(typeof(PlanetType));
            Assert.That(_settings.Profiles.Entries.Count, Is.EqualTo(planets.Length));
            foreach (PlanetType planet in planets)
            {
                Assert.That(_settings.Profiles.Get(planet).Archetype, Is.Not.Null, planet.ToString());
                Assert.That(_settings.Profiles.Get(planet).Preview, Is.Not.Null, planet + " gallery preview");
            }
            Assert.That(_settings.Profiles.Entries.Select(entry => entry.Archetype.Kind).Distinct().Count(), Is.EqualTo(7));
        }

        [TestCase(PlanetType.Hoth, MapSize.Small, 4, 3)]
        [TestCase(PlanetType.Kessel, MapSize.Medium, 6, 4)]
        [TestCase(PlanetType.Endor, MapSize.Large, 8, 5)]
        [TestCase(PlanetType.Kamino, MapSize.Medium, 6, 2)]
        public void UnevenAndMultipleTeams_Generate(PlanetType planet, MapSize size, int count, int firstTeamSize)
        {
            PlayerSlot[] players = new PlayerSlot[count];
            for (int i = 0; i < count; i++)
            {
                int team = i < firstTeamSize ? 0 : firstTeamSize == 2 ? 1 + (i - firstTeamSize) / 2 : 1;
                players[i] = new PlayerSlot(new PlayerId(i), new TeamId(team),
                    i % 2 == 0 ? TestFactions.REPUBLIC : TestFactions.SEPARATIST,
                    i == 0 ? PlayerController.Human : PlayerController.Ai, EnemyAiDifficulty.Medium, i);
            }
            MapLayout layout = _generator.Generate(size, players, new Random(19), 19, planet, MapSpec.NO_DOCK_LIMIT);
            foreach (PlayerSlot player in players)
                AssertInside(layout, layout.GetStationPosition(player.Id), planet.ToString());
            Assert.That(layout.Zones.Count(zone => !zone.IsCapturable), Is.EqualTo(count));
        }

        [Test]
        public void MissingProfile_FailsExplicitly()
        {
            PlanetMapProfile empty = ScriptableObject.CreateInstance<PlanetMapProfile>();
            try { Assert.Throws<InvalidOperationException>(() => empty.Get(PlanetType.Coruscant)); }
            finally { UnityEngine.Object.DestroyImmediate(empty); }
        }

        private static PlayerSlot[] CreatePlayers(int count, bool freeForAll)
        {
            PlayerSlot[] players = new PlayerSlot[count];
            for (int i = 0; i < count; i++)
                players[i] = new PlayerSlot(new PlayerId(i), new TeamId(freeForAll ? i : i % 2),
                    i % 2 == 0 ? TestFactions.REPUBLIC : TestFactions.SEPARATIST,
                    i == 0 ? PlayerController.Human : PlayerController.Ai, EnemyAiDifficulty.Medium, i);
            return players;
        }

        private static void AssertInside(MapLayout layout, Vector3 point, string context)
        {
            Assert.That(point.x, Is.InRange(layout.SizeRange.Min.x, layout.SizeRange.Max.x), context);
            Assert.That(point.z, Is.InRange(layout.SizeRange.Min.y, layout.SizeRange.Max.y), context);
        }

        // Every relay and home point owns a mine; a satellite point without one is a free lane pad.
        private static bool IsFreePad(MapLayout layout, SiteSpot site) =>
            site.Kind == CaptureSiteKind.Satellite &&
            !layout.Sites.Any(other => other.PointId == site.PointId && other.Kind == CaptureSiteKind.Mining);

        private void AssertFreePad(MapLayout layout, SiteSpot site, MapSizeSettings size,
            IReadOnlyList<PlayerSlot> players, string context)
        {
            Assert.That(site.Owner, Is.EqualTo(PlayerId.None), context + " free pad owner");
            Assert.That(layout.Sites.Count(other => other.PointId == site.PointId), Is.EqualTo(1),
                context + " free pad point id");
            float corridor = size.MinLaneWidth * 0.5f - _settings.SatelliteFootprintRadius - _settings.ZoneClearance;
            Assert.That(layout.Lanes.Min(lane => PlanarGeometry.DistanceToPolyline(site.Center, lane.Points)),
                Is.LessThanOrEqualTo(Mathf.Max(0f, corridor) + 1f), context + " free pad corridor");
            foreach (PlayerSlot player in players)
                Assert.That(PlanarGeometry.Distance(site.Center, layout.GetStationPosition(player.Id)),
                    Is.GreaterThanOrEqualTo(size.AdditionalZoneStationDistance), context + " free pad station");
            foreach (HazardShape hazard in layout.Hazards)
                Assert.That(hazard.SignedDistance(site.Center), Is.GreaterThan(_settings.SatelliteFootprintRadius),
                    context + " free pad hazard");
            foreach (AsteroidField field in layout.Fields)
            foreach (FieldVolume volume in field.Volumes)
                Assert.That(PlanarGeometry.Distance(site.Center, volume.Center), Is.GreaterThan(volume.Radius),
                    context + " free pad inside a field");
        }

        private void AssertDock(MapLayout layout, SiteSpot dock, MapSizeSettings size,
            IReadOnlyList<PlayerSlot> players, string context)
        {
            Assert.That(dock.Owner, Is.EqualTo(PlayerId.None), context + " dock owner");
            Assert.That(layout.Sites.Count(site => site.PointId == dock.PointId), Is.EqualTo(1), context + " dock point id");
            foreach (PlayerSlot player in players)
                Assert.That(PlanarGeometry.Distance(dock.Center, layout.GetStationPosition(player.Id)),
                    Is.GreaterThanOrEqualTo(size.DockStationDistance), context + " dock station");
            // Two docks are side docks: each sits just outside a base.
            if (layout.Sites.Count(site => site.Kind == CaptureSiteKind.Dock) > 1)
                Assert.That(players.Min(player => PlanarGeometry.Distance(dock.Center, layout.GetStationPosition(player.Id))),
                    Is.LessThanOrEqualTo(size.DockStationDistance + size.DockSideBand), context + " side dock base distance");
            float nearest = size.MinLaneWidth * 0.5f + _dockRadius;
            Assert.That(layout.Lanes.Min(lane => PlanarGeometry.DistanceToPolyline(dock.Center, lane.Points)),
                Is.InRange(nearest - 0.1f, nearest + DockPlacer.LANE_BAND_WIDTH + 0.1f), context + " dock lane distance");
            foreach (HazardShape hazard in layout.Hazards)
                Assert.That(hazard.SignedDistance(dock.Center), Is.GreaterThan(_dockRadius), context + " dock hazard");
            foreach (AsteroidField field in layout.Fields)
            foreach (FieldVolume volume in field.Volumes)
                Assert.That(PlanarGeometry.Distance(dock.Center, volume.Center), Is.GreaterThan(volume.Radius + _dockRadius),
                    context + " dock touches a field");
            if (layout.PlanetObstacleRadius > 0f)
                Assert.That(PlanarGeometry.Distance(dock.Center, layout.PlanetPosition),
                    Is.GreaterThanOrEqualTo(layout.PlanetObstacleRadius + nearest), context + " dock planet");
        }

        private static void AssertEndpoint(MapLayout layout, Vector3 point, string context)
        {
            Assert.That(layout.Lanes.Any(lane => PlanarGeometry.Distance(lane.Points[0], point) < 1f ||
                PlanarGeometry.Distance(lane.Points[lane.Points.Count - 1], point) < 1f), Is.True, context);
        }
    }
}
