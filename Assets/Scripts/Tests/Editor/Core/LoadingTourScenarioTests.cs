using System.IO;
using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Game.DevBattles;
using EmpireAtWar.Ui.Menu.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>The scenarios of Tools/LoadingAudit describe one fixed battle the setup screen can start.</summary>
    [Category("Core")]
    public sealed class LoadingTourScenarioTests
    {
        private const string SCENARIO_FOLDER = "Tools/LoadingAudit/Scenarios";

        [TestCase("small.json")]
        [TestCase("worst.json")]
        public void Battle_HasAFixedMapOneHumanAndKnownFactions(string fileName)
        {
            ScenarioFile.BattleSetup battle = Read(fileName);
            FactionCatalog factions = TestFactionCatalog.Load();

            Assert.That(battle.seed, Is.Not.Zero);
            Assert.That(PlanetTestAssets.LoadCatalog().Planets.Select(planet => planet.Key), Does.Contain(battle.planet));
            Assert.That(battle.players.Length,
                Is.InRange(2, MapSizeSettings.MaxPlayers(ScenarioFile.ParseEnum<MapSize>(battle.mapSize))));
            Assert.That(battle.players[0].occupant, Is.EqualTo(nameof(SkirmishSlotOccupant.Human)));
            Assert.That(battle.players.Skip(1).Select(player => player.occupant), Is.All.StartsWith("Ai"));
            Assert.That(battle.players.Select(player => player.team).Distinct().Count(), Is.GreaterThan(1));
            foreach (ScenarioFile.PlayerSetup player in battle.players)
            {
                Assert.That(factions.TryGetByKey(player.faction, out _), player.faction);
            }
        }

        [Test]
        public void WorstCase_HasEveryFaction()
        {
            Assert.That(Read("worst.json").players.Select(player => player.faction).Distinct(),
                Is.EquivalentTo(TestFactionCatalog.Load().Factions.Select(faction => faction.Key)));
        }

        private static ScenarioFile.BattleSetup Read(string fileName) => ScenarioFile.Read(
            Path.Combine(Path.GetDirectoryName(Application.dataPath), SCENARIO_FOLDER, fileName)).battle;
    }
}
