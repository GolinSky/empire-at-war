using System;
using System.IO;
using System.Linq;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Composition;
using EmpireAtWar.Ui.Menu.Skirmish;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>The scenario files of Tools/BattleAudit parse and only name things that exist.</summary>
    [Category("Core")]
    public sealed class ScenarioFileTests
    {
        private const string SCENARIO_FOLDER = "Tools/BattleAudit/Scenarios";

        [TestCase("scenarios.json")]
        [TestCase("scenarios_height.json")]
        [TestCase("dreadnoughts.json")]
        [TestCase("spectator.json")]
        [TestCase("spectator_height.json")]
        public void BattleBlock_NamesExistingValues(string fileName)
        {
            ScenarioFile.BattleSetup battle = Read(fileName).battle;

            Assert.That(battle.seed, Is.Not.Zero);
            Assert.That(Enum.IsDefined(typeof(MapSize), battle.mapSize), battle.mapSize);
            Assert.That(Enum.IsDefined(typeof(PlanetType), battle.planet), battle.planet);
            Assert.That(battle.players.Length, Is.GreaterThanOrEqualTo(2));
            foreach (ScenarioFile.PlayerSetup player in battle.players)
            {
                Assert.That(Enum.IsDefined(typeof(SkirmishSlotOccupant), player.occupant), player.occupant);
                if (player.occupant != nameof(SkirmishSlotOccupant.Spectator))
                {
                    Assert.That(Enum.IsDefined(typeof(FactionType), player.faction), player.faction);
                }
            }
        }

        [TestCase("scenarios.json")]
        [TestCase("scenarios_height.json")]
        [TestCase("dreadnoughts.json")]
        public void Steps_UseExistingLineupsAndGroupMembers(string fileName)
        {
            ScenarioFile file = Read(fileName);

            Assert.That(file.steps, Is.Not.Empty);
            Assert.That(file.settle.maxSeconds, Is.GreaterThan(file.settle.minSeconds));
            Assert.That(file.lineupSettle.maxSeconds, Is.GreaterThan(file.lineupSettle.stillSeconds));
            ScenarioManifest manifest = ManifestOf(file);
            foreach (string type in file.groups.SelectMany(group => group.types))
            {
                Assert.That(Enum.IsDefined(typeof(ShipType), type), type);
            }

            foreach (ScenarioFile.LineupSlot slot in file.lineups.SelectMany(lineup => lineup.slots))
            {
                long member = manifest.Ids(slot.ship).Single();
                Assert.That(file.groups.SelectMany(group => group.types).ElementAt((int)member), Is.EqualTo(slot.type));
                Assert.That(slot.slot, Has.Length.EqualTo(2));
                Assert.That(slot.approach, Has.Length.EqualTo(2));
            }

            foreach (ScenarioFile.StepSetup step in file.steps)
            {
                if (!string.IsNullOrEmpty(step.lineup))
                {
                    Assert.That(file.lineups.Select(lineup => lineup.name), Has.Member(step.lineup), step.name);
                }

                Assert.That(step.orders, Is.Not.Empty, step.name);
                foreach (ScenarioFile.OrderSetup order in step.orders)
                {
                    Assert.That(manifest.Ids(order.ships), Is.Not.Empty, step.name);
                    Assert.That(order.to, Has.Length.EqualTo(2), step.name);
                    Assert.That(order.kind, Is.EqualTo("move").Or.EqualTo("attack"), step.name);
                }
            }
        }

        [Test]
        public void HeightSeparation_IsOffUnlessTheFileAsksForIt()
        {
            Assert.That(Read("scenarios.json").battle.heightSeparation, Is.False);
            Assert.That(Read("scenarios_height.json").battle.heightSeparation, Is.True);
        }

        [Test]
        public void SpectatorFile_HasNoGroupsAndNoSteps()
        {
            ScenarioFile file = Read("spectator.json");

            Assert.That(file.groups, Is.Empty);
            Assert.That(file.steps, Is.Empty);
            Assert.That(file.battle.minGameSeconds, Is.Positive);
        }

        [Test]
        public void Manifest_KeepsItsStepsThroughJson()
        {
            var manifest = new ScenarioManifest { telemetryStem = "Loading_1", mapSeed = -5 };
            manifest.StepAt(1, "second").startPositions.Add(
                new ScenarioManifest.ShipPosition { entityId = 7L, alive = true, position = new[] { 1f, 2f, 3f } });

            var loaded = JsonUtility.FromJson<ScenarioManifest>(JsonUtility.ToJson(manifest));

            Assert.That(loaded.telemetryStem, Is.EqualTo("Loading_1"));
            Assert.That(loaded.mapSeed, Is.EqualTo(-5));
            Assert.That(loaded.steps, Has.Count.EqualTo(2));
            Assert.That(loaded.steps[1].name, Is.EqualTo("second"));
            Assert.That(loaded.steps[1].startPositions.Single().entityId, Is.EqualTo(7L));
            Assert.That(loaded.steps[1].startPositions.Single().position, Is.EqualTo(new[] { 1f, 2f, 3f }));
        }

        private static ScenarioFile Read(string fileName) => ScenarioFile.Read(
            Path.Combine(Path.GetDirectoryName(Application.dataPath), SCENARIO_FOLDER, fileName));

        // Entity id = position of the ship among all group members, so a slot's id leads back to its type.
        private static ScenarioManifest ManifestOf(ScenarioFile file)
        {
            var manifest = new ScenarioManifest();
            long next = 0L;
            foreach (ScenarioFile.GroupSetup group in file.groups)
            {
                manifest.groups.Add(new ScenarioManifest.GroupIds
                {
                    name = group.name, types = group.types, entityIds = group.types.Select(_ => next++).ToArray()
                });
            }

            return manifest;
        }
    }
}
