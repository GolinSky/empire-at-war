using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using System.Linq;
using UnityEditor;
using NUnit.Framework;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("GameFlow")]
    public sealed class SurvivalGameplayTests
    {
        // Sold at the Merchant Space Dock to every faction; no faction's own.
        private static readonly ShipType[] PIRATE_SHIPS =
            { ShipType.InterceptorFrigate, ShipType.IPV1, ShipType.MandalorianKeldabe };

        [Test]
        public void ComposedWaves_FieldEveryUnlockedShipFromTheAttackerRoster_ExceptThePirateShips()
        {
            FactionCatalog catalog = LoadCatalog();
            var composer = new SurvivalWaveComposer(catalog);
            foreach (var faction in catalog.Factions)
            {
                for (int wave = 1; wave <= SurvivalModel.WAVE_COUNT; wave++)
                {
                    var entries = composer.Compose(faction.FactionType, wave);
                    var ships = entries.Where(entry => entry.Unit.IsShip).ToArray();
                    Assert.That(ships.Select(entry => entry.Unit.ShipType), Is.EquivalentTo(faction.Ships
                        .Where(entry => entry.Value.AvailableLevel <= wave && !PIRATE_SHIPS.Contains(entry.Key))
                        .Select(entry => entry.Key)), $"{faction.FactionType}, wave {wave}");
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

        // The dock sells the ships that left the station shop, but waves are spawned, not bought (user 2026-12-22).
        [Test]
        public void ComposedWaves_KeepTheDockShipsOfTheAttackersOwnFaction()
        {
            FactionCatalog catalog = LoadCatalog();
            var composer = new SurvivalWaveComposer(catalog);
            foreach (var faction in catalog.Factions)
            {
                ShipType[] ownDockShips = faction.DockShips.Except(PIRATE_SHIPS).ToArray();
                Assert.That(composer.Compose(faction.FactionType, SurvivalModel.WAVE_COUNT)
                    .Where(entry => entry.Unit.IsShip).Select(entry => entry.Unit.ShipType),
                    Is.SupersetOf(ownDockShips), faction.FactionType.ToString());
            }

            Assert.That(catalog.Factions.Any(faction => faction.DockShips.Except(PIRATE_SHIPS).Any()), Is.True,
                "No faction has a dock ship of its own.");
        }

        // The largest roster of a tier sets every faction's unit total: the pirate ships must not count there either.
        [Test]
        public void ComposedWaves_AreTheSameAsWithoutThePirateShipsInTheRosters()
        {
            FactionCatalog catalog = LoadCatalog();
            FactionCatalog withoutPirates = Object.Instantiate(catalog);
            FactionDefinition[] definitions = catalog.Factions
                .Select(faction => Object.Instantiate(faction)).ToArray();
            try
            {
                var serialized = new SerializedObject(withoutPirates);
                SerializedProperty factions = serialized.FindProperty("factions");
                for (int i = 0; i < definitions.Length; i++)
                {
                    foreach (ShipType ship in PIRATE_SHIPS)
                    {
                        definitions[i].Ships.Remove(ship);
                    }

                    factions.GetArrayElementAtIndex(i).objectReferenceValue = definitions[i];
                }

                serialized.ApplyModifiedPropertiesWithoutUndo();
                Assert.That(catalog.Factions.Any(faction => PIRATE_SHIPS.All(faction.Ships.ContainsKey)), Is.True,
                    "The shipped rosters keep their pirate ships.");
                var expected = new SurvivalWaveComposer(withoutPirates);
                var actual = new SurvivalWaveComposer(catalog);
                foreach (var faction in catalog.Factions)
                {
                    for (int wave = 1; wave <= SurvivalModel.WAVE_COUNT; wave++)
                    {
                        Assert.That(actual.Compose(faction.FactionType, wave).Select(entry => (entry.Unit, entry.Quantity)),
                            Is.EqualTo(expected.Compose(faction.FactionType, wave).Select(entry => (entry.Unit, entry.Quantity))),
                            $"{faction.FactionType}, wave {wave}");
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(withoutPirates);
                foreach (FactionDefinition definition in definitions)
                {
                    Object.DestroyImmediate(definition);
                }
            }
        }

        private static FactionCatalog LoadCatalog() => AssetDatabase.LoadAssetAtPath<FactionCatalog>(
            AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets("t:FactionCatalog").Single()));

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
            SurvivalOutcomeRule rule = new SurvivalOutcomeRule(model, SurvivalPreset.Create(new SurvivalSettings(FactionType.Empire, null, FactionType.Rebellion, MapSize.Small, EnemyAiDifficulty.Medium, false)).Build(),
                new OfflineSession(new PlayerId(0)));
            Assert.That(rule.Evaluate(default, new[] {
                new PlayerBattleState(new PlayerId(0), new TeamId(0), 10, false, false)
            }, new TeamId(0)), Is.EqualTo(BattleOutcome.EnemyVictory));
            model.StartWaveNow();
            model.CompleteWave();
            Assert.That(model.Phase, Is.EqualTo(SurvivalPhase.Lost));
        }
    }
}
