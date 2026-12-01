using System.Linq;
using EmpireAtWar.Entities.CaptureSites;
using EmpireAtWar.Entities.EnemyFaction.Models;
using EmpireAtWar.Entities.Map;
using EmpireAtWar.Entities.Map.Generation;
using EmpireAtWar.Entities.Planet;
using EmpireAtWar.Models.Factions;
using EmpireAtWar.Models.Players;
using EmpireAtWar.Utils;
using EmpireAtWar.Views.ReinforcementZones;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Random = System.Random;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>
    /// 2026-12-01: four large stations on a Small Twin Pass (Korriban) or Orbital Ring (Bespin) map left no outer relay
    /// spot in the archetype's sampling band, so every layout attempt failed. The seeds are the reported crashes.
    /// </summary>
    [Category("Map")]
    public sealed class CrowdedRosterRelayTests
    {
        private const float TOLERANCE = 0.01f;

        private MapGenerationSettings _settings;
        private MapLayoutGenerator _generator;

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
            _generator = new MapLayoutGenerator(_settings, new MapFeatureRadii(
                AssetDatabase.LoadAssetAtPath<ReinforcementZoneComponent>(
                    "Assets/Prefabs/View/ReinforcementZones/ReinforcementZone.prefab").Radius, radius,
                AssetDatabase.LoadAssetAtPath<ReinforcementZoneComponent>(
                    "Assets/Prefabs/View/ReinforcementZones/MainReinforcementZone.prefab").Radius));
        }

        [Test]
        public void SmallFourLargeStations_PlaceOuterRelaysAtFullDistance(
            [Values(PlanetType.Korriban, PlanetType.Bespin)] PlanetType planet,
            [Values(1977288582, 1354189788, -1655817818)] int seed,
            [Values(false, true)] bool freeForAll)
        {
            PlayerSlot[] players = CreateLargeStationPlayers(freeForAll);
            PlanetMapProfileEntry profile = _settings.Profiles.Get(planet);
            MapSizeSettings size = _settings.GetSize(MapSize.Small).ForArchetype(profile, players.Length);
            string context = $"{planet}/seed={seed}/ffa={freeForAll}";

            MapLayout layout = _generator.Generate(MapSize.Small, players, new Random(seed), seed, planet);

            Vector3 main = layout.Zones.Single(zone => zone.IsMain).Center;
            ZoneSpot[] outer = layout.Zones.Where(zone => zone.IsCapturable && !zone.IsMain).ToArray();
            Assert.That(outer.Length, Is.EqualTo(2 * size.AdditionalZonePairCount), context + " outer relays");
            foreach (ZoneSpot zone in outer)
            {
                Assert.That(PlanarGeometry.Distance(zone.Center, main) + TOLERANCE,
                    Is.GreaterThanOrEqualTo(size.AdditionalZoneMainDistance), context + " outer to main");
                foreach (PlayerSlot player in players)
                    Assert.That(PlanarGeometry.Distance(zone.Center, layout.GetStationPosition(player.Id)) + TOLERANCE,
                        Is.GreaterThanOrEqualTo(size.AdditionalZoneStationDistance), context + " outer to station");
                foreach (ZoneSpot other in outer)
                    if (!other.Center.Equals(zone.Center))
                        Assert.That(PlanarGeometry.Distance(zone.Center, other.Center) + TOLERANCE,
                            Is.GreaterThanOrEqualTo(size.AdditionalZoneSpacing), context + " outer spacing");
            }
        }

        // Every slot gets the faction with the largest station, the most crowded Small roster.
        private PlayerSlot[] CreateLargeStationPlayers(bool freeForAll)
        {
            FactionType largest = ((FactionType[])System.Enum.GetValues(typeof(FactionType)))
                .OrderByDescending(faction => _settings.GetStationRadius(faction)).First();
            PlayerSlot[] players = new PlayerSlot[4];
            for (int i = 0; i < players.Length; i++)
                players[i] = new PlayerSlot(new PlayerId(i), new TeamId(freeForAll ? i : i % 2), largest,
                    i == 0 ? PlayerController.Human : PlayerController.Ai, EnemyAiDifficulty.Medium, i);
            return players;
        }
    }
}
