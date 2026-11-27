using EmpireAtWar.Entities.Game;
using EmpireAtWar.Entities.EnemyFaction.Models;
using EmpireAtWar.Entities.Map;
using EmpireAtWar.Models.Players;
using EmpireAtWar.Models.Factions;
using System.Linq;
using UnityEditor;
using NUnit.Framework;
using EmpireAtWar.Components.Ship.Movement;
using EmpireAtWar.Services.IdGeneration;
using EmpireAtWar.Services.Battle;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("GameFlow")]
    public sealed class SurvivalGameplayTests
    {
        [Test]
        public void ComposedWaves_FieldEveryUnlockedShipFromTheAttackerRoster()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<FactionCatalog>(AssetDatabase.GUIDToAssetPath(
                AssetDatabase.FindAssets("t:FactionCatalog").Single()));
            var composer = new SurvivalWaveComposer(catalog);
            foreach (var faction in catalog.Factions)
            {
                for (int wave = 1; wave <= SurvivalModel.WAVE_COUNT; wave++)
                {
                    var entries = composer.Compose(faction.FactionType, wave);
                    var ships = entries.Where(entry => entry.Unit.IsShip).ToArray();
                    Assert.That(ships.Select(entry => entry.Unit.ShipType), Is.EquivalentTo(faction.Ships
                        .Where(entry => entry.Value.AvailableLevel <= wave).Select(entry => entry.Key)),
                        $"{faction.FactionType}, wave {wave}");
                    Assert.That(entries.All(entry => entry.Quantity > 0), Is.True);
                    foreach (var ship in ships.Where(entry => faction.Ships[entry.Unit.ShipType].IsUnique))
                        Assert.That(ship.Quantity, Is.EqualTo(1), ship.Unit.ToString());
                    foreach (var squadron in entries.Where(entry => entry.Unit.IsSquadron))
                    {
                        var data = faction.Squadrons[squadron.Unit.SquadronType];
                        Assert.That(data.AvailableLevel, Is.LessThanOrEqualTo(wave), squadron.Unit.ToString());
                        Assert.That(data.IsUnique, Is.False, squadron.Unit.ToString());
                    }
                    Assert.That(composer.GetSpawnGroupCount(wave), Is.InRange(1, wave));
                }
            }
        }

        [Test]
        public void FiveWaves_UsePreparationThenWin()
        {
            SurvivalModel model = new SurvivalModel();
            model.Advance(119);
            Assert.That(model.Phase, Is.EqualTo(SurvivalPhase.Preparation));
            model.Advance(1);
            for (int wave = 1; wave <= 5; wave++)
            {
                Assert.That(model.WaveIndex, Is.EqualTo(wave));
                Assert.That(model.Phase, Is.EqualTo(SurvivalPhase.WaveActive));
                model.CompleteWave();
                if (wave == 5) break;
                Assert.That(model.PreparationTimeLeft, Is.EqualTo(60));
                model.StartWaveNow();
            }
            Assert.That(model.Phase, Is.EqualTo(SurvivalPhase.Won));
        }

        [Test]
        public void StationLossDuringPreparation_EndsSurvival()
        {
            SurvivalModel model = new SurvivalModel();
            SurvivalOutcomeRule rule = new SurvivalOutcomeRule(model, SurvivalPreset.Create(new SurvivalSettings(FactionType.Empire, null, FactionType.Rebellion, MapSize.Small, EnemyAiDifficulty.Medium, false)).Build());
            Assert.That(rule.Evaluate(default, new[] {
                new PlayerBattleState(new PlayerId(0), new TeamId(0), 10, false, false)
            }, new TeamId(0)), Is.EqualTo(BattleOutcome.EnemyVictory));
            model.StartWaveNow();
            model.CompleteWave();
            Assert.That(model.Phase, Is.EqualTo(SurvivalPhase.Lost));
        }
    }
}
