using EmpireAtWar.Ui.Menu.Skirmish;
using System;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Platform.Networking;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    [Category("GameFlow")]
    public sealed class MatchSessionTests
    {
        private static PlayerSlot[] TwoHumans() => new[]
        {
            new PlayerSlot(new PlayerId(0), new TeamId(0), TestFactions.REPUBLIC, PlayerController.Human, EnemyAiDifficulty.Medium, 0),
            new PlayerSlot(new PlayerId(1), new TeamId(1), TestFactions.SEPARATIST, PlayerController.Human, EnemyAiDifficulty.Medium, 1)
        };

        private static PlayerSlot[] TwoAis() => new[]
        {
            new PlayerSlot(new PlayerId(0), new TeamId(0), TestFactions.REPUBLIC, PlayerController.Ai, EnemyAiDifficulty.Medium, 0),
            new PlayerSlot(new PlayerId(1), new TeamId(1), TestFactions.SEPARATIST, PlayerController.Ai, EnemyAiDifficulty.Medium, 1)
        };

        [Test]
        public void LineupRules_AllowsSeveralHumansOrNone()
        {
            Assert.DoesNotThrow(() => LineupRules.Validate(TwoHumans()));
            // No human: an offline skirmish the local player only spectates.
            Assert.DoesNotThrow(() => LineupRules.Validate(TwoAis()));
        }

        [Test]
        public void SpectatedSkirmish_HasNoHumansAndIsMarkedSpectated()
        {
            BattleDefinition spectated = SkirmishPreset.Create(TwoAis(), TestPlanets.CORUSCANT, MapSize.Small,
                BattleVictoryCondition.DestroyEnemyFleet, 1000f, true, BattleRuleset.Standard, 1, MapSpec.NO_DOCK_LIMIT).Build();

            Assert.That(spectated.Humans, Is.Empty);
            Assert.That(spectated.IsSpectated, Is.True);
            Assert.That(spectated.IsPlayerMatch, Is.True);
            Assert.That(SkirmishPreset.Default(TestGameDefaults.Load()).IsSpectated, Is.False);
        }

        [Test]
        public void SpectatorLocalPlayer_OwnsNothing_AndSeesEveryOwnerAsEnemy()
        {
            PlayerRoster roster = new PlayerRoster(TwoAis());
            SpectatorLocalPlayer spectator = new SpectatorLocalPlayer(roster);

            Assert.That(spectator.Id, Is.EqualTo(PlayerId.None));
            Assert.That(spectator.Slot, Is.SameAs(roster.Players[0]));
            foreach (PlayerSlot slot in roster.Players)
            {
                Assert.That(spectator.IsLocal(slot.Id), Is.False);
                Assert.That(spectator.IsFriendly(slot.Id), Is.False);
                Assert.That(spectator.IsHostile(slot.Id), Is.True);
                Assert.That(spectator.GetRelation(slot.Id), Is.EqualTo(OwnerRelation.Enemy));
            }

            Assert.That(spectator.IsHostile(PlayerId.None), Is.False);
            Assert.That(spectator.GetRelation(PlayerId.None), Is.EqualTo(OwnerRelation.Neutral));
        }

        [Test]
        public void SpectatorFogLift_LiftsFogForTheSpectatorOnly()
        {
            PlayerRoster roster = new PlayerRoster(TwoAis());
            VisionService vision = new VisionService(roster, true, () => 0f);

            new SpectatorFogLift(vision).Initialize();

            Assert.That(vision.IsFogLifted(PlayerId.None), Is.True);
            Assert.That(vision.IsFogLifted(new PlayerId(0)), Is.False);
            Assert.That(vision.IsFogLifted(new PlayerId(1)), Is.False);
        }

        [Test]
        public void SpectatorOutcomeRule_LastTeamStanding_TracksTeamsButKeepsTheBattleRunning()
        {
            EliminationOutcomeRule elimination = new EliminationOutcomeRule();
            SpectatorOutcomeRule rule = new SpectatorOutcomeRule(elimination);
            PlayerBattleState[] alive =
            {
                new PlayerBattleState(new PlayerId(0), new TeamId(0), 1, true, false),
                new PlayerBattleState(new PlayerId(1), new TeamId(1), 1, true, false)
            };
            PlayerBattleState[] secondFell =
            {
                new PlayerBattleState(new PlayerId(0), new TeamId(0), 1, true, false),
                new PlayerBattleState(new PlayerId(1), new TeamId(1), 0, false, false)
            };

            Assert.That(rule.Evaluate(BattleVictoryCondition.DestroyOpponentBase, alive, new TeamId(1)),
                Is.EqualTo(BattleOutcome.None));
            Assert.That(rule.Evaluate(BattleVictoryCondition.DestroyOpponentBase, secondFell, new TeamId(1)),
                Is.EqualTo(BattleOutcome.None));
            Assert.That(elimination.SurvivingTeams, Is.EquivalentTo(new[] { new TeamId(0) }));
            Assert.That(elimination.AreEnemyBasesDown(new TeamId(0)), Is.True);
        }

        [Test]
        public void OfflineSession_RequiresExactlyOneHuman()
        {
            Assert.Throws<InvalidOperationException>(() => OfflineSession.ForHuman(new PlayerRoster(TwoHumans())));
            OfflineSession session = OfflineSession.ForHuman(TestPlayers.CreateDuel());
            Assert.That(session.LocalPlayerId, Is.EqualTo(TestPlayers.Human));
            Assert.That(session.IsAuthority && !session.IsOnline, Is.True);
        }

        [Test]
        [Category("Networking")]
        public void OnlineLocalSlot_OutsideBattle_ReturnsFalseAndNoPlayer()
        {
            IOnlineLocalSlot online = new OnlineMatchService(null, new OnlineRecoveryProgress(), new SteamPlatform(apiEnabled: false), new SkirmishLobbySetup(TestStartingMoney.Default, TestGameDefaults.Load()), TestGameDefaults.Load());

            Assert.That(online.TryGetLocalSlot(out PlayerId player), Is.False);
            Assert.That(player, Is.EqualTo(PlayerId.None));
        }

        [Test]
        public void LocalPlayer_TakesItsSlotFromTheSession()
        {
            PlayerRoster roster = new PlayerRoster(TwoHumans());
            LocalPlayer second = new LocalPlayer(roster, new OfflineSession(new PlayerId(1)));

            Assert.That(second.Id, Is.EqualTo(new PlayerId(1)));
            Assert.That(second.IsLocal(new PlayerId(0)), Is.False);
            Assert.That(second.IsHostile(new PlayerId(0)), Is.True);
        }

        [Test]
        public void BattleDefinition_ListsEveryHuman()
        {
            BattleDefinition battle = SkirmishPreset.Create(TwoHumans(), TestPlanets.CORUSCANT, MapSize.Small,
                BattleVictoryCondition.DestroyEnemyFleet, 1000f, true, BattleRuleset.Standard, 1, MapSpec.NO_DOCK_LIMIT).Build();

            Assert.That(battle.Humans, Has.Count.EqualTo(2));
            Assert.That(battle.GetProductionHost(battle.Players[1]), Is.SameAs(battle.Players[1]));
        }

        [Test]
        public void AiAllyWithoutHumanHost_IsRejected()
        {
            BattleDefinitionBuilder builder = SurvivalPreset.Create(new SurvivalSettings(TestFactions.REPUBLIC, null,
                TestFactions.SEPARATIST, MapSize.Small, EnemyAiDifficulty.Medium, true), TestPlanets.CORUSCANT);
            BattlePlayer attacker = builder.Players[1];
            builder.Players[1] = new BattlePlayer(new PlayerSlot(new PlayerId(1), new TeamId(0), TestFactions.REPUBLIC,
                PlayerController.Ai, EnemyAiDifficulty.Medium, 1), PlayerRole.AiAlly, BattleFeatures.All);
            builder.Players.Add(new BattlePlayer(new PlayerSlot(new PlayerId(2), attacker.Slot.Team, attacker.Slot.Faction,
                PlayerController.Ai, EnemyAiDifficulty.Medium, 2), PlayerRole.WaveAttacker, BattleFeatures.None));

            Assert.Throws<ArgumentException>(() => builder.Build());
        }

        [Test]
        public void VictoryModel_TeamsAreDecidedOnce_AndEachViewerGetsItsOwnOutcome()
        {
            EliminationOutcomeRule model = new EliminationOutcomeRule();
            PlayerBattleState[] alive =
            {
                new PlayerBattleState(new PlayerId(0), new TeamId(0), 1, true, false),
                new PlayerBattleState(new PlayerId(1), new TeamId(1), 1, true, false)
            };
            model.EvaluateTeams(BattleVictoryCondition.DestroyOpponentBase, alive);
            PlayerBattleState[] secondFell =
            {
                new PlayerBattleState(new PlayerId(0), new TeamId(0), 1, true, false),
                new PlayerBattleState(new PlayerId(1), new TeamId(1), 1, false, false)
            };

            Assert.That(model.EvaluateTeams(BattleVictoryCondition.DestroyOpponentBase, secondFell),
                Is.EquivalentTo(new[] { new TeamId(0) }));
            Assert.That(model.OutcomeFor(new TeamId(0)), Is.EqualTo(BattleOutcome.PlayerVictory));
            Assert.That(model.OutcomeFor(new TeamId(1)), Is.EqualTo(BattleOutcome.EnemyVictory));
        }
    }
}
