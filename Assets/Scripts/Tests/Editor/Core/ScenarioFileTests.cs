using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Game.DevBattles;
using EmpireAtWar.Ui.Menu.Skirmish;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>The scenario files of Tools/BattleAudit parse and only name things that exist.</summary>
    [Category("Core")]
    public sealed class ScenarioFileTests
    {
        private const string SCENARIO_FOLDER = "Tools/BattleAudit/Scenarios";
        private const string UNIT_CATALOG_PATH = "Assets/Settings/Data/Units/UnitCatalog.asset";

        [TestCase("scenarios.json")]
        [TestCase("scenarios_height.json")]
        [TestCase("dreadnoughts.json")]
        public void ScriptedFile_HasSteps(string fileName)
        {
            Assert.That(Read(fileName).steps, Is.Not.Empty);
        }

        [TestCaseSource(nameof(FileNames))]
        public void BattleBlock_NamesExistingValues(string fileName)
        {
            ScenarioFile.BattleSetup battle = Read(fileName).battle;
            FactionCatalog factions = TestFactionCatalog.Load();

            Assert.That(battle.seed, Is.Not.Zero);
            Assert.That(Enum.IsDefined(typeof(MapSize), battle.mapSize), battle.mapSize);
            Assert.That(PlanetTestAssets.LoadCatalog().Planets.Select(planet => planet.Key), Does.Contain(battle.planet));
            Assert.That(battle.players.Length, Is.GreaterThanOrEqualTo(2));
            foreach (ScenarioFile.PlayerSetup player in battle.players)
            {
                Assert.That(Enum.IsDefined(typeof(SkirmishSlotOccupant), player.occupant), player.occupant);
                if (player.occupant != nameof(SkirmishSlotOccupant.Spectator))
                {
                    Assert.That(factions.TryGetByKey(player.faction, out _), player.faction);
                }
            }
        }

        [TestCaseSource(nameof(FileNames))]
        public void Groups_BelongToPlayersThatCanBuildTheirShips(string fileName)
        {
            ScenarioFile file = Read(fileName);
            FactionCatalog factions = TestFactionCatalog.Load();
            UnitCatalog units = AssetDatabase.LoadAssetAtPath<UnitCatalog>(UNIT_CATALOG_PATH);

            Assert.That(file.groups.Select(group => group.name), Is.Unique);
            foreach (ScenarioFile.GroupSetup group in file.groups)
            {
                Assert.That(group.owner, Is.InRange(0, file.battle.players.Length - 1), group.name);
                ScenarioFile.PlayerSetup owner = file.battle.players[group.owner];
                Assert.That(owner.occupant == nameof(SkirmishSlotOccupant.Human), Is.EqualTo(group.owner == 0), group.name);
                Assert.That(group.owner == 0 || file.battle.freezeEnemyAi, $"{group.name}: its AI would order it");
                Assert.That(group.types, Is.Not.Empty, group.name);
                FactionDefinition faction = factions.GetByKey(owner.faction);
                foreach (string type in group.types)
                {
                    Assert.That(units.TryGetByKey(type, out UnitDefinition unit) && unit.TypeId.IsShip, type);
                    Assert.That(faction.Ships.ContainsKey(unit.TypeId.ShipType),
                        $"{group.name}: {owner.faction} builds no {type}");
                }
            }

            // A closed or spectator slot is no player: the slots after it would get other player ids.
            if (file.groups.Length > 0)
            {
                Assert.That(file.battle.players.Select(player => player.occupant),
                    Has.None.EqualTo(nameof(SkirmishSlotOccupant.Closed))
                        .And.None.EqualTo(nameof(SkirmishSlotOccupant.Spectator)));
            }
        }

        [TestCaseSource(nameof(FileNames))]
        public void Steps_UseExistingLineupsAndGroupMembers(string fileName)
        {
            ScenarioFile file = Read(fileName);
            if (file.steps.Length == 0)
            {
                Assert.That(file.battle.minGameSeconds, Is.Positive, "a file without steps only waits");
                return;
            }

            Assert.That(file.lineupSettle.maxSeconds, Is.GreaterThan(file.lineupSettle.stillSeconds));
            ScenarioManifest manifest = ManifestOf(file);
            foreach (ScenarioFile.LineupSlot slot in file.lineups.SelectMany(lineup => lineup.slots))
            {
                AssertReferences(file, slot.ship, slot.ship);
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

                ScenarioFile.Settle settle = file.SettleOf(step);
                Assert.That(settle.maxSeconds, Is.GreaterThan(settle.minSeconds), step.name);
                Assert.That(step.orders, Is.Not.Empty, step.name);
                foreach (ScenarioFile.OrderSetup order in step.orders)
                {
                    AssertOrder(file, order, step.name);
                }
            }
        }

        [Test]
        public void AttackWithAPointAndNoTarget_IsAnAttackMove()
        {
            ScenarioFile file = ScenarioFile.Parse(@"{""steps"": [{""orders"": [
                {""kind"": ""attack"", ""ships"": ""G1"", ""to"": [1, 2]},
                {""kind"": ""attack"", ""ships"": ""G1"", ""target"": ""enemyStation""},
                {""kind"": ""attackMove"", ""ships"": ""G1"", ""to"": [1, 2]}]}]}");

            Assert.That(file.steps[0].orders.Select(order => order.OrderKind), Is.EqualTo(new[]
            {
                ScenarioFile.OrderSetup.ATTACK_MOVE, ScenarioFile.OrderSetup.ATTACK, ScenarioFile.OrderSetup.ATTACK_MOVE
            }));
        }

        [Test]
        public void StepLimits_ReplaceTheFilesSettleLimits()
        {
            ScenarioFile file = ScenarioFile.Parse(@"{""settle"": {""stillSeconds"": 3, ""minSeconds"": 5, ""maxSeconds"": 90},
                ""steps"": [{}, {""minSeconds"": 40, ""maxSeconds"": 240}]}");

            ScenarioFile.Settle common = file.SettleOf(file.steps[0]);
            ScenarioFile.Settle own = file.SettleOf(file.steps[1]);

            Assert.That((common.minSeconds, common.maxSeconds), Is.EqualTo((5f, 90f)));
            Assert.That((own.stillSeconds, own.minSeconds, own.maxSeconds), Is.EqualTo((3f, 40f, 240f)));
        }

        [Test]
        public void ShipReferences_JoinWithCommasAndCountEachShipOnce()
        {
            var manifest = new ScenarioManifest();
            manifest.groups.Add(new ScenarioManifest.GroupIds { name = "G1", entityIds = new[] { 10L, 11L, 12L } });
            manifest.groups.Add(new ScenarioManifest.GroupIds { name = "G2", entityIds = new[] { 20L, 21L } });

            Assert.That(manifest.Ids("G1:0, G1:2,G2"), Is.EqualTo(new[] { 10L, 12L, 20L, 21L }));
            Assert.That(manifest.Ids("G2:1,G2"), Is.EqualTo(new[] { 21L, 20L }));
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

        private static void AssertOrder(ScenarioFile file, ScenarioFile.OrderSetup order, string stepName)
        {
            foreach (ScenarioFile.GroupSetup group in AssertReferences(file, order.ships, stepName))
            {
                Assert.That(group.owner, Is.Zero, $"{stepName}: only the human's ships take orders, not {group.name}");
            }

            Assert.That(order.at, Is.Not.Negative, stepName);
            switch (order.OrderKind)
            {
                case ScenarioFile.OrderSetup.MOVE:
                case ScenarioFile.OrderSetup.ATTACK_MOVE:
                    Assert.That(order.to, Has.Length.EqualTo(2), stepName);
                    break;
                case ScenarioFile.OrderSetup.ATTACK:
                    AssertTarget(file, order, stepName);
                    break;
                case ScenarioFile.OrderSetup.STOP:
                    break;
                default:
                    Assert.Fail($"{stepName}: unknown order kind {order.kind}");
                    break;
            }
        }

        private static void AssertTarget(ScenarioFile file, ScenarioFile.OrderSetup order, string stepName)
        {
            ScenarioFile.PlayerSetup[] players = file.battle.players;
            Assert.That(order.target, Is.Not.Null.And.Not.Empty, stepName);
            if (order.target != ScenarioFile.OrderSetup.ENEMY_STATION)
            {
                ScenarioFile.GroupSetup group = AssertReferences(file, order.target, stepName).Single();
                Assert.That(ManifestOf(file).Ids(order.target), Has.Length.EqualTo(1), stepName);
                Assert.That(players[group.owner].team, Is.Not.EqualTo(players[0].team), stepName);
                return;
            }

            Assert.That(order.targetOwner, Is.InRange(0, players.Length - 1), stepName);
            if (order.targetOwner == 0)
            {
                Assert.That(players.Select(player => player.team), Has.Some.Not.EqualTo(players[0].team), stepName);
            }
            else
            {
                Assert.That(players[order.targetOwner].team, Is.Not.EqualTo(players[0].team), stepName);
            }
        }

        // Every "G1" or "G1:2" of a comma list names an existing group and member; returns the groups.
        private static List<ScenarioFile.GroupSetup> AssertReferences(ScenarioFile file, string references, string context)
        {
            Assert.That(references, Is.Not.Null.And.Not.Empty, context);
            var groups = new List<ScenarioFile.GroupSetup>();
            foreach (string reference in references.Split(','))
            {
                string[] parts = reference.Trim().Split(':');
                Assert.That(parts.Length, Is.LessThanOrEqualTo(2), $"{context}: {reference}");
                ScenarioFile.GroupSetup group = file.groups.FirstOrDefault(candidate => candidate.name == parts[0]);
                Assert.That(group, Is.Not.Null, $"{context}: no group {reference}");
                if (parts.Length == 2)
                {
                    Assert.That(int.TryParse(parts[1], out int member), $"{context}: {reference}");
                    Assert.That(member, Is.InRange(0, group.types.Length - 1), $"{context}: {reference}");
                }

                groups.Add(group);
            }

            return groups;
        }

        private static string[] FileNames() => Directory
            .GetFiles(Path.Combine(Path.GetDirectoryName(Application.dataPath), SCENARIO_FOLDER), "*.json")
            .Select(Path.GetFileName).ToArray();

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
