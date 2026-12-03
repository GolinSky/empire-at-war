using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Entities.Game;
using EmpireAtWar.Models.Players;
using NUnit.Framework;
using System.Collections.Generic;
using System.Reflection;
using EmpireAtWar.Controllers.Factions;
using EmpireAtWar.Controllers.Game;
using EmpireAtWar.Entities.CaptureSites;
using EmpireAtWar.Models.Factions;
using EmpireAtWar.Models.Reinforcement;
using EmpireAtWar.Services.Battle;
using EmpireAtWar.Services.CaptureSites;
using EmpireAtWar.Services.Player;
using EmpireAtWar.Services.Networking;
using EmpireAtWar.Services.Networking.States;
using EmpireAtWar.Services.Saves;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("GameFlow")]
    public sealed class EliminationOutcomeRuleTests
    {
        private static readonly TeamId HUMAN_TEAM = new TeamId(0);
        private static readonly TeamId ENEMY_TEAM = new TeamId(1);

        [Test]
        public void RejoinedClient_EndsBattleForStationThatFellBeforeItJoined()
        {
            var third = new PlayerId(2);
            var thirdTeam = new TeamId(2);
            var host = new EliminationOutcomeRule();
            host.RestoreObservedBases(new[] { TestPlayers.Human, TestPlayers.Enemy, third });
            var client = new EliminationOutcomeRule();
            var hostState = new BattleVictoryReplicatedState(new ReplicatedStateRegistry(),
                new OnlineSession(true, TestPlayers.Enemy), host);
            var clientState = new BattleVictoryReplicatedState(new ReplicatedStateRegistry(),
                new OnlineSession(false, TestPlayers.Human), client);
            // The human rejoined after the third player's station fell; it saw only the other two alive.
            var players = new List<PlayerBattleState>
            {
                new PlayerBattleState(TestPlayers.Human, HUMAN_TEAM, 0, true, false),
                new PlayerBattleState(TestPlayers.Enemy, ENEMY_TEAM, 0, false, false),
                new PlayerBattleState(third, thirdTeam, 0, false, false)
            };
            client.RestoreObservedBases(new[] { TestPlayers.Human, TestPlayers.Enemy });
            Assert.That(client.Evaluate(BattleVictoryCondition.DestroyOpponentBase, players, HUMAN_TEAM),
                Is.EqualTo(BattleOutcome.None), "Precondition: without the host's record the battle never ends.");

            clientState.Apply(hostState.Capture());

            Assert.That(client.Evaluate(BattleVictoryCondition.DestroyOpponentBase, players, HUMAN_TEAM),
                Is.EqualTo(BattleOutcome.PlayerVictory));
        }

        [Test]
        public void FleetCondition_DoesNotFinishBeforeBaseWasObserved()
        {
            EliminationOutcomeRule model = new EliminationOutcomeRule();

            BattleOutcome outcome = Evaluate(
                model,
                BattleVictoryCondition.DestroyEnemyFleet,
                0,
                0,
                false,
                false,
                false);

            Assert.That(outcome, Is.EqualTo(BattleOutcome.None));
        }

        [Test]
        public void FleetCondition_DoesNotFinishWhileEnemyStationIsAlive()
        {
            EliminationOutcomeRule model = new EliminationOutcomeRule();
            Evaluate(model, BattleVictoryCondition.DestroyEnemyFleet, 2, 2, true, true, false);

            BattleOutcome outcome = Evaluate(
                model,
                BattleVictoryCondition.DestroyEnemyFleet,
                2,
                0,
                true,
                true,
                false);

            Assert.That(outcome, Is.EqualTo(BattleOutcome.None));
        }

        [Test]
        public void FleetCondition_DoesNotFinishWhileEnemyHasPendingReinforcement()
        {
            EliminationOutcomeRule model = new EliminationOutcomeRule();
            Evaluate(model, BattleVictoryCondition.DestroyEnemyFleet, 2, 2, true, true, false);

            BattleOutcome outcome = Evaluate(
                model,
                BattleVictoryCondition.DestroyEnemyFleet,
                2,
                0,
                true,
                false,
                true);

            Assert.That(outcome, Is.EqualTo(BattleOutcome.None));
        }

        [Test]
        public void FleetCondition_ReturnsPlayerVictoryAfterEnemyShipsStationAndReinforcementsAreGone()
        {
            EliminationOutcomeRule model = new EliminationOutcomeRule();
            Evaluate(model, BattleVictoryCondition.DestroyEnemyFleet, 2, 2, true, true, false);

            BattleOutcome outcome = Evaluate(
                model,
                BattleVictoryCondition.DestroyEnemyFleet,
                2,
                0,
                true,
                false,
                false);

            Assert.That(outcome, Is.EqualTo(BattleOutcome.PlayerVictory));
        }

        [Test]
        public void FleetCondition_ReturnsEnemyVictoryAfterPlayerShipsAndStationAreGone()
        {
            EliminationOutcomeRule model = new EliminationOutcomeRule();
            Evaluate(model, BattleVictoryCondition.DestroyEnemyFleet, 2, 2, true, true, false);

            BattleOutcome outcome = Evaluate(
                model,
                BattleVictoryCondition.DestroyEnemyFleet,
                0,
                2,
                false,
                true,
                false);

            Assert.That(outcome, Is.EqualTo(BattleOutcome.EnemyVictory));
        }

        [Test]
        public void BaseCondition_IgnoresFleetCount()
        {
            EliminationOutcomeRule model = new EliminationOutcomeRule();
            Evaluate(model, BattleVictoryCondition.DestroyOpponentBase, 0, 4, true, true, false);

            BattleOutcome outcome = Evaluate(
                model,
                BattleVictoryCondition.DestroyOpponentBase,
                0,
                4,
                true,
                false,
                true);

            Assert.That(outcome, Is.EqualTo(BattleOutcome.PlayerVictory));
        }

        [Test]
        public void TeamGame_FallenPlayerWithLivingAlly_KeepsBattleRunning()
        {
            EliminationOutcomeRule model = new EliminationOutcomeRule();
            model.Evaluate(BattleVictoryCondition.DestroyOpponentBase, TeamStates(true, true, true, true), HUMAN_TEAM);

            BattleOutcome outcome = model.Evaluate(
                BattleVictoryCondition.DestroyOpponentBase, TeamStates(false, true, true, true), HUMAN_TEAM);

            Assert.That(outcome, Is.EqualTo(BattleOutcome.None));
        }

        [Test]
        public void TeamGame_BothEnemiesFallen_ReturnsPlayerVictoryEvenIfHumanFell()
        {
            EliminationOutcomeRule model = new EliminationOutcomeRule();
            model.Evaluate(BattleVictoryCondition.DestroyOpponentBase, TeamStates(true, true, true, true), HUMAN_TEAM);

            BattleOutcome outcome = model.Evaluate(
                BattleVictoryCondition.DestroyOpponentBase, TeamStates(false, false, true, false), HUMAN_TEAM);

            Assert.That(outcome, Is.EqualTo(BattleOutcome.PlayerVictory));
        }

        [Test]
        public void FreeForAll_WinsOnlyAfterEveryOtherTeamFalls()
        {
            EliminationOutcomeRule model = new EliminationOutcomeRule();
            model.Evaluate(BattleVictoryCondition.DestroyOpponentBase, FreeForAllStates(true, true, true), HUMAN_TEAM);

            BattleOutcome afterFirst = model.Evaluate(
                BattleVictoryCondition.DestroyOpponentBase, FreeForAllStates(true, false, true), HUMAN_TEAM);
            BattleOutcome afterSecond = model.Evaluate(
                BattleVictoryCondition.DestroyOpponentBase, FreeForAllStates(true, false, false), HUMAN_TEAM);

            Assert.That(afterFirst, Is.EqualTo(BattleOutcome.None));
            Assert.That(afterSecond, Is.EqualTo(BattleOutcome.PlayerVictory));
        }

        [Test]
        public void EnemyBasesDown_OnlyAfterEveryEnemyStationFalls()
        {
            EliminationOutcomeRule model = new EliminationOutcomeRule();
            model.Evaluate(BattleVictoryCondition.DestroyEnemyFleet, TeamStates(true, true, true, true), HUMAN_TEAM);
            Assert.That(model.AreEnemyBasesDown(HUMAN_TEAM), Is.False);

            model.Evaluate(BattleVictoryCondition.DestroyEnemyFleet, TeamStates(true, false, true, true), HUMAN_TEAM);
            Assert.That(model.AreEnemyBasesDown(HUMAN_TEAM), Is.False, "One enemy station still stands.");

            model.Evaluate(BattleVictoryCondition.DestroyEnemyFleet, TeamStates(true, false, true, false), HUMAN_TEAM);
            Assert.That(model.AreEnemyBasesDown(HUMAN_TEAM), Is.True);
            Assert.That(model.AreEnemyBasesDown(ENEMY_TEAM), Is.False);
        }

        [Test]
        public void EnemyBasesDown_FalseWhenEnemyStationWasNeverSeen()
        {
            EliminationOutcomeRule model = new EliminationOutcomeRule();

            model.Evaluate(BattleVictoryCondition.DestroyEnemyFleet, TeamStates(true, false, true, false), HUMAN_TEAM);

            Assert.That(model.AreEnemyBasesDown(HUMAN_TEAM), Is.False);
        }

        [Test]
        public void FleetCondition_ReserveKeepsPlayerAliveUntilLastUnitIsConsumed()
        {
            ReinforcementModel reserve = new ReinforcementModel(null);
            ShipUnitRequest request = new ShipUnitRequest(new FactionData(), ShipType.Venator);
            PlayerRegistry registry = new PlayerRegistry();
            registry.RegisterReinforcementReserve(TestPlayers.Human, reserve);
            EliminationOutcomeRule model = new EliminationOutcomeRule();
            Evaluate(model, BattleVictoryCondition.DestroyEnemyFleet, 1, 1, true, true, false);
            reserve.AddReinforcement(request);
            reserve.AddReinforcement(request);
            reserve.ConsumeReinforcement(request);
            PlayerBattleState[] states =
            {
                new PlayerBattleState(TestPlayers.Human, HUMAN_TEAM, 0, false,
                    registry.HasPendingReinforcement(TestPlayers.Human)),
                new PlayerBattleState(TestPlayers.Enemy, ENEMY_TEAM, 1, true, false)
            };
            Assert.That(model.Evaluate(BattleVictoryCondition.DestroyEnemyFleet, states, HUMAN_TEAM),
                Is.EqualTo(BattleOutcome.None));
            Assert.That(registry.HasPendingReinforcement(TestPlayers.Enemy), Is.False);
            reserve.ConsumeReinforcement(request);
            Assert.That(registry.HasPendingReinforcement(TestPlayers.Human), Is.False);
            states[0] = new PlayerBattleState(TestPlayers.Human, HUMAN_TEAM, 0, false, false);
            Assert.That(model.Evaluate(BattleVictoryCondition.DestroyEnemyFleet, states, HUMAN_TEAM),
                Is.EqualTo(BattleOutcome.EnemyVictory));
            registry.UnregisterReinforcementReserve(TestPlayers.Human);
            Assert.That(registry.HasPendingReinforcement(TestPlayers.Human), Is.False);
        }

        [TestCase(0)]
        [TestCase(1)]
        public void FleetCondition_ConstructionCountsForHumanAndAi(int ownerIndex)
        {
            PlayerRoster roster = TestPlayers.CreateTeamGame();
            ConstructionSite sites = new ConstructionSite { Owner = new PlayerId(ownerIndex) };
            BattleOutcomeService service = new BattleOutcomeService(null, new ShipService(), new EntityLocator(),
                roster, TestPlayers.CreateLocalPlayer(roster), new PlayerRegistry(), null,
                new EliminationOutcomeRule(), new[] { new ConstructingSitesSurvival(sites) },
                new BattleClock(new SkirmishStateModel()), null);
            typeof(BattleOutcomeService).GetMethod("CollectStates", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(service, null);
            List<PlayerBattleState> states = (List<PlayerBattleState>)typeof(BattleOutcomeService)
                .GetField("_states", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(service);
            Assert.That(states.Find(state => state.Player == sites.Owner).UnitCount, Is.EqualTo(1));
        }

        private sealed class ConstructionSite : ICaptureSite, ICaptureSiteDirectory
        {
            public CaptureSiteKind Kind => CaptureSiteKind.Mining;
            public int PointId => -1;

            public PlayerId Owner { get; set; }
            public CaptureSiteState State => CaptureSiteState.Constructing;
            public SiteFacilityType FacilityType => default;
            public float CaptureProgress => 0f;
            public float ConstructionProgress => 0.5f;
            public Vector3 Center => Vector3.zero;
            public Vector3 FacilityPosition => Center;
            public bool IsRevealed => false;
            public float PointerHitDistance(Ray ray) => float.PositiveInfinity;
            public bool IsOperational => false;
            public event System.Action SitesChanged { add { } remove { } }
            public IReadOnlyList<ICaptureSite> Sites => new[] { this };
            public bool Contains(Vector3 position, float clearance = 0f) => false;
        }

        // Keeps the duel cases readable: the human is team 0, the AI team 1.
        private static BattleOutcome Evaluate(
            EliminationOutcomeRule model,
            BattleVictoryCondition condition,
            int playerShipCount,
            int enemyShipCount,
            bool isPlayerBaseAlive,
            bool isEnemyBaseAlive,
            bool hasEnemyPendingReinforcement)
        {
            return model.Evaluate(condition, new[]
            {
                new PlayerBattleState(TestPlayers.Human, HUMAN_TEAM, playerShipCount, isPlayerBaseAlive, false),
                new PlayerBattleState(TestPlayers.Enemy, ENEMY_TEAM, enemyShipCount, isEnemyBaseAlive,
                    hasEnemyPendingReinforcement)
            }, HUMAN_TEAM);
        }

        private static PlayerBattleState[] TeamStates(bool human, bool enemy, bool ally, bool secondEnemy)
        {
            return new[]
            {
                new PlayerBattleState(TestPlayers.Human, HUMAN_TEAM, 0, human, false),
                new PlayerBattleState(TestPlayers.Enemy, ENEMY_TEAM, 0, enemy, false),
                new PlayerBattleState(TestPlayers.Ally, HUMAN_TEAM, 0, ally, false),
                new PlayerBattleState(TestPlayers.SecondEnemy, ENEMY_TEAM, 0, secondEnemy, false)
            };
        }

        private static PlayerBattleState[] FreeForAllStates(bool human, bool first, bool second)
        {
            return new[]
            {
                new PlayerBattleState(TestPlayers.Human, HUMAN_TEAM, 0, human, false),
                new PlayerBattleState(TestPlayers.Enemy, ENEMY_TEAM, 0, first, false),
                new PlayerBattleState(TestPlayers.Ally, new TeamId(2), 0, second, false)
            };
        }

    }
}
