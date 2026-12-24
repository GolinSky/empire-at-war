using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Health;
using System;
using System.IO;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Platform.Assets;
using EmpireAtWar.Platform.Saves;
using EmpireAtWar.Platform.Scenes;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("GameFlow")]
    public sealed class GameFlowTests
    {
        private BattleSession _model;

        [SetUp]
        public void SetUp()
        {
            _model = new BattleSession();
        }

        [Test]
        public void StartGame_WithoutOpposingTeam_RejectsMatchBeforeLoadingScene()
        {
            TrackingSceneService sceneService = new TrackingSceneService();
            GameFlow controller = new GameFlow(model: _model, sceneService: sceneService);
            PlayerSlot[] sameTeam =
            {
                CreateSlot(0, 0, PlayerController.Human),
                CreateSlot(1, 0, PlayerController.Ai)
            };

            Assert.Throws<ArgumentException>(() => controller.StartBattle(SkirmishPreset.Create(
                sameTeam,
                TestPlanets.CORUSCANT,
                MapSize.Small,
                BattleVictoryCondition.DestroyEnemyFleet,
                2000f,
                true,
                BattleRuleset.Standard,
                0, MapSpec.NO_DOCK_LIMIT).Build()));
            Assert.That(sceneService.LoadRequestCount, Is.Zero);
        }

        [Test]
        public void StartGame_TwoVersusTwoMirrorMatch_StoresPlayersAndLoadsBattle()
        {
            TrackingSceneService sceneService = new TrackingSceneService();
            GameFlow controller = new GameFlow(model: _model, sceneService: sceneService);
            PlayerSlot[] players =
            {
                CreateSlot(0, 0, PlayerController.Human),
                CreateSlot(1, 1, PlayerController.Ai),
                CreateSlot(2, 0, PlayerController.Ai),
                CreateSlot(3, 1, PlayerController.Ai)
            };

            controller.StartBattle(SkirmishPreset.Create(
                players,
                TestPlanets.CORUSCANT,
                MapSize.Small,
                BattleVictoryCondition.DestroyEnemyFleet,
                2000f,
                true,
                BattleRuleset.Standard,
                0, MapSpec.NO_DOCK_LIMIT).Build());

            Assert.That(_model.Players, Is.EqualTo(players));
            Assert.That(sceneService.LoadRequestCount, Is.EqualTo(1));
        }

        [Test]
        public void LoadBattle_RebuildsDefinitionAndKeepsSnapshotUntilStartup()
        {
            var scenes = new TrackingSceneService();
            var controller = new GameFlow(scenes, _model);
            var definition = SkirmishPreset.Default();
            var save = BattleSave.Create(
                BattleSaveHeader.Create(GameMode.Skirmish,
                    BattleSaveSlot.Quicksave, DateTime.UtcNow, 456f,
                    GameSpeed.Fast), BattleSetupSave.From(definition),
                CameraPoseSave.Create(Vector3.zero, Quaternion.identity, 600f),
                Array.Empty<UnitSave>(), Array.Empty<StructureSave>());

            controller.LoadBattle(save);
            Assert.That(_model.Battle.Map.Seed, Is.EqualTo(definition.Map.Seed));
            Assert.That(_model.PendingBattleSave, Is.SameAs(save));
            Assert.That(scenes.LoadRequestCount, Is.EqualTo(1));
            controller.StartBattle(definition);
            Assert.That(_model.PendingBattleSave, Is.Null);
            controller.LoadBattle(save);
            controller.ExitGame();
            Assert.That(_model.PendingBattleSave, Is.Null);
        }

        [Test]
        public void LoadBattle_WithIncompatibleSaveContent_ThrowsBeforeMutatingModelOrLoadingScene()
        {
            var scenes = new TrackingSceneService();
            using var assets = new CachedAssetService(new AddressableHandleLoader());
            var mapSettings = AssetDatabase.LoadAssetAtPath<MapGenerationSettings>("Assets/Settings/Data/Models/Map/MapGenerationSettings.asset");
            Assert.That(mapSettings, Is.Not.Null);
            var validator = new BattleSaveValidator(assets, mapSettings);
            var controller = new GameFlow(scenes, _model, validator);
            var definition = SkirmishPreset.Default();
            var badUnit = UnitSave.Create(1L, new PlayerId(0), UnitTypeId.Ship(TestUnits.VENATOR),
                Vector3.zero, Quaternion.identity,
                UnitHealthSave.ForShip(1f, 1f, new[] { 1f }),
                UnitOrderSave.From(new UnitOrderModel()));
            var save = BattleSave.Create(
                BattleSaveHeader.Create(GameMode.Skirmish, BattleSaveSlot.Quicksave, DateTime.UtcNow, 10f,
                    GameSpeed.Normal),
                BattleSetupSave.From(definition),
                CameraPoseSave.Create(Vector3.zero, Quaternion.identity, 600f),
                new[] { badUnit }, Array.Empty<StructureSave>());

            Assert.Throws<InvalidDataException>(() => controller.LoadBattle(save));
            Assert.That(_model.PendingBattleSave, Is.Null);
            Assert.That(scenes.LoadRequestCount, Is.Zero);
        }

        // Every slot plays the same faction: mirror matches are allowed now that stations are keyed by player.
        private static PlayerSlot CreateSlot(int index, int team, PlayerController controller)
        {
            return new PlayerSlot(new PlayerId(index), new TeamId(team), TestFactions.REPUBLIC, controller,
                EnemyAiDifficulty.Medium, index);
        }

        private sealed class TrackingSceneService : ISceneService
        {
            public event Action<SceneType> OnSceneActivation;

            public SceneType TargetScene => default;
            public bool IsSceneLoaded => false;
            public int LoadRequestCount { get; private set; }

            public void LoadScene(SceneType sceneType)
            {
                LoadRequestCount++;
            }

            public void ActivateScene()
            {
                OnSceneActivation?.Invoke(TargetScene);
            }
        }
    }
}
