using System;
using System.Linq;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Ui.Menu.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("GameFlow")]
    public sealed class BattleSetupSaveTests
    {
        private const int MAP_SEED = 918273;
        // The last fields of a skirmish setup, as a new battle writes them.
        private static readonly string DOCK_FIELDS = $",\"hasDock\":false,\"dockLimit\":{MapSpec.NO_DOCK_LIMIT}";

        [TestCase(true, BattleRuleset.Standard)]
        [TestCase(false, BattleRuleset.Standard)]
        [TestCase(true, BattleRuleset.Classic)]
        public void Skirmish_JsonRoundTrip_RebuildsEqualDefinition(bool superWeapons, BattleRuleset ruleset)
        {
            BattleDefinition battle = CreateSkirmish(superWeapons, ruleset);

            BattleDefinition rebuilt = RoundTrip(battle);

            AssertSameDefinition(battle, rebuilt);
            Assert.That(rebuilt.Ruleset, Is.EqualTo(ruleset));
        }

        [Test]
        public void Skirmish_JsonWithoutRuleset_RebuildsAsStandard()
        {
            string json = JsonUtility.ToJson(BattleSetupSave.From(CreateSkirmish(true, BattleRuleset.Classic)));
            string oldJson = json.Replace($"\"ruleset\":{(int)BattleRuleset.Classic},", string.Empty);
            Assert.That(oldJson, Does.Not.Contain("ruleset"));

            BattleDefinition rebuilt = JsonUtility.FromJson<BattleSetupSave>(oldJson).Rebuild(TestPlanets.CORUSCANT);

            Assert.That(rebuilt.Ruleset, Is.EqualTo(BattleRuleset.Standard));
        }

        [Test]
        public void Skirmish_JsonWithoutDockFields_RebuildsItsMapWithoutADock()
        {
            string json = JsonUtility.ToJson(BattleSetupSave.From(CreateSkirmish(true, BattleRuleset.Standard)));
            string oldJson = json.Replace(DOCK_FIELDS, string.Empty);
            Assert.That(oldJson, Does.Not.Contain("hasDock").And.Not.Contain("dockLimit"));

            BattleDefinition rebuilt = JsonUtility.FromJson<BattleSetupSave>(oldJson).Rebuild(TestPlanets.CORUSCANT);

            Assert.That(rebuilt.Map.DockLimit, Is.Zero);
            Assert.That(RoundTrip(rebuilt).Map.DockLimit, Is.Zero, "Saving the old battle again keeps its map.");
        }

        [Test]
        public void Skirmish_JsonFromWhenEveryMapHadOneDock_RebuildsItsMapWithOneDock()
        {
            string json = JsonUtility.ToJson(BattleSetupSave.From(CreateSkirmish(true, BattleRuleset.Standard)));
            string oldJson = json.Replace(DOCK_FIELDS, ",\"hasDock\":true");
            Assert.That(oldJson, Does.Contain("\"hasDock\":true").And.Not.Contain("dockLimit"));

            BattleDefinition rebuilt = JsonUtility.FromJson<BattleSetupSave>(oldJson).Rebuild(TestPlanets.CORUSCANT);

            Assert.That(rebuilt.Map.DockLimit, Is.EqualTo(1));
            Assert.That(RoundTrip(rebuilt).Map.DockLimit, Is.EqualTo(1), "Saving the old battle again keeps its map.");
        }

        [Test]
        public void OnlySkirmishMaps_HaveDocks()
        {
            Assert.That(new SkirmishModel(TestStartingMoney.Default, TestGameDefaults.Load()).CreateBattle().Map.DockLimit,
                Is.EqualTo(MapSpec.NO_DOCK_LIMIT));
            Assert.That(SkirmishPreset.Default(TestGameDefaults.Load()).Map.DockLimit, Is.EqualTo(MapSpec.NO_DOCK_LIMIT));
            Assert.That(TutorialPreset.Create(TestFactions.REPUBLIC, TestFactions.SEPARATIST, 0, 1, TestGameDefaults.Load()).Map.DockLimit, Is.Zero);
            Assert.That(SurvivalPreset.Create(new SurvivalSettings(TestFactions.EMPIRE, null, TestFactions.REBELLION,
                MapSize.Medium, EnemyAiDifficulty.Hard, true), TestPlanets.CORUSCANT).Build().Map.DockLimit, Is.Zero);
        }

        [Test]
        public void Skirmish_SetupScreenBattle_RoundTripsWithItsSeed()
        {
            BattleDefinition battle = new SkirmishModel(TestStartingMoney.Default, TestGameDefaults.Load()).CreateBattle();

            BattleDefinition rebuilt = RoundTrip(battle);

            AssertSameDefinition(battle, rebuilt);
            Assert.That(rebuilt.Map.Seed, Is.EqualTo(battle.Map.Seed));
        }

        [Test]
        public void Skirmish_SetupScreen_PicksNewSeedPerBattle()
        {
            SkirmishModel model = new SkirmishModel(TestStartingMoney.Default, TestGameDefaults.Load());

            Assert.That(model.CreateBattle().Map.Seed, Is.Not.EqualTo(model.CreateBattle().Map.Seed));
        }

        [TestCase(true, true)]
        [TestCase(false, false)]
        public void Survival_JsonRoundTrip_RebuildsEqualDefinition(bool ally, bool superWeapons)
        {
            BattleDefinition battle = SurvivalPreset.Create(new SurvivalSettings(TestFactions.EMPIRE,
                ally ? TestFactions.REPUBLIC : (FactionType?)null, TestFactions.REBELLION, MapSize.Medium,
                EnemyAiDifficulty.Hard, superWeapons), TestPlanets.CORUSCANT).Build();

            AssertSameDefinition(battle, RoundTrip(battle));
        }

        [Test]
        public void Simulation_IsNotSaved()
        {
            SimulationFleetEntry[] fleet = { new SimulationFleetEntry(UnitTypeId.Ship(TestUnits.VENATOR), 1) };
            BattleDefinition battle = SimulationPreset.Create(new SimulationSetup(TestFactions.EMPIRE,
                TestFactions.REBELLION, fleet, fleet, 1000f, 60f, false), TestPlanets.CORUSCANT).Build();

            Assert.Throws<InvalidOperationException>(() => BattleSetupSave.From(battle));
        }

        private static BattleDefinition CreateSkirmish(bool superWeapons, BattleRuleset ruleset) =>
            SkirmishPreset.Create(TestPlayers.CreateTeamGame().Players, TestPlanets.CORUSCANT, MapSize.Large,
                BattleVictoryCondition.DestroyEnemyFleet, 2500f, superWeapons, ruleset, MAP_SEED, MapSpec.NO_DOCK_LIMIT).Build();

        private static BattleDefinition RoundTrip(BattleDefinition battle)
        {
            string json = JsonUtility.ToJson(BattleSetupSave.From(battle));
            return JsonUtility.FromJson<BattleSetupSave>(json).Rebuild(TestPlanets.CORUSCANT);
        }

        private static void AssertSameDefinition(BattleDefinition expected, BattleDefinition actual)
        {
            Assert.That(actual.Mode, Is.EqualTo(expected.Mode));
            Assert.That(actual.Map.Type, Is.EqualTo(expected.Map.Type));
            Assert.That(actual.Map.Planet, Is.EqualTo(expected.Map.Planet));
            Assert.That(actual.Map.Size, Is.EqualTo(expected.Map.Size));
            Assert.That(actual.Map.Seed, Is.EqualTo(expected.Map.Seed));
            Assert.That(actual.Map.DockLimit, Is.EqualTo(expected.Map.DockLimit));
            Assert.That(actual.Features, Is.EqualTo(expected.Features));
            Assert.That(actual.Ruleset, Is.EqualTo(expected.Ruleset));
            Assert.That(actual.IsPlayerMatch, Is.EqualTo(expected.IsPlayerMatch));
            Assert.That(actual.VictoryCondition, Is.EqualTo(expected.VictoryCondition));
            Assert.That(actual.StartingMoney, Is.EqualTo(expected.StartingMoney));
            Assert.That(actual.InitialStationLevel, Is.EqualTo(expected.InitialStationLevel));
            Assert.That(actual.Players.Select(Describe), Is.EqualTo(expected.Players.Select(Describe)));
            Assert.That(Describe(actual.Survival), Is.EqualTo(Describe(expected.Survival)));
        }

        private static string Describe(BattlePlayer player) =>
            $"{player.Slot.Id.Index}/{player.Slot.Team.Value}/{player.Slot.Faction}/{player.Slot.Controller}/" +
            $"{player.Slot.Difficulty}/{player.Slot.ColorIndex}/{player.Role}/{player.Features}";

        private static string Describe(SurvivalSettings settings) => settings == null ? "none" :
            $"{settings.PlayerFaction}/{settings.AllyFaction}/{settings.EnemyFaction}/{settings.MapSize}/" +
            $"{settings.Difficulty}/{settings.SuperWeapons}";
    }
}
