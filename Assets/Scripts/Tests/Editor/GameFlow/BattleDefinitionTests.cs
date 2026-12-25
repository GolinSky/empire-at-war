using System;
using SurvivalModel = EmpireAtWar.Ui.Menu.Survival.SurvivalModel;
using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Composition;
using EmpireAtWar.Ui.Menu.Skirmish;
using EmpireAtWar.Ui.Menu.Survival;
using NUnit.Framework;

namespace EmpireAtWar.Tests.Editor
{
    [Category("GameFlow")]
    public sealed class BattleDefinitionTests
    {
        [Test]
        public void Skirmish_DefaultPreservesAllFeaturesAndStationOwners()
        {
            BattleDefinition battle = SkirmishPreset.Default(TestGameDefaults.Load());
            Assert.That(battle.Features, Is.EqualTo(BattleFeatures.All));
            Assert.That(battle.Map.Type, Is.EqualTo(MapType.Full));
            Assert.That(battle.IsPlayerMatch, Is.True);
            Assert.That(battle.Players.Select(player => player.Role),
                Is.EqualTo(new[] { PlayerRole.Human, PlayerRole.AiOpponent }));
            Assert.That(battle.Players.All(player => player.OwnsStation), Is.True);
        }

        [Test]
        public void Skirmish_ToggleOverridesPresetWithoutChangingOtherFeatures()
        {
            SkirmishModel model = new SkirmishModel(TestStartingMoney.Default, TestGameDefaults.Load());
            model.SelectSuperWeapons(false);
            Assert.That(model.CreateBattle().Features, Is.EqualTo(BattleFeatures.All & ~BattleFeatures.SuperWeapons));
            model.SelectSuperWeapons(true);
            Assert.That(model.CreateBattle().Features, Is.EqualTo(BattleFeatures.All));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Survival_SetupHasRestrictedWaveAttackerAndOptionalHostedAlly(bool ally)
        {
            SurvivalModel model = new SurvivalModel(TestGameDefaults.Load());
            if (ally) model.SelectAlly(TestFactions.EMPIRE);
            model.SelectSuperWeapons(false);
            BattleDefinition battle = model.CreateBattle();
            Assert.That(battle.Players.Count, Is.EqualTo(ally ? 3 : 2));
            Assert.That(battle.Survival.SuperWeapons, Is.False);
            Assert.That(battle.Players.Count(player => player.OwnsStation), Is.EqualTo(1));
            BattlePlayer attacker = battle.Players.Last();
            Assert.That(attacker.Role, Is.EqualTo(PlayerRole.WaveAttacker));
            Assert.That(attacker.Features, Is.EqualTo(BattleFeatures.None));
            Assert.That(attacker.CanProduce || attacker.CanResearch, Is.False);
        }

        [TestCase(PlayerRole.WaveAttacker)]
        [TestCase(PlayerRole.SimulationSide)]
        public void StationlessCombatRoles_CannotEnableProductionEconomyOrSuperWeapons(PlayerRole role)
        {
            BattlePlayer player = new BattlePlayer(SkirmishPreset.Default(TestGameDefaults.Load()).Slots[1], role, BattleFeatures.All);
            Assert.That(player.OwnsStation || player.CanProduce || player.CanResearch, Is.False);
            Assert.That(player.Features & (BattleFeatures.SuperWeapons | BattleFeatures.Economy), Is.EqualTo(BattleFeatures.None));
        }

        [Test]
        public void Builder_CopiesPlayerList()
        {
            var builder = SkirmishPreset.Create(SkirmishPreset.Default(TestGameDefaults.Load()).Slots,
                TestPlanets.CORUSCANT, MapSize.Small,
                BattleVictoryCondition.DestroyEnemyFleet, 1000, true, BattleRuleset.Standard, 0, MapSpec.NO_DOCK_LIMIT);
            BattleDefinition definition = builder.Build();
            builder.Players.Clear();
            Assert.That(definition.Players.Count, Is.EqualTo(2));
        }

        [Test]
        public void DisabledSuperWeapons_FactoryRejectsRequests()
        {
            UnitRequestFactory factory = new UnitRequestFactory(false);
            Assert.Throws<InvalidOperationException>(() => factory.ConstructUnitRequest(null, TestSuperWeapons.ION_CANNON));
        }

        [TestCase(BattleFeatures.None, 0)]
        [TestCase(BattleFeatures.SuperWeapons, 1)]
        [TestCase(BattleFeatures.Economy | BattleFeatures.Fog, 2)]
        [TestCase(BattleFeatures.All, 4)]
        public void Modules_SelectOnlyEnabledFeatures(BattleFeatures features, int count)
        {
            var preset = SkirmishPreset.Default(TestGameDefaults.Load());
            var definition = new BattleDefinition(preset.Mode, preset.Map, preset.Players, features,
                preset.VictoryCondition, preset.StartingMoney);
            var modules = new BattleModules(definition, new SuperWeaponsModule(null), new EconomyModule(null),
                new CaptureSitesModule(null, null), new FogModule(null));
            Assert.That(modules.Enabled.Count, Is.EqualTo(count));
        }

        [Test]
        public void Definition_LimitsPlayerFeaturesToBattleFeatures()
        {
            var preset = SkirmishPreset.Default(TestGameDefaults.Load());
            var definition = new BattleDefinition(preset.Mode, preset.Map, preset.Players, BattleFeatures.Fog,
                preset.VictoryCondition, preset.StartingMoney);
            Assert.That(definition.Players.Select(player => player.Features),
                Is.All.EqualTo(BattleFeatures.Fog));
            Assert.That(definition.Players[0].Has(BattleFeatures.SuperWeapons), Is.False);
        }

        [Test]
        public void LimitedTo_RemovesTheFeatureFromTheBattleAndItsPlayers_AndKeepsTheRest()
        {
            BattleDefinition battle = new SurvivalModel(TestGameDefaults.Load()).CreateBattle();
            BattleDefinition limited = battle.LimitedTo(BattleFeatures.All & ~BattleFeatures.Research);

            Assert.That(battle.HasFeature(BattleFeatures.Research), Is.True);
            Assert.That(limited.Features, Is.EqualTo(battle.Features & ~BattleFeatures.Research));
            Assert.That(limited.Players.Any(player => player.Has(BattleFeatures.Research)), Is.False);
            Assert.That(limited.Players.Select(player => player.Role), Is.EqualTo(battle.Players.Select(player => player.Role)));
            Assert.That(limited.Map, Is.SameAs(battle.Map));
            Assert.That(limited.Survival, Is.SameAs(battle.Survival));
            Assert.That(limited.LimitedTo(BattleFeatures.All), Is.SameAs(limited));
        }

        [TestCase(BattleFeatures.None, true)]
        [TestCase(BattleFeatures.CaptureSites, false)]
        [TestCase(BattleFeatures.MiningSites, false)]
        [TestCase(BattleFeatures.DefendPlatforms, false)]
        [TestCase(BattleFeatures.Research, true)]
        public void HasCaptureSites_NeedsTheStructuresPlayersBuildOnThem(BattleFeatures removed, bool expected)
        {
            Assert.That(SkirmishPreset.Default(TestGameDefaults.Load()).LimitedTo(BattleFeatures.All & ~removed).HasCaptureSites, Is.EqualTo(expected));
        }

        [Test]
        public void RoleAndControllerMismatch_IsRejected()
        {
            var preset = SkirmishPreset.Default(TestGameDefaults.Load());
            var players = new[] { new BattlePlayer(preset.Slots[0], PlayerRole.AiOpponent, BattleFeatures.All), preset.Players[1] };
            var definition = new BattleDefinition(preset.Mode, preset.Map, players, preset.Features,
                preset.VictoryCondition, preset.StartingMoney);
            Assert.Throws<ArgumentException>(() => BattleDefinitionRules.Validate(definition));
        }
    }
}
