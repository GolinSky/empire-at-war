using System.Linq;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("GameFlow")]
    public sealed class SurvivalCoopTests
    {
        private const string SETTINGS_PATH = "Assets/Settings/Data/Models/Map/MapGenerationSettings.asset";
        private const string ZONE_PREFAB_PATH = "Assets/Prefabs/View/ReinforcementZones/ReinforcementZone.prefab";
        private const string MAIN_ZONE_PREFAB_PATH = "Assets/Prefabs/View/ReinforcementZones/MainReinforcementZone.prefab";
        private const string DOCK_PREFAB_PATH = "Assets/Prefabs/View/CaptureSites/MerchantDockCaptureSite.prefab";
        private const string MINING_PREFAB_PATH = "Assets/Prefabs/View/CaptureSites/CaptureSite.prefab";
        private const float TOLERANCE = 0.01f;

        private MapGenerationSettings _settings;
        private MapFeatureRadii _radii;

        [SetUp]
        public void SetUp()
        {
            _settings = AssetDatabase.LoadAssetAtPath<MapGenerationSettings>(SETTINGS_PATH);
            CaptureSiteData siteData = AssetDatabase.LoadAssetAtPath<CaptureSiteData>(
                "Assets/Settings/Data/Models/CaptureSites/CaptureSiteData.asset");
            CaptureSiteComponent miningSite = AssetDatabase.LoadAssetAtPath<CaptureSiteComponent>(MINING_PREFAB_PATH);
            _radii = new MapFeatureRadii(
                AssetDatabase.LoadAssetAtPath<ReinforcementZoneComponent>(ZONE_PREFAB_PATH).Radius,
                siteData.GetSettings(CaptureSiteKind.Mining).Radius *
                Mathf.Max(Mathf.Abs(miningSite.transform.lossyScale.x), Mathf.Abs(miningSite.transform.lossyScale.z)),
                AssetDatabase.LoadAssetAtPath<ReinforcementZoneComponent>(MAIN_ZONE_PREFAB_PATH).Radius,
                AssetDatabase.LoadAssetAtPath<CaptureSiteComponent>(DOCK_PREFAB_PATH).HullRadius);
        }

        private static BattleDefinition Coop(MapSize size, FactionType? ally, params FactionType[] coopHumans) =>
            SurvivalPreset.Create(new SurvivalSettings(TestFactions.REPUBLIC, ally, TestFactions.SEPARATIST, size,
                EnemyAiDifficulty.Medium, true, coopHumans), TestPlanets.CORUSCANT).Build();

        [Test]
        public void Preset_CoopHumansShareTheDefenderTeam_AndTheAllyIsHostedByPlayerZero()
        {
            BattleDefinition battle = Coop(MapSize.Medium, TestFactions.REPUBLIC, TestFactions.SEPARATIST);

            Assert.That(battle.Players.Select(player => player.Role), Is.EqualTo(new[]
                { PlayerRole.Human, PlayerRole.Human, PlayerRole.AiAlly, PlayerRole.WaveAttacker }));
            Assert.That(battle.Humans.Select(human => human.Slot.Team).Distinct().Single(), Is.EqualTo(new TeamId(0)));
            Assert.That(battle.GetProductionHost(battle.Players[2]).Slot.Id, Is.EqualTo(new PlayerId(0)));
        }

        [Test]
        public void Preset_WithoutCoopHumans_KeepsTheOfflineLineup()
        {
            BattleDefinition battle = SurvivalPreset.Create(new SurvivalSettings(TestFactions.REPUBLIC, TestFactions.REPUBLIC,
                TestFactions.SEPARATIST, MapSize.Small, EnemyAiDifficulty.Medium, true), TestPlanets.CORUSCANT).Build();

            Assert.That(battle.Players.Select(player => player.Role), Is.EqualTo(new[]
                { PlayerRole.Human, PlayerRole.AiAlly, PlayerRole.WaveAttacker }));
            Assert.That(battle.Humans, Has.Count.EqualTo(1));
        }

        [Test]
        public void Layout_SingleHuman_StationStaysAtTheCenter()
        {
            BattleDefinition battle = Coop(MapSize.Small, TestFactions.REPUBLIC);
            MapLayout layout = new SurvivalLayoutGenerator(_settings, _radii).Generate(battle);
            MapSizeSettings size = _settings.GetSize(MapSize.Small);
            Vector2 middle = (size.Bounds.Min + size.Bounds.Max) * 0.5f;

            Vector3 station = layout.GetStationPosition(new PlayerId(0));
            Assert.That(new Vector2(station.x, station.z), Is.EqualTo(middle));
            Assert.That(layout.GetStationPosition(new PlayerId(1)), Is.EqualTo(station), "The hosted ally shares the station.");
        }

        [Test]
        public void Preset_CoopOnSmallMap_IsRejected()
        {
            Assert.Throws<System.ArgumentException>(() => Coop(MapSize.Small, null, TestFactions.SEPARATIST));
        }

        [TestCase(MapSize.Medium, 1)]
        [TestCase(MapSize.Medium, 2)]
        [TestCase(MapSize.Large, 2)]
        public void Layout_CoopHumans_GetSeparateStationsClearOfSitesAndZones(MapSize mapSize, int extraHumans)
        {
            FactionType[] coop = Enumerable.Repeat(TestFactions.SEPARATIST, extraHumans).ToArray();
            BattleDefinition battle = Coop(mapSize, null, coop);
            MapLayout layout = new SurvivalLayoutGenerator(_settings, _radii).Generate(battle);
            float radius = battle.Humans.Max(human => _settings.GetStationRadius(human.Slot.Faction));

            for (int i = 0; i < battle.Humans.Count; i++)
            {
                Vector3 station = layout.GetStationPosition(battle.Humans[i].Slot.Id);
                for (int j = i + 1; j < battle.Humans.Count; j++)
                    Assert.That(PlanarGeometry.Distance(station, layout.GetStationPosition(battle.Humans[j].Slot.Id)),
                        Is.GreaterThanOrEqualTo(2f * radius - TOLERANCE), "Co-op stations must not overlap.");
                foreach (SiteSpot site in layout.Sites)
                    Assert.That(PlanarGeometry.Distance(station, site.Center), Is.GreaterThan(radius),
                        "Capture sites must stay outside every station.");
            }

            Assert.That(layout.Zones.Select(zone => zone.Owner),
                Is.EquivalentTo(battle.Humans.Select(human => human.Slot.Id)), "Each human gets its own deploy zone.");
            Assert.That(layout.Sites.Where(site => site.Kind == CaptureSiteKind.Satellite).Select(site => site.Owner).Distinct(),
                Is.EquivalentTo(battle.Humans.Select(human => human.Slot.Id)), "Satellite pads are shared out between humans.");
        }

        [Test]
        public void Outcome_DefendersLoseOnlyWhenEveryHumanStationHasFallen()
        {
            BattleDefinition battle = Coop(MapSize.Medium, null, TestFactions.SEPARATIST);
            SurvivalModel model = new SurvivalModel();
            SurvivalOutcomeRule rule = new SurvivalOutcomeRule(model, battle, new OfflineSession(new PlayerId(0)));

            Assert.That(rule.Evaluate(BattleVictoryCondition.DestroyOpponentBase, States(true, false), new TeamId(0)),
                Is.EqualTo(BattleOutcome.None));
            Assert.That(model.Phase, Is.Not.EqualTo(SurvivalPhase.Lost));

            Assert.That(rule.Evaluate(BattleVictoryCondition.DestroyOpponentBase, States(false, false), new TeamId(0)),
                Is.EqualTo(BattleOutcome.EnemyVictory));
        }

        [Test]
        public void Outcome_ClientNeverDecidesDefeat_ItFollowsTheHostPhase()
        {
            BattleDefinition battle = Coop(MapSize.Medium, null, TestFactions.SEPARATIST);
            SurvivalModel model = new SurvivalModel();
            SurvivalOutcomeRule rule = new SurvivalOutcomeRule(model, battle, new ClientSession());

            Assert.That(rule.Evaluate(BattleVictoryCondition.DestroyOpponentBase, States(false, false), new TeamId(0)),
                Is.EqualTo(BattleOutcome.None), "A client's own station view does not end Survival.");
            Assert.That(model.Phase, Is.Not.EqualTo(SurvivalPhase.Lost));

            model.Restore(model.WaveIndex, SurvivalPhase.Lost, 0f);
            Assert.That(rule.Evaluate(BattleVictoryCondition.DestroyOpponentBase, States(true, true), new TeamId(0)),
                Is.EqualTo(BattleOutcome.EnemyVictory), "The host's replicated defeat ends it.");
        }

        private sealed class ClientSession : IMatchSession
        {
            public bool IsOnline => true;
            public bool IsAuthority => false;
            public PlayerId LocalPlayerId => new PlayerId(1);
        }

        private static PlayerBattleState[] States(bool firstStationAlive, bool secondStationAlive) => new[]
        {
            new PlayerBattleState(new PlayerId(0), new TeamId(0), 1, firstStationAlive, false),
            new PlayerBattleState(new PlayerId(1), new TeamId(0), 1, secondStationAlive, false),
            new PlayerBattleState(new PlayerId(2), new TeamId(1), 1, false, false)
        };
    }
}
