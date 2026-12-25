using EmpireAtWar.Battle.Entities.Structures;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.IO;
using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Game.Saves;
using EmpireAtWar.Platform.Assets;
using EmpireAtWar.Platform.Camera;
using EmpireAtWar.Platform.Camera.Cinematic;
using EmpireAtWar.Platform.Saves;
using EmpireAtWar.Ui.Menu.Skirmish;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using SurvivalSetupModel = EmpireAtWar.Ui.Menu.Survival.SurvivalModel;
using ShipEntity = EmpireAtWar.Battle.Entities.Ships.Ship;

namespace EmpireAtWar.Tests.Editor
{
    [Category("GameFlow")]
    public sealed class BattleSaveServiceTests
    {
        private GameObject _cameraObject;
        private FakeCamera _camera;
        private FakeCinematic _cinematic;
        private SkirmishStateModel _state;
        private string _directory;
        private JsonBattleSaveRepository _repository;

        [SetUp]
        public void SetUp()
        {
            _cameraObject = new GameObject(nameof(BattleSaveServiceTests));
            _cameraObject.transform.SetPositionAndRotation(new Vector3(-120f, 600f, 75f), Quaternion.Euler(60f, -35f, 0f));
            _camera = new FakeCamera(_cameraObject.transform, 540f);
            _cinematic = new FakeCinematic();
            _state = new SkirmishStateModel();
            _directory = Path.Combine(Path.GetTempPath(), "BattleSaveServiceTests_" + Guid.NewGuid().ToString("N"));
            _repository = new JsonBattleSaveRepository(_directory);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_cameraObject);
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }

        [TestCase(BattleState.Running)]
        [TestCase(BattleState.Paused)]
        public void Capture_RunningOrPausedBattle_RecordsHeaderSetupAndCamera(BattleState state)
        {
            BattleDefinition battle = new SkirmishModel(TestStartingMoney.Default, TestGameDefaults.Load()).CreateBattle();
            _state.SetState(state);
            _state.SetSpeed(GameSpeed.Fast);
            BattleSaveService service = CreateService(battle);

            BattleSave save = service.Capture(BattleSaveSlot.Quicksave);

            Assert.That(save.Header.Mode, Is.EqualTo(GameMode.Skirmish));
            Assert.That(save.Header.Slot, Is.SameAs(BattleSaveSlot.Quicksave));
            Assert.That(save.Header.GameSpeed, Is.EqualTo(GameSpeed.Fast));
            Assert.That(save.Header.BattleTime, Is.Zero);
            Assert.That(save.Header.SavedAtUtc, Is.EqualTo(DateTime.UtcNow).Within(TimeSpan.FromMinutes(1)));
            Assert.That(save.Camera.Position, Is.EqualTo(_cameraObject.transform.position));
            Assert.That(save.Camera.Rotation, Is.EqualTo(_cameraObject.transform.rotation));
            Assert.That(save.Camera.ZoomTargetHeight, Is.EqualTo(540f));
            Assert.That(save.Setup.Rebuild(TestPlanets.CORUSCANT).Map.Seed, Is.EqualTo(battle.Map.Seed));
        }

        [Test]
        public void Capture_DuringCinematic_RecordsTheGameplayPoseItReturnsTo()
        {
            _state.SetState(BattleState.Running);
            _cinematic.IsActive = true;
            _cinematic.Position = new Vector3(40f, 450f, -10f);
            _cinematic.Rotation = Quaternion.Euler(55f, 20f, 0f);

            BattleSave save = CreateService(SkirmishPreset.Default(TestGameDefaults.Load())).Capture(BattleSaveSlot.Autosave);

            Assert.That(save.Camera.Position, Is.EqualTo(_cinematic.Position));
            Assert.That(save.Camera.Rotation, Is.EqualTo(_cinematic.Rotation));
            Assert.That(save.Camera.ZoomTargetHeight, Is.EqualTo(450f));
        }

        [Test]
        public void Capture_ThroughRepository_LoadsBackSameCameraAndSetup()
        {
            BattleDefinition battle = new SurvivalSetupModel(TestGameDefaults.Load()).CreateBattle();
            _state.SetState(BattleState.Running);
            _repository.Save(CreateService(battle).Capture(BattleSaveSlot.Named("Wave 3")));

            BattleSave loaded = _repository.Load(GameMode.Survival, BattleSaveSlot.Named("Wave 3"));

            Assert.That(loaded.Camera.Position, Is.EqualTo(_cameraObject.transform.position));
            Assert.That(Quaternion.Angle(loaded.Camera.Rotation, _cameraObject.transform.rotation), Is.LessThan(0.01f));
            Assert.That(loaded.Camera.ZoomTargetHeight, Is.EqualTo(540f));
            Assert.That(loaded.Setup.Rebuild(TestPlanets.CORUSCANT).Survival.EnemyFaction, Is.EqualTo(battle.Survival.EnemyFaction));
        }

        [TestCase(BattleState.NotInitialized)]
        [TestCase(BattleState.Loading)]
        [TestCase(BattleState.Ended)]
        public void Capture_LoadingOrEndedBattle_IsRefused(BattleState state)
        {
            _state.SetState(state);
            BattleSaveService service = CreateService(SkirmishPreset.Default(TestGameDefaults.Load()));

            Assert.That(service.CanSave, Is.False);
            Assert.Throws<InvalidOperationException>(() => service.Capture(BattleSaveSlot.Quicksave));
        }

        [Test]
        public void Capture_Simulation_IsRefused()
        {
            SimulationFleetEntry[] fleet = { new SimulationFleetEntry(UnitTypeId.Ship(TestUnits.VENATOR), 1) };
            BattleDefinition battle = SimulationPreset.Create(new SimulationSetup(TestFactions.EMPIRE,
                TestFactions.REBELLION, fleet, fleet, 1000f, 60f, false), TestPlanets.CORUSCANT).Build();
            _state.SetState(BattleState.Running);
            BattleSaveService service = CreateService(battle);

            Assert.That(service.CanSave, Is.False);
            InvalidOperationException error = Assert.Throws<InvalidOperationException>(
                () => service.Capture(BattleSaveSlot.Quicksave));
            Assert.That(error.Message, Does.Contain("Simulation"));
        }

        [TestCase(BattleState.Loading)]
        [TestCase(BattleState.Paused)]
        [TestCase(BattleState.Ended)]
        public void Clock_StandsStillUnlessRunning(BattleState state)
        {
            _state.SetState(state);
            BattleClock clock = new BattleClock(_state);

            clock.Tick();

            Assert.That(clock.Elapsed, Is.Zero);
        }

        [Test]
        public void RestoreStep_ConsumesSaveAfterRestoringClockSpeedAndCamera()
        {
            var game = new BattleSession();
            {
                _state.SetState(BattleState.Running);
                _state.SetSpeed(GameSpeed.Fast);
                var clock = new BattleClock(_state);
                clock.Restore(723f);
                var units = new UnitSaveService(new EntityLocator(), new PlayerFactoryLookup(), null);
                var service = new BattleSaveService(SkirmishPreset.Default(TestGameDefaults.Load()), _state, _camera,
                    _cinematic, clock, _repository, units, Array.Empty<IBattleSaveSource>());
                game.PendingBattleSave = BattleSave.FromJson(service.Capture(BattleSaveSlot.Quicksave).ToJson());
                clock.Restore(0f);
                _state.SetSpeed(GameSpeed.Normal);
                _cameraObject.transform.position = Vector3.zero;
                var restore = new BattleRestoreStep(game, new BattleRestorer(units, Array.Empty<IBattleSaveSource>()),
                    clock, _state, _camera);

                Assert.That(restore.TryRestore(), Is.True);
                Assert.That(clock.Elapsed, Is.EqualTo(723f));
                Assert.That(_state.Speed, Is.EqualTo(GameSpeed.Fast));
                Assert.That(_camera.CameraPosition, Is.EqualTo(new Vector3(-120f, 600f, 75f)));
                Assert.That(_camera.RestoredZoom, Is.EqualTo(540f));
                Assert.That(game.PendingBattleSave, Is.Null);
                Assert.That(restore.TryRestore(), Is.False);
            }
        }

        [Test]
        public void RestoreStep_WhenRestorerThrows_ClearsPendingSaveAndRecordsPendingLoadError()
        {
            var game = new BattleSession();
            {
                _state.SetState(BattleState.Running);
                var clock = new BattleClock(_state);
                var units = new UnitSaveService(new EntityLocator(), new PlayerFactoryLookup(), null);
                var service = new BattleSaveService(SkirmishPreset.Default(TestGameDefaults.Load()), _state, _camera,
                    _cinematic, clock, _repository, units, Array.Empty<IBattleSaveSource>());
                game.PendingBattleSave = service.Capture(BattleSaveSlot.Quicksave);
                var restore = new BattleRestoreStep(game,
                    new BattleRestorer(units, new IBattleSaveSource[] { new ThrowingSaveSource() }),
                    clock, _state, _camera);

                Assert.Throws<InvalidOperationException>(() => restore.TryRestore());
                Assert.That(game.PendingBattleSave, Is.Null);
                Assert.That(game.PendingLoadError, Does.StartWith("Load failed:").And.Contain("Simulated restore failure"));
            }
        }

        [Test]
        public void Validator_RejectsMismatchedCountsMissingReferencesAndInvalidEnums()
        {
            using var assets = new CachedAssetService(new AddressableHandleLoader());
            var mapSettings = AssetDatabase.LoadAssetAtPath<MapGenerationSettings>("Assets/Settings/Data/Models/Map/MapGenerationSettings.asset");
            Assert.That(mapSettings, Is.Not.Null);
            var validator = new BattleSaveValidator(assets, TestSaveMigrations.Load(), mapSettings);
            BattleDefinition definition = SkirmishPreset.Default(TestGameDefaults.Load());
            var header = BattleSaveHeader.Create(GameMode.Skirmish, BattleSaveSlot.Quicksave, DateTime.UtcNow, 10f, GameSpeed.Normal);
            var setup = BattleSetupSave.From(definition);
            var camera = CameraPoseSave.Create(Vector3.zero, Quaternion.identity, 500f);

            var wrongCaptureSites = BattleSave.Create(header, setup, camera,
                Array.Empty<UnitSave>(), Array.Empty<StructureSave>());
            wrongCaptureSites.CaptureSites = new[]
            {
                CaptureSiteSave.Create(PlayerId.None, CaptureSiteState.Neutral, PlayerId.None, 0f, SiteFacilityType.Mining, 0f, 0L)
            };
            Assert.Throws<InvalidDataException>(() => validator.Validate(wrongCaptureSites, definition));

            var oldMapSave = BattleSave.Create(header, setup, camera,
                Array.Empty<UnitSave>(), Array.Empty<StructureSave>());
            // The previous map layout had three mines plus three satellites per mining point.
            int oldCount = definition.Map.Size switch
            {
                MapSize.Small => 38,
                MapSize.Medium => 50,
                MapSize.Large => 76,
                _ => throw new ArgumentOutOfRangeException()
            };
            oldMapSave.CaptureSites = new CaptureSiteSave[oldCount];
            oldMapSave.ReinforcementZones = CreateDefaultReinforcementZones(mapSettings, definition);
            Assert.That(Assert.Throws<InvalidDataException>(() => validator.Validate(oldMapSave, definition)).Message,
                Does.Contain("capture sites; the map has"));

            var missingFacilitySave = BattleSave.Create(header, setup, camera,
                Array.Empty<UnitSave>(), Array.Empty<StructureSave>());
            missingFacilitySave.CaptureSites = CreateDefaultCaptureSites(mapSettings, definition);
            missingFacilitySave.CaptureSites[0] = CaptureSiteSave.Create(new PlayerId(0),
                CaptureSiteState.Operational, PlayerId.None, 0f, SiteFacilityType.Mining, 0f, 999L);
            missingFacilitySave.ReinforcementZones = CreateDefaultReinforcementZones(mapSettings, definition);
            Assert.That(Assert.Throws<InvalidDataException>(() => validator.Validate(missingFacilitySave, definition)).Message,
                Does.Contain("facility 999 is missing"));

            var badPlayer = PlayerSave.Create(new PlayerId(0));
            badPlayer.Research = new[] { ResearchSave.Create(TestResearch.INCREASED_PRODUCTION, -1) };
            var badPlayerSave = BattleSave.Create(header, setup, camera,
                Array.Empty<UnitSave>(), Array.Empty<StructureSave>());
            badPlayerSave.CaptureSites = CreateDefaultCaptureSites(mapSettings, definition);
            badPlayerSave.ReinforcementZones = CreateDefaultReinforcementZones(mapSettings, definition);
            badPlayerSave.Players = new[] { badPlayer };
            Assert.That(Assert.Throws<InvalidDataException>(() => validator.Validate(badPlayerSave, definition)).Message,
                Does.Contain("Saved research"));
            badPlayer.Research = new[] { ResearchSave.Create((ResearchType)int.MaxValue, 1) };
            Assert.That(Assert.Throws<InvalidDataException>(() => validator.Validate(badPlayerSave, definition)).Message,
                Does.Contain("Saved research"));
        }

        [Test]
        public void Validator_ClassicSaveWithABannedShip_IsRejected()
        {
            using var assets = new CachedAssetService(new AddressableHandleLoader());
            BattleDefinition standard = CreateBattle(BattleRuleset.Standard, true);
            BattleDefinition classic = CreateBattle(BattleRuleset.Classic, true);
            PlayerSlot human = classic.Slots[0];
            BattleRules rules = assets.Load<BattleRulesCatalog>(nameof(BattleRulesCatalog)).Get(BattleRuleset.Classic);
            UnitCatalog units = assets.Load<UnitCatalog>(nameof(UnitCatalog));
            KeyValuePair<ShipType, FactionData> banned = assets.Load<FactionCatalog>(nameof(FactionCatalog))
                .Get(human.Faction).Ships
                .First(entry => !rules.Allows(assets.Load<ShipData>(units.GetShip(entry.Key).Data.AssetGUID).ShipClass));
            var validator = new BattleSaveValidator(assets, TestSaveMigrations.Load());
            var order = new ShipUnitRequest(banned.Value, banned.Key);
            UnitSave ship = UnitSave.Create(1, human.Id, UnitTypeId.Ship(banned.Key), Vector3.zero,
                Quaternion.identity, UnitHealthSave.ForShip(1f, 1f, Array.Empty<float>()), null);

            Assert.DoesNotThrow(() => validator.Validate(CreateOrderSave(standard, order), standard));
            Assert.That(Assert.Throws<InvalidDataException>(
                    () => validator.Validate(CreateOrderSave(classic, order), classic)).Message,
                Does.Contain("Saved production request"));
            Assert.That(Assert.Throws<InvalidDataException>(
                    () => validator.Validate(CreateSave(classic, ship), classic)).Message,
                Does.Contain($"Ship {UnitKeys.Get(banned.Key)} cannot be restored"));
        }

        [Test]
        public void Validator_SuperWeaponOrderWithSuperWeaponsOff_IsRejected()
        {
            using var assets = new CachedAssetService(new AddressableHandleLoader());
            BattleDefinition enabled = CreateBattle(BattleRuleset.Standard, true);
            BattleDefinition disabled = CreateBattle(BattleRuleset.Standard, false);
            SuperWeaponType weapon = assets.Load<FactionCatalog>(nameof(FactionCatalog))
                .Get(disabled.Slots[0].Faction).SuperWeapons[0];
            var order = new SuperWeaponUnitRequest(
                assets.Load<SuperWeaponCatalog>(nameof(SuperWeaponCatalog)).Get(weapon), weapon);
            var validator = new BattleSaveValidator(assets, TestSaveMigrations.Load());

            Assert.DoesNotThrow(() => validator.Validate(CreateOrderSave(enabled, order), enabled));
            Assert.That(Assert.Throws<InvalidDataException>(
                    () => validator.Validate(CreateOrderSave(disabled, order), disabled)).Message,
                Does.Contain("Saved production request"));
        }

        private static BattleDefinition CreateBattle(BattleRuleset ruleset, bool superWeapons)
        {
            BattleDefinition defaults = SkirmishPreset.Default(TestGameDefaults.Load());
            return SkirmishPreset.Create(defaults.Slots, defaults.Map.Planet, defaults.Map.Size,
                defaults.VictoryCondition, defaults.StartingMoney, superWeapons, ruleset, 0, MapSpec.NO_DOCK_LIMIT).Build();
        }

        private static BattleSave CreateOrderSave(BattleDefinition battle, UnitRequest order)
        {
            PlayerSave player = PlayerSave.Create(battle.Slots[0].Id);
            player.Production = new[] { UnitRequestSave.From(order) };
            BattleSave save = CreateSave(battle);
            save.Players = new[] { player };
            return save;
        }

        private static BattleSave CreateSave(BattleDefinition battle, params UnitSave[] units) => BattleSave.Create(
            BattleSaveHeader.Create(GameMode.Skirmish, BattleSaveSlot.Quicksave, DateTime.UtcNow, 0f, GameSpeed.Normal),
            BattleSetupSave.From(battle), CameraPoseSave.Create(Vector3.zero, Quaternion.identity, 500f), units,
            Array.Empty<StructureSave>());

        [TestCase(TestUnits.GLADIATOR, new[] { 2, 1, 2, 2, 2, 1 }, 5, 2, 1)]
        [TestCase(TestUnits.VISCOUNT_PROTOTYPE, new[] { 10, 8 }, 1, 3, 1)]
        public void HangarMigration_Version5ResizesBaysAndKeepsActiveWings(
            ShipType type, int[] oldReserve, int oldBay, int newBayCount, int expectedBay)
        {
            const int NEW_STOCK = 5;
            const long SQUADRON_ID = 2;
            UnitSave ship = UnitSave.Create(1, TestPlayers.Human, UnitTypeId.Ship(type), Vector3.zero,
                Quaternion.identity, UnitHealthSave.ForShip(1f, 1f, Array.Empty<float>()), null)
                .WithHangar(HangarSave.Create(oldReserve, 6f, new[] { LaunchedSquadronSave.Create(SQUADRON_ID, oldBay) }));
            HangarBay[] bays = Enumerable.Repeat(new HangarBay(TestUnits.A_WING, NEW_STOCK, 1), newBayCount).ToArray();

            Assert.That(new HangarStockMigration().TryMigrateHangar(ship, bays, BattleSaveHeader.PRE_CARRIER_LINEUP_VERSION,
                out HangarSave migrated), Is.True);

            Assert.That(migrated.Reserve.Length, Is.EqualTo(newBayCount));
            Assert.That(migrated.Reserve.Take(2), Is.EqualTo(new[] { NEW_STOCK - 1, NEW_STOCK - 1 }));
            Assert.That(migrated.Reserve.Skip(2), Is.All.EqualTo(NEW_STOCK));
            Assert.That(migrated.Cooldown, Is.EqualTo(6f));
            Assert.That(migrated.Launched.Single().SquadronId, Is.EqualTo(SQUADRON_ID));
            Assert.That(migrated.Launched.Single().Bay, Is.EqualTo(expectedBay));
            Assert.That(ship.Hangar.Reserve, Is.EqualTo(oldReserve));
            Assert.That(ship.Hangar.Launched.Single().Bay, Is.EqualTo(oldBay));
        }

        [Test]
        public void Validator_MigratesVersion4CarrierStockOnceAndKeepsLaunchedSquadrons()
        {
            using var assets = new CachedAssetService(new AddressableHandleLoader());
            BattleDefinition defaults = SkirmishPreset.Default(TestGameDefaults.Load());
            var rebel = new PlayerSlot(TestPlayers.Human, new TeamId(0), TestFactions.REBELLION,
                PlayerController.Human, EnemyAiDifficulty.Medium, 0);
            BattleDefinition battle = SkirmishPreset.Create(new[] { rebel, defaults.Slots[1] }, defaults.Map.Planet,
                defaults.Map.Size, defaults.VictoryCondition, defaults.StartingMoney, true, BattleRuleset.Standard, 0, MapSpec.NO_DOCK_LIMIT).Build();

            ShipData shipData = assets.Load<ShipData>("QuasarFireShipData");
            SquadronData squadronData = assets.Load<SquadronData>("XWingSquadronData");
            ShipAbilityCatalog abilities = assets.Load<ShipAbilityCatalog>(nameof(ShipAbilityCatalog));
            AbilitySlotSave SaveAbility(ShipAbilityId id) =>
                AbilitySlotSave.From(new ShipAbilitySlot(null, abilities.Get(id), id));

            int hardpointCount = assets.LoadComponent<ShipEntity>("QuasarFireShipView")
                .Bindings.Health[0].ShipUnits.Count;
            int memberCount = assets.LoadComponent<Squadron>("XWingSquadronView").Bindings.SquadronHealth.FighterCount;
            UnitSave ship = UnitSave.Create(1, rebel.Id, UnitTypeId.Ship(TestUnits.QUASAR_FIRE), Vector3.zero,
                Quaternion.identity, UnitHealthSave.ForShip(1f, 1f, new float[hardpointCount]), null)
                .WithAbilities(shipData.Abilities.Select(SaveAbility).ToArray())
                .WithHangar(HangarSave.Create(new[] { 19, 17 }, 6f, new[] { LaunchedSquadronSave.Create(2, 0) }));
            UnitSave squadron = UnitSave.Create(2, rebel.Id, UnitTypeId.Squadron(TestUnits.X_WING), Vector3.zero,
                Quaternion.identity, UnitHealthSave.ForSquadron(new float[memberCount], new float[memberCount]), null)
                .WithAbilities(squadronData.Abilities.Select(SaveAbility).ToArray());
            BattleSaveHeader header = BattleSaveHeader.Create(GameMode.Skirmish, BattleSaveSlot.Quicksave,
                DateTime.UtcNow, 0f, GameSpeed.Normal);
            JsonUtility.FromJsonOverwrite("{\"version\":4}", header);
            BattleSave save = BattleSave.Create(header, BattleSetupSave.From(battle),
                CameraPoseSave.Create(Vector3.zero, Quaternion.identity, 500f), new[] { ship, squadron },
                Array.Empty<StructureSave>());
            FactionCatalog factions = assets.Load<FactionCatalog>(nameof(FactionCatalog));
            var quasar = new ShipUnitRequest(factions.Get(TestFactions.EMPIRE).Ships[TestUnits.QUASAR_FIRE],
                TestUnits.QUASAR_FIRE);
            PlayerSave rebelState = PlayerSave.Create(rebel.Id);
            rebelState.Production = new[] { UnitRequestSave.From(quasar, 12f) };
            rebelState.Reserve = new[] { UnitRequestSave.From(quasar) };
            save.Players = new[] { rebelState };
            var validator = new BattleSaveValidator(assets, TestSaveMigrations.Load());

            save.ObservedBases = new[] { int.MaxValue };
            Assert.That(Assert.Throws<InvalidDataException>(() => validator.Validate(save, battle)).Message,
                Does.Contain("Observed base owner"));
            Assert.That(header.Version, Is.EqualTo(4));
            Assert.That(ship.Hangar.Reserve, Is.EqualTo(new[] { 19, 17 }));

            save.ObservedBases = Array.Empty<int>();
            validator.Validate(save, battle);
            validator.Validate(save, battle);
            Assert.That(header.Version, Is.EqualTo(BattleSaveHeader.CURRENT_VERSION));
            Assert.That(ship.Hangar.Reserve, Is.EqualTo(new[]
            {
                // HangarStockMigration never leaves a bay below empty.
                Math.Max(0, shipData.HangarBays[0].Reserve - 1),
                Math.Max(0, shipData.HangarBays[1].Reserve - 3),
                shipData.HangarBays[2].Reserve
            }));
            Assert.That(ship.Hangar.Cooldown, Is.EqualTo(6f));
            Assert.That(ship.Hangar.Launched.Single().SquadronId, Is.EqualTo(2));
            Assert.That(ship.Hangar.Launched.Single().Bay, Is.Zero);
        }

        // Positive: the prefab gained hardpoints since the save; negative: it lost them.
        [TestCase(TestUnits.CD273, TestFactions.REBELLION, 2)]
        [TestCase(TestUnits.DH_OMNI, TestFactions.SEPARATIST, 1)]
        [TestCase(TestUnits.INVINCIBLE, TestFactions.SEPARATIST, -2)]
        [TestCase(TestUnits.SECUTOR, TestFactions.REPUBLIC, -1)]
        public void Validator_FitsChangedHardpointCountOnceAndPreservesExistingDamage(
            ShipType shipType, FactionType faction, int addedCount)
        {
            using var assets = new CachedAssetService(new AddressableHandleLoader());
            BattleDefinition defaults = SkirmishPreset.Default(TestGameDefaults.Load());
            var human = new PlayerSlot(TestPlayers.Human, new TeamId(0), faction,
                PlayerController.Human, EnemyAiDifficulty.Medium, 0);
            BattleDefinition battle = SkirmishPreset.Create(new[] { human, defaults.Slots[1] }, defaults.Map.Planet,
                defaults.Map.Size, defaults.VictoryCondition, defaults.StartingMoney, true, BattleRuleset.Standard, 0, MapSpec.NO_DOCK_LIMIT).Build();
            ShipData shipData = assets.Load<ShipData>(assets.Load<UnitCatalog>(nameof(UnitCatalog)).GetShip(shipType).Data.AssetGUID);
            ShipAbilityCatalog abilities = assets.Load<ShipAbilityCatalog>(nameof(ShipAbilityCatalog));
            int currentCount = assets.LoadComponent<ShipEntity>(assets.Load<UnitCatalog>(nameof(UnitCatalog)).GetShip(shipType).View.AssetGUID)
                .Bindings.Health[0].ShipUnits.Count;
            int savedCount = currentCount - addedCount;
            float[] originalHardPoints = Enumerable.Range(1, savedCount).Select(index => index / 100f).ToArray();
            UnitSave ship = UnitSave.Create(1, human.Id, UnitTypeId.Ship(shipType), Vector3.zero,
                Quaternion.identity, UnitHealthSave.ForShip(0.5f, 0.25f, originalHardPoints), null)
                .WithAbilities(shipData.Abilities.Select(id =>
                    AbilitySlotSave.From(new ShipAbilitySlot(null, abilities.Get(id), id))).ToArray());
            if (shipData.HangarBays.Count > 0)
                ship.WithHangar(HangarSave.Create(shipData.HangarBays.Select(bay => bay.Reserve).ToArray(), 0f,
                    Array.Empty<LaunchedSquadronSave>()));
            BattleSaveHeader header = BattleSaveHeader.Create(GameMode.Skirmish, BattleSaveSlot.Quicksave,
                DateTime.UtcNow, 0f, GameSpeed.Normal);
            BattleSave save = BattleSave.Create(header, BattleSetupSave.From(battle),
                CameraPoseSave.Create(Vector3.zero, Quaternion.identity, 500f), new[] { ship },
                Array.Empty<StructureSave>());
            var validator = new BattleSaveValidator(assets, TestSaveMigrations.Load());

            save.ObservedBases = new[] { int.MaxValue };
            Assert.That(Assert.Throws<InvalidDataException>(() => validator.Validate(save, battle)).Message,
                Does.Contain("Observed base owner"));
            Assert.That(ship.Health.HardPoints, Is.SameAs(originalHardPoints));

            save.ObservedBases = Array.Empty<int>();
            Assert.That(validator.Validate(save, battle).Single(), Does.StartWith($"{UnitKeys.Get(shipType)}:").And.Contain("hardpoints"));
            UnitHealthSave migrated = ship.Health;
            Assert.That(validator.Validate(save, battle), Is.Empty);
            Assert.That(ship.Health, Is.SameAs(migrated));
            Assert.That(migrated.Hull, Is.EqualTo(0.5f));
            Assert.That(migrated.Shields, Is.EqualTo(0.25f));
            Assert.That(migrated.HardPoints, Is.EqualTo(addedCount > 0
                ? originalHardPoints.Concat(Enumerable.Repeat(1f, addedCount))
                : originalHardPoints.Take(currentCount)));
        }

        [Test]
        public void Validator_CarrierBaysChangedSinceSave_FitsHangarKeepsMatchedWingAndReportsIt()
        {
            using var assets = new CachedAssetService(new AddressableHandleLoader());
            BattleDefinition defaults = SkirmishPreset.Default(TestGameDefaults.Load());
            var rebel = new PlayerSlot(TestPlayers.Human, new TeamId(0), TestFactions.REBELLION,
                PlayerController.Human, EnemyAiDifficulty.Medium, 0);
            BattleDefinition battle = SkirmishPreset.Create(new[] { rebel, defaults.Slots[1] }, defaults.Map.Planet,
                defaults.Map.Size, defaults.VictoryCondition, defaults.StartingMoney, true, BattleRuleset.Standard, 0, MapSpec.NO_DOCK_LIMIT).Build();
            ShipData shipData = assets.Load<ShipData>("QuasarFireShipData");
            Assume.That(shipData.HangarBays.Count, Is.GreaterThan(0), "The test needs a carrier.");
            ShipAbilityCatalog abilities = assets.Load<ShipAbilityCatalog>(nameof(ShipAbilityCatalog));
            AbilitySlotSave SaveAbility(ShipAbilityId id) =>
                AbilitySlotSave.From(new ShipAbilitySlot(null, abilities.Get(id), id));
            HangarBay first = shipData.HangarBays[0];
            SquadronType wingType = first.SquadronType;
            int hardpointCount = assets.LoadComponent<ShipEntity>("QuasarFireShipView").Bindings.Health[0].ShipUnits.Count;

            // Saved before an extra bay of a kind the carrier no longer holds was removed from the front of the hangar.
            SquadronType retiredType = new[] { TestUnits.X_WING, TestUnits.Y_WING, TestUnits.A_WING, TestUnits.TIE_FIGHTER }
                .First(type => shipData.HangarBays.All(bay => bay.SquadronType != type));
            HangarBay retired = new HangarBay(retiredType, 3, 1);
            HangarBay[] savedBays = shipData.HangarBays.Prepend(retired).ToArray();
            int[] savedReserve = savedBays.Select(bay => bay.Reserve).ToArray();
            savedReserve[1] = Math.Max(0, first.Reserve - 1);
            const long WING_ID = 2;
            const long RELEASED_ID = 3;
            UnitSave ship = UnitSave.Create(1, rebel.Id, UnitTypeId.Ship(TestUnits.QUASAR_FIRE), Vector3.zero,
                Quaternion.identity, UnitHealthSave.ForShip(1f, 1f, new float[hardpointCount]), null)
                .WithAbilities(shipData.Abilities.Select(SaveAbility).ToArray())
                .WithHangar(HangarSave.Create(savedReserve, 4f, new[]
                {
                    LaunchedSquadronSave.Create(RELEASED_ID, 0), LaunchedSquadronSave.Create(WING_ID, 1)
                }, savedBays.Select(HangarBaySave.From).ToArray()));
            UnitSave Wing(long id, SquadronType type)
            {
                SquadronData data = assets.Load<SquadronData>(assets.Load<UnitCatalog>(nameof(UnitCatalog)).GetSquadron(type).Data.AssetGUID);
                int members = assets.LoadComponent<Squadron>(assets.Load<UnitCatalog>(nameof(UnitCatalog)).GetSquadron(type).View.AssetGUID).Bindings.SquadronHealth.FighterCount;
                return UnitSave.Create(id, rebel.Id, UnitTypeId.Squadron(type), Vector3.zero, Quaternion.identity,
                    UnitHealthSave.ForSquadron(new float[members], new float[members]), null)
                    .WithAbilities(data.Abilities.Select(SaveAbility).ToArray());
            }
            BattleSave save = BattleSave.Create(BattleSaveHeader.Create(GameMode.Skirmish, BattleSaveSlot.Quicksave,
                    DateTime.UtcNow, 0f, GameSpeed.Normal), BattleSetupSave.From(battle),
                CameraPoseSave.Create(Vector3.zero, Quaternion.identity, 500f),
                new[] { ship, Wing(WING_ID, wingType), Wing(RELEASED_ID, retired.SquadronType) },
                Array.Empty<StructureSave>());
            var validator = new BattleSaveValidator(assets, TestSaveMigrations.Load());

            IReadOnlyList<string> notes = validator.Validate(save, battle);

            Assert.That(ship.Hangar.Reserve.Length, Is.EqualTo(shipData.HangarBays.Count));
            Assert.That(ship.Hangar.Reserve[0], Is.EqualTo(savedReserve[1]), "The matched bay keeps its spent squadron.");
            Assert.That(ship.Hangar.Reserve.Skip(1), Is.EqualTo(shipData.HangarBays.Skip(1).Select(bay => bay.Reserve)));
            Assert.That(ship.Hangar.Cooldown, Is.EqualTo(4f));
            Assert.That(ship.Hangar.Launched.Single().SquadronId, Is.EqualTo(WING_ID));
            Assert.That(ship.Hangar.Launched.Single().Bay, Is.Zero);
            Assert.That(notes, Has.Some.Contains("hangar bays updated"));
            Assert.That(notes, Has.Some.Contains("without a bay"));
            HangarSave fitted = ship.Hangar;
            Assert.That(validator.Validate(save, battle), Is.Empty);
            Assert.That(ship.Hangar, Is.SameAs(fitted));
        }

        [TestCase(TestUnits.MC50, TestFactions.REBELLION, (ShipAbilityId)40, TestAbilities.BOOST_WEAPON_POWER,
            TestAbilities.NONE, TestAbilities.NONE, TestAbilities.NONE, TestAbilities.NONE)]
        [TestCase(TestUnits.QUASAR_FIRE, TestFactions.REBELLION, TestAbilities.BOOST_WEAPON_POWER,
            TestAbilities.BOOST_WEAPON_POWER, TestAbilities.TRACTOR_BEAM, TestAbilities.NONE, TestAbilities.NONE, TestAbilities.NONE)]
        [TestCase(TestUnits.HOME_ONE, TestFactions.REBELLION, (ShipAbilityId)16, TestAbilities.CONCENTRATE_FIRE,
            TestAbilities.BOOST_SHIELD_POWER, TestAbilities.BOOST_SHIELD_POWER, TestAbilities.NONE, TestAbilities.NONE)]
        [TestCase(TestUnits.BOTHAN_ASSAULT_CRUISER, TestFactions.REBELLION, (ShipAbilityId)42, TestAbilities.FULL_SALVO,
            TestAbilities.TRACTOR_BEAM, TestAbilities.NONE, TestAbilities.NONE, TestAbilities.NONE)]
        [TestCase(TestUnits.BOTHAN_ASSAULT_CRUISER, TestFactions.REBELLION, (ShipAbilityId)42, TestAbilities.FULL_SALVO,
            TestAbilities.NONE, TestAbilities.NONE, TestAbilities.NONE, TestAbilities.NONE)]
        [TestCase(TestUnits.MC30C, TestFactions.REBELLION, (ShipAbilityId)36, TestAbilities.FULL_SALVO,
            TestAbilities.NONE, TestAbilities.NONE, TestAbilities.NONE, TestAbilities.NONE)]
        [TestCase(TestUnits.VICTORY, TestFactions.REPUBLIC, TestAbilities.BOOST_WEAPON_POWER, TestAbilities.FULL_SALVO,
            TestAbilities.NONE, TestAbilities.NONE, TestAbilities.NONE, TestAbilities.NONE)]
        [TestCase(TestUnits.ARQUITENS_IMPERIAL_CRUISER, TestFactions.EMPIRE, TestAbilities.FULL_SALVO, TestAbilities.BOOST_WEAPON_POWER,
            TestAbilities.NONE, TestAbilities.NONE, TestAbilities.NONE, TestAbilities.NONE)]
        [TestCase(TestUnits.LUPUS, TestFactions.SEPARATIST, TestAbilities.BOOST_WEAPON_POWER, TestAbilities.FULL_SALVO,
            TestAbilities.NONE, TestAbilities.NONE, TestAbilities.NONE, TestAbilities.NONE)]
        [TestCase(TestUnits.XYSTON, TestFactions.EMPIRE, TestAbilities.XYSTON_SUPERLASER, TestAbilities.XYSTON_SUPERLASER,
            TestAbilities.TRACTOR_BEAM, TestAbilities.FULL_SALVO, TestAbilities.NONE, TestAbilities.NONE)]
        [TestCase(TestUnits.XYSTON, TestFactions.EMPIRE, TestAbilities.XYSTON_SUPERLASER, TestAbilities.XYSTON_SUPERLASER,
            TestAbilities.TRACTOR_BEAM, TestAbilities.FULL_SALVO, TestAbilities.FULL_SALVO, TestAbilities.NONE)]
        [TestCase(TestUnits.IMPERIAL_VENATOR, TestFactions.EMPIRE, TestAbilities.IMPERIAL_VENATOR_INTENSIFY_FIREPOWER,
            TestAbilities.POWER_TO_MAIN_BATTERIES, TestAbilities.NONE, TestAbilities.NONE, TestAbilities.NONE, TestAbilities.NONE)]
        [TestCase(TestUnits.NEBULON_B, TestFactions.REBELLION, TestAbilities.BOOST_SHIELD_POWER, TestAbilities.BOOST_SHIELD_POWER,
            TestAbilities.NONE, TestAbilities.BOOST_WEAPON_POWER, TestAbilities.NONE, TestAbilities.NONE)]
        [TestCase(TestUnits.ALLEGIANCE, TestFactions.EMPIRE, TestAbilities.POWER_TO_MAIN_BATTERIES, TestAbilities.BOOST_SHIELD_POWER,
            TestAbilities.TRACTOR_BEAM, TestAbilities.TRACTOR_BEAM, TestAbilities.NONE, TestAbilities.NONE)]
        [TestCase(TestUnits.INTERDICTOR_STAR_DESTROYER, TestFactions.EMPIRE, TestAbilities.BOOST_WEAPON_POWER,
            TestAbilities.DAUNTLESS_SENSOR_JAMMING, TestAbilities.NONE, TestAbilities.INTERDICT, TestAbilities.NONE, TestAbilities.NONE)]
        [TestCase(TestUnits.PRAETOR, TestFactions.REPUBLIC, TestAbilities.FULL_SALVO, TestAbilities.BOOST_WEAPON_POWER,
            TestAbilities.NONE, TestAbilities.BOOST_SHIELD_POWER, TestAbilities.NONE, TestAbilities.NONE)]
        [TestCase(TestUnits.PRAETOR, TestFactions.REPUBLIC, TestAbilities.FULL_SALVO, TestAbilities.BOOST_WEAPON_POWER,
            TestAbilities.BOOST_SHIELD_POWER, TestAbilities.BOOST_SHIELD_POWER, TestAbilities.NONE, TestAbilities.NONE)]
        [TestCase(TestUnits.PRAETOR, TestFactions.REPUBLIC, TestAbilities.FULL_SALVO, TestAbilities.BOOST_WEAPON_POWER,
            TestAbilities.BOOST_SHIELD_POWER, TestAbilities.BOOST_SHIELD_POWER, TestAbilities.BOOST_WEAPON_POWER, TestAbilities.NONE)]
        [TestCase(TestUnits.MC80_JUSTICE, TestFactions.REBELLION, TestAbilities.BOOST_SHIELD_POWER,
            TestAbilities.BOOST_WEAPON_POWER, TestAbilities.NONE, TestAbilities.NONE, TestAbilities.NONE, TestAbilities.NONE)]
        [TestCase(TestUnits.ASSAULT_FRIGATE_MK_II, TestFactions.REBELLION, TestAbilities.BOOST_SHIELD_POWER,
            TestAbilities.BOOST_WEAPON_POWER, TestAbilities.NONE, TestAbilities.NONE, TestAbilities.NONE, TestAbilities.NONE)]
        [TestCase(TestUnits.MC80B_REMONDA, TestFactions.REBELLION, TestAbilities.BOOST_SHIELD_POWER,
            TestAbilities.BOOST_SHIELD_POWER, TestAbilities.NONE, TestAbilities.BOOST_WEAPON_POWER, TestAbilities.NONE, TestAbilities.NONE)]
        [TestCase(TestUnits.MON_CAL_CRUISER, TestFactions.REBELLION, TestAbilities.BOOST_SHIELD_POWER,
            TestAbilities.BOOST_SHIELD_POWER, TestAbilities.NONE, TestAbilities.BOOST_WEAPON_POWER, TestAbilities.NONE, TestAbilities.NONE)]
        [TestCase(TestUnits.VENATOR, TestFactions.REPUBLIC, TestAbilities.BOOST_SHIELD_POWER, TestAbilities.BOOST_SHIELD_POWER,
            TestAbilities.BOOST_WEAPON_POWER, TestAbilities.POWER_TO_MAIN_BATTERIES, TestAbilities.NONE, TestAbilities.NONE)]
        [TestCase(TestUnits.VENATOR_II, TestFactions.REPUBLIC, TestAbilities.BOOST_SHIELD_POWER, TestAbilities.BOOST_SHIELD_POWER,
            TestAbilities.BOOST_WEAPON_POWER, TestAbilities.POWER_TO_MAIN_BATTERIES, TestAbilities.NONE, TestAbilities.NONE)]
        public void Validator_MigratesLegacyShipLoadoutsAndPreservesCooldown(ShipType shipType, FactionType faction,
            ShipAbilityId savedPrimary, ShipAbilityId expectedPrimary, ShipAbilityId savedSecondary,
            ShipAbilityId expectedSecondary, ShipAbilityId savedTertiary, ShipAbilityId expectedTertiary)
        {
            using var assets = new CachedAssetService(new AddressableHandleLoader());
            BattleDefinition defaults = SkirmishPreset.Default(TestGameDefaults.Load());
            var human = new PlayerSlot(TestPlayers.Human, new TeamId(0), faction,
                PlayerController.Human, EnemyAiDifficulty.Medium, 0);
            BattleDefinition battle = SkirmishPreset.Create(new[] { human, defaults.Slots[1] }, defaults.Map.Planet,
                defaults.Map.Size, defaults.VictoryCondition, defaults.StartingMoney, true, BattleRuleset.Standard, 0, MapSpec.NO_DOCK_LIMIT).Build();
            ShipData data = assets.Load<ShipData>(assets.Load<UnitCatalog>(nameof(UnitCatalog)).GetShip(shipType).Data.AssetGUID);
            var hardPoints = assets.LoadComponent<ShipEntity>(UnitKeys.Get(shipType) + "ShipView").Bindings.Health[0].ShipUnits;
            bool interdictor = shipType == TestUnits.INTERDICTOR_STAR_DESTROYER;
            const int LEGACY_INTERDICTOR_HARDPOINT_COUNT = 23;
            if (interdictor)
            {
                Assert.That(hardPoints.Count, Is.EqualTo(LEGACY_INTERDICTOR_HARDPOINT_COUNT + 1));
                Assert.That(hardPoints.Single(point => point.HardPointType == HardPointType.SensorArray).Id,
                    Is.EqualTo(LEGACY_INTERDICTOR_HARDPOINT_COUNT));
            }
            int savedHardPointCount = interdictor ? LEGACY_INTERDICTOR_HARDPOINT_COUNT : hardPoints.Count;
            float[] damage = Enumerable.Repeat(0.25f, savedHardPointCount).ToArray();
            AbilitySlotSave primary = JsonUtility.FromJson<AbilitySlotSave>(
                $"{{\"id\":{(int)savedPrimary},\"state\":{(int)ShipAbilityState.Recovering},\"timeLeft\":19}}");
            AbilitySlotSave[] savedAbilities = new[] { savedSecondary, savedTertiary }
                .Where(id => id != TestAbilities.NONE)
                .Select(AbilitySlotSave.Ready)
                .Prepend(primary)
                .ToArray();
            UnitSave ship = UnitSave.Create(1, human.Id, UnitTypeId.Ship(shipType), Vector3.zero,
                Quaternion.identity, UnitHealthSave.ForShip(0.5f, 0.25f, damage), null).WithAbilities(savedAbilities);
            if (data.HangarBays.Count > 0)
                ship.WithHangar(HangarSave.Create(data.HangarBays.Select(bay => bay.Reserve).ToArray(), 0f,
                    Array.Empty<LaunchedSquadronSave>()));
            BattleSaveHeader header = BattleSaveHeader.Create(GameMode.Skirmish, BattleSaveSlot.Quicksave,
                DateTime.UtcNow, 0f, GameSpeed.Normal);
            BattleSave save = BattleSave.Create(header, BattleSetupSave.From(battle),
                CameraPoseSave.Create(Vector3.zero, Quaternion.identity, 500f), new[] { ship },
                Array.Empty<StructureSave>());
            var validator = new BattleSaveValidator(assets, TestSaveMigrations.Load());

            save.ObservedBases = new[] { int.MaxValue };
            Assert.That(Assert.Throws<InvalidDataException>(() => validator.Validate(save, battle)).Message,
                Does.Contain("Observed base owner"));
            Assert.That(ship.Abilities, Is.SameAs(savedAbilities));
            Assert.That(ship.Health.HardPoints, Is.SameAs(damage));

            save.ObservedBases = Array.Empty<int>();
            validator.Validate(save, battle);
            AbilitySlotSave[] migrated = ship.Abilities;
            validator.Validate(save, battle);
            Assert.That(ship.Abilities, Is.SameAs(migrated));
            var expectedAbilities = new[] { expectedPrimary, expectedSecondary, expectedTertiary }
                .Where(id => id != TestAbilities.NONE);
            Assert.That(migrated.Select(slot => slot.Id), Is.EqualTo(expectedAbilities));
            Assert.That(migrated[0].State, Is.EqualTo(ShipAbilityState.Recovering));
            Assert.That(migrated[0].TimeLeft, Is.EqualTo(19f));
            if (savedSecondary != TestAbilities.NONE && savedSecondary == expectedSecondary)
                Assert.That(migrated[1], Is.SameAs(savedAbilities[1]));
            if (savedTertiary != TestAbilities.NONE && savedTertiary == expectedSecondary)
                Assert.That(migrated[1], Is.SameAs(savedAbilities[2]));
            foreach (AbilitySlotSave slot in migrated.Skip(savedAbilities.Length))
            {
                Assert.That(slot.State, Is.EqualTo(ShipAbilityState.Ready));
                Assert.That(slot.TimeLeft, Is.Zero);
            }
            if (interdictor)
                Assert.That(ship.Health.HardPoints, Is.EqualTo(damage.Append(1f)));
        }

        [Test]
        public void Validator_MigratesTwoSlotLegacyInterdictorAndPreservesSensorJammingCooldown()
        {
            using var assets = new CachedAssetService(new AddressableHandleLoader());
            BattleDefinition defaults = SkirmishPreset.Default(TestGameDefaults.Load());
            var human = new PlayerSlot(TestPlayers.Human, new TeamId(0), TestFactions.EMPIRE,
                PlayerController.Human, EnemyAiDifficulty.Medium, 0);
            BattleDefinition battle = SkirmishPreset.Create(new[] { human, defaults.Slots[1] }, defaults.Map.Planet,
                defaults.Map.Size, defaults.VictoryCondition, defaults.StartingMoney, true, BattleRuleset.Standard, 0, MapSpec.NO_DOCK_LIMIT).Build();
            ShipData data = assets.Load<ShipData>(assets.Load<UnitCatalog>(nameof(UnitCatalog)).GetShip(TestUnits.INTERDICTOR_STAR_DESTROYER).Data.AssetGUID);
            int hardPointCount = assets.LoadComponent<ShipEntity>("InterdictorStarDestroyerShipView").Bindings.Health[0].ShipUnits.Count;
            AbilitySlotSave legacyBoost = JsonUtility.FromJson<AbilitySlotSave>(
                $"{{\"id\":{(int)TestAbilities.BOOST_WEAPON_POWER},\"state\":{(int)ShipAbilityState.Recovering},\"timeLeft\":19}}");
            AbilitySlotSave legacyJamming = JsonUtility.FromJson<AbilitySlotSave>(
                $"{{\"id\":{(int)TestAbilities.DAUNTLESS_SENSOR_JAMMING},\"state\":{(int)ShipAbilityState.Recovering},\"timeLeft\":12}}");
            UnitSave ship = UnitSave.Create(1, human.Id, UnitTypeId.Ship(TestUnits.INTERDICTOR_STAR_DESTROYER), Vector3.zero,
                    Quaternion.identity, UnitHealthSave.ForShip(0.5f, 0.25f, Enumerable.Repeat(1f, hardPointCount).ToArray()), null)
                .WithAbilities(new[] { legacyBoost, legacyJamming })
                .WithHangar(HangarSave.Create(data.HangarBays.Select(bay => bay.Reserve).ToArray(), 0f,
                    Array.Empty<LaunchedSquadronSave>()));
            BattleSaveHeader header = BattleSaveHeader.Create(GameMode.Skirmish, BattleSaveSlot.Quicksave,
                DateTime.UtcNow, 0f, GameSpeed.Normal);
            BattleSave save = BattleSave.Create(header, BattleSetupSave.From(battle),
                CameraPoseSave.Create(Vector3.zero, Quaternion.identity, 500f), new[] { ship },
                Array.Empty<StructureSave>());
            var validator = new BattleSaveValidator(assets, TestSaveMigrations.Load());

            validator.Validate(save, battle);

            Assert.That(ship.Abilities.Select(slot => slot.Id),
                Is.EqualTo(new[] { TestAbilities.DAUNTLESS_SENSOR_JAMMING, TestAbilities.INTERDICT }));
            Assert.That(ship.Abilities[0], Is.SameAs(legacyJamming));
            Assert.That(ship.Abilities[0].State, Is.EqualTo(ShipAbilityState.Recovering));
            Assert.That(ship.Abilities[0].TimeLeft, Is.EqualTo(12f));
            Assert.That(ship.Abilities[1].State, Is.EqualTo(ShipAbilityState.Ready));
            Assert.That(ship.Abilities[1].TimeLeft, Is.Zero);
        }


        // Saved while the Executor still had Laser Beam, before (false) and after (true) it gained Boost Weapon Power.
        [TestCase(false)]
        [TestCase(true)]
        public void Validator_ExecutorSaveWithLaserBeam_DropsItAndKeepsTractorBeamCooldown(bool savedBoostWeaponPower)
        {
            using var assets = new CachedAssetService(new AddressableHandleLoader());
            BattleDefinition defaults = SkirmishPreset.Default(TestGameDefaults.Load());
            var human = new PlayerSlot(TestPlayers.Human, new TeamId(0), TestFactions.EMPIRE,
                PlayerController.Human, EnemyAiDifficulty.Medium, 0);
            BattleDefinition battle = SkirmishPreset.Create(new[] { human, defaults.Slots[1] }, defaults.Map.Planet,
                defaults.Map.Size, defaults.VictoryCondition, defaults.StartingMoney, true, BattleRuleset.Standard, 0, MapSpec.NO_DOCK_LIMIT).Build();
            ShipData data = assets.Load<ShipData>(assets.Load<UnitCatalog>(nameof(UnitCatalog)).GetShip(TestUnits.EXECUTOR).Data.AssetGUID);
            int hardPointCount = assets.LoadComponent<ShipEntity>("ExecutorShipView").Bindings.Health[0].ShipUnits.Count;
            AbilitySlotSave laserBeam = AbilitySlotSave.Ready(TestAbilities.EXECUTOR_LASER_BEAM);
            AbilitySlotSave tractorBeam = JsonUtility.FromJson<AbilitySlotSave>(
                $"{{\"id\":{(int)TestAbilities.TRACTOR_BEAM},\"state\":{(int)ShipAbilityState.Recovering},\"timeLeft\":12}}");
            AbilitySlotSave[] savedAbilities = savedBoostWeaponPower
                ? new[] { laserBeam, tractorBeam, AbilitySlotSave.Ready(TestAbilities.BOOST_WEAPON_POWER) }
                : new[] { laserBeam, tractorBeam };
            UnitSave ship = UnitSave.Create(1, human.Id, UnitTypeId.Ship(TestUnits.EXECUTOR), Vector3.zero,
                    Quaternion.identity, UnitHealthSave.ForShip(0.5f, 0.25f, Enumerable.Repeat(1f, hardPointCount).ToArray()), null)
                .WithAbilities(savedAbilities)
                .WithHangar(HangarSave.Create(data.HangarBays.Select(bay => bay.Reserve).ToArray(), 0f,
                    Array.Empty<LaunchedSquadronSave>()));
            BattleSaveHeader header = BattleSaveHeader.Create(GameMode.Skirmish, BattleSaveSlot.Quicksave,
                DateTime.UtcNow, 0f, GameSpeed.Normal);
            BattleSave save = BattleSave.Create(header, BattleSetupSave.From(battle),
                CameraPoseSave.Create(Vector3.zero, Quaternion.identity, 500f), new[] { ship },
                Array.Empty<StructureSave>());
            var validator = new BattleSaveValidator(assets, TestSaveMigrations.Load());

            validator.Validate(save, battle);

            Assert.That(ship.Abilities.Select(slot => slot.Id), Is.EqualTo(data.Abilities));
            Assert.That(ship.Abilities.Select(slot => slot.Id), Has.None.EqualTo(TestAbilities.EXECUTOR_LASER_BEAM));
            Assert.That(ship.Abilities[0], Is.SameAs(tractorBeam));
            Assert.That(ship.Abilities[0].TimeLeft, Is.EqualTo(12f));
            Assert.That(ship.Abilities[1].Id, Is.EqualTo(TestAbilities.BOOST_WEAPON_POWER));
            Assert.That(ship.Abilities[1].State, Is.EqualTo(ShipAbilityState.Ready));
        }

        // Saved before the ship gained its sensor array hardpoint (last in ShipUnits) and Sensor Jamming.
        [TestCase(TestUnits.HEAVY_DREADNOUGHT, TestFactions.REPUBLIC, TestAbilities.ASSAULT)]
        [TestCase(TestUnits.MUNIFICENT, TestFactions.SEPARATIST, TestAbilities.BOOST_WEAPON_POWER)]
        public void Validator_SaveFromBeforeSensorArray_AddsReadySensorJammingAndFullHealthSensor(
            ShipType shipType, FactionType faction, ShipAbilityId keptAbility)
        {
            using var assets = new CachedAssetService(new AddressableHandleLoader());
            BattleDefinition defaults = SkirmishPreset.Default(TestGameDefaults.Load());
            var human = new PlayerSlot(TestPlayers.Human, new TeamId(0), faction,
                PlayerController.Human, EnemyAiDifficulty.Medium, 0);
            BattleDefinition battle = SkirmishPreset.Create(new[] { human, defaults.Slots[1] }, defaults.Map.Planet,
                defaults.Map.Size, defaults.VictoryCondition, defaults.StartingMoney, true, BattleRuleset.Standard, 0, MapSpec.NO_DOCK_LIMIT).Build();
            ShipData data = assets.Load<ShipData>(assets.Load<UnitCatalog>(nameof(UnitCatalog)).GetShip(shipType).Data.AssetGUID);
            Assert.That(data.Abilities, Is.EqualTo(new[] { keptAbility, TestAbilities.DAUNTLESS_SENSOR_JAMMING }));
            var hardPoints = assets.LoadComponent<ShipEntity>(assets.Load<UnitCatalog>(nameof(UnitCatalog)).GetShip(shipType).View.AssetGUID).Bindings.Health[0].ShipUnits;
            // Hardpoints added after the sensor array (e.g. Munificent missile defense) are also missing from the save.
            int sensorIndex = hardPoints.FindIndex(unit => unit.HardPointType == HardPointType.SensorArray);
            Assert.That(sensorIndex, Is.GreaterThanOrEqualTo(0));
            float[] damage = Enumerable.Repeat(0.25f, sensorIndex).ToArray();
            AbilitySlotSave legacy = JsonUtility.FromJson<AbilitySlotSave>(
                $"{{\"id\":{(int)keptAbility},\"state\":{(int)ShipAbilityState.Recovering},\"timeLeft\":19}}");
            UnitSave ship = UnitSave.Create(1, human.Id, UnitTypeId.Ship(shipType), Vector3.zero,
                Quaternion.identity, UnitHealthSave.ForShip(0.5f, 0.25f, damage), null).WithAbilities(new[] { legacy });
            BattleSaveHeader header = BattleSaveHeader.Create(GameMode.Skirmish, BattleSaveSlot.Quicksave,
                DateTime.UtcNow, 0f, GameSpeed.Normal);
            BattleSave save = BattleSave.Create(header, BattleSetupSave.From(battle),
                CameraPoseSave.Create(Vector3.zero, Quaternion.identity, 500f), new[] { ship },
                Array.Empty<StructureSave>());
            var validator = new BattleSaveValidator(assets, TestSaveMigrations.Load());

            validator.Validate(save, battle);
            AbilitySlotSave[] migrated = ship.Abilities;
            validator.Validate(save, battle);

            Assert.That(ship.Abilities, Is.SameAs(migrated));
            Assert.That(migrated.Select(slot => slot.Id), Is.EqualTo(data.Abilities));
            Assert.That(migrated[0], Is.SameAs(legacy));
            Assert.That(migrated[0].State, Is.EqualTo(ShipAbilityState.Recovering));
            Assert.That(migrated[0].TimeLeft, Is.EqualTo(19f));
            Assert.That(migrated[1].State, Is.EqualTo(ShipAbilityState.Ready));
            Assert.That(migrated[1].TimeLeft, Is.Zero);
            Assert.That(ship.Health.HardPoints,
                Is.EqualTo(damage.Concat(Enumerable.Repeat(1f, hardPoints.Count - sensorIndex))));
        }

        [TestCase(TestUnits.SECUTOR, TestFactions.REPUBLIC, TestAbilities.BOOST_SHIELD_POWER, TestAbilities.BOOST_WEAPON_POWER)]
        [TestCase(TestUnits.AGGRESSOR, TestFactions.UNDERWORLD, TestAbilities.FULL_SALVO)]
        [TestCase(TestUnits.KELDABE, TestFactions.UNDERWORLD, TestAbilities.BOOST_SHIELD_POWER, TestAbilities.BOOST_WEAPON_POWER)]
        public void Validator_AddsReadyAbilitiesToShipsSavedWithoutAny(ShipType shipType, FactionType faction,
            params ShipAbilityId[] expected)
        {
            using var assets = new CachedAssetService(new AddressableHandleLoader());
            BattleDefinition defaults = SkirmishPreset.Default(TestGameDefaults.Load());
            var human = new PlayerSlot(TestPlayers.Human, new TeamId(0), faction,
                PlayerController.Human, EnemyAiDifficulty.Medium, 0);
            BattleDefinition battle = SkirmishPreset.Create(new[] { human, defaults.Slots[1] }, defaults.Map.Planet,
                defaults.Map.Size, defaults.VictoryCondition, defaults.StartingMoney, true, BattleRuleset.Standard, 0, MapSpec.NO_DOCK_LIMIT).Build();
            int hardPointCount = assets.LoadComponent<ShipEntity>(UnitKeys.Get(shipType) + "ShipView").Bindings.Health[0].ShipUnits.Count;
            ShipData data = assets.Load<ShipData>(
                assets.Load<UnitCatalog>(nameof(UnitCatalog)).GetShip(shipType).Data.AssetGUID);
            HangarSave hangar = data.HangarBays.Count == 0 ? null : HangarSave.Create(data.HangarBays.Select(bay => bay.Reserve).ToArray(), 1f,
                Array.Empty<LaunchedSquadronSave>());
            UnitSave ship = UnitSave.Create(1, human.Id, UnitTypeId.Ship(shipType), Vector3.zero,
                Quaternion.identity, UnitHealthSave.ForShip(1f, 1f, Enumerable.Repeat(1f, hardPointCount).ToArray()),
                null).WithHangar(hangar);
            BattleSaveHeader header = BattleSaveHeader.Create(GameMode.Skirmish, BattleSaveSlot.Quicksave,
                DateTime.UtcNow, 0f, GameSpeed.Normal);
            BattleSave save = BattleSave.Create(header, BattleSetupSave.From(battle),
                CameraPoseSave.Create(Vector3.zero, Quaternion.identity, 500f), new[] { ship },
                Array.Empty<StructureSave>());
            var validator = new BattleSaveValidator(assets, TestSaveMigrations.Load());

            validator.Validate(save, battle);

            AbilitySlotSave[] slots = ship.Abilities;
            Assert.That(slots.Select(slot => slot.Id), Is.EqualTo(expected));
            Assert.That(slots.Select(slot => slot.State), Is.All.EqualTo(ShipAbilityState.Ready));
            Assert.That(ship.Hangar, Is.SameAs(hangar));
            validator.Validate(save, battle);
            Assert.That(ship.Abilities, Is.SameAs(slots));
        }

        [Test]
        public void Validator_DropsTheAvengersLegacyBoostWeaponPowerSlot()
        {
            using var assets = new CachedAssetService(new AddressableHandleLoader());
            BattleDefinition defaults = SkirmishPreset.Default(TestGameDefaults.Load());
            var empire = new PlayerSlot(TestPlayers.Human, new TeamId(0), TestFactions.EMPIRE,
                PlayerController.Human, EnemyAiDifficulty.Medium, 0);
            BattleDefinition battle = SkirmishPreset.Create(new[] { empire, defaults.Slots[1] }, defaults.Map.Planet,
                defaults.Map.Size, defaults.VictoryCondition, defaults.StartingMoney, true, BattleRuleset.Standard, 0, MapSpec.NO_DOCK_LIMIT).Build();
            int members = assets.LoadComponent<Squadron>("TIEAvengerSquadronView").Bindings.SquadronHealth.FighterCount;
            UnitSave avenger = UnitSave.Create(1, empire.Id, UnitTypeId.Squadron(TestUnits.TIE_AVENGER),
                Vector3.zero, Quaternion.identity, UnitHealthSave.ForSquadron(new float[members], new float[members]), null)
                .WithAbilities(new[] { AbilitySlotSave.Ready(TestAbilities.BOOST_WEAPON_POWER) });
            BattleSave save = BattleSave.Create(BattleSaveHeader.Create(GameMode.Skirmish, BattleSaveSlot.Quicksave,
                DateTime.UtcNow, 0f, GameSpeed.Normal), BattleSetupSave.From(battle),
                CameraPoseSave.Create(Vector3.zero, Quaternion.identity, 500f), new[] { avenger }, Array.Empty<StructureSave>());
            var validator = new BattleSaveValidator(assets, TestSaveMigrations.Load());

            BattleSave loaded = BattleSave.FromJson(save.ToJson());
            validator.Validate(loaded, battle);
            Assert.That(loaded.Units.Single().Abilities, Is.Empty);
            validator.Validate(loaded, battle);

            avenger.WithAbilities(new[] { AbilitySlotSave.Ready(TestAbilities.INVULNERABILITY) });
            Assert.Throws<InvalidDataException>(() => validator.Validate(save, battle));
        }

        [Test]
        public void Validator_RequiresTheFalconsConfiguredInvulnerabilitySlot()
        {
            using var assets = new CachedAssetService(new AddressableHandleLoader());
            BattleDefinition defaults = SkirmishPreset.Default(TestGameDefaults.Load());
            var rebel = new PlayerSlot(TestPlayers.Human, new TeamId(0), TestFactions.REBELLION,
                PlayerController.Human, EnemyAiDifficulty.Medium, 0);
            BattleDefinition battle = SkirmishPreset.Create(new[] { rebel, defaults.Slots[1] }, defaults.Map.Planet,
                defaults.Map.Size, defaults.VictoryCondition, defaults.StartingMoney, true, BattleRuleset.Standard, 0, MapSpec.NO_DOCK_LIMIT).Build();
            UnitSave falcon = UnitSave.Create(1, rebel.Id, UnitTypeId.Squadron(TestUnits.HAN_SOLO_MILLENNIUM_FALCON),
                Vector3.zero, Quaternion.identity, UnitHealthSave.ForSquadron(new[] { 1f }, new[] { 1f }), null);
            ShipAbilityDefinition definition = assets.Load<ShipAbilityCatalog>(nameof(ShipAbilityCatalog)).Get(TestAbilities.INVULNERABILITY);
            falcon.WithAbilities(new[] { AbilitySlotSave.From(new ShipAbilitySlot(null, definition, TestAbilities.INVULNERABILITY)) });
            BattleSave save = BattleSave.Create(BattleSaveHeader.Create(GameMode.Skirmish, BattleSaveSlot.Quicksave,
                DateTime.UtcNow, 0f, GameSpeed.Normal), BattleSetupSave.From(battle),
                CameraPoseSave.Create(Vector3.zero, Quaternion.identity, 500f), new[] { falcon }, Array.Empty<StructureSave>());
            var validator = new BattleSaveValidator(assets, TestSaveMigrations.Load());

            Assert.DoesNotThrow(() => validator.Validate(BattleSave.FromJson(save.ToJson()), battle));
            falcon.WithAbilities(Array.Empty<AbilitySlotSave>());
            Assert.That(Assert.Throws<InvalidDataException>(() => validator.Validate(save, battle)).Message,
                Does.Contain("Saved 0 ability slots"));
        }

        [TestCase(MapSize.Small, 2)]
        [TestCase(MapSize.Medium, 2)]
        [TestCase(MapSize.Large, 2)]
        [TestCase(MapSize.Small, 4)]
        [TestCase(MapSize.Medium, 4)]
        [TestCase(MapSize.Large, 4)]
        [TestCase(MapSize.Medium, 6)]
        [TestCase(MapSize.Large, 8)]
        public void Validator_AcceptsRelayLayoutCountsAndRejectsOldZoneCounts(MapSize size, int playerCount)
        {
            using var assets = new CachedAssetService(new AddressableHandleLoader());
            MapGenerationSettings settings = AssetDatabase.LoadAssetAtPath<MapGenerationSettings>(
                "Assets/Settings/Data/Models/Map/MapGenerationSettings.asset");
            BattleDefinition defaults = SkirmishPreset.Default(TestGameDefaults.Load());
            var setup = new SkirmishModel(TestStartingMoney.Default, TestGameDefaults.Load());
            for (int i = 2; i < playerCount; i++)
                setup.SelectSlotOccupant(i, SkirmishSlotOccupant.AiMedium);
            IReadOnlyList<PlayerSlot> players = setup.CreatePlayers();
            BattleDefinition definition = SkirmishPreset.Create(players, defaults.Map.Planet, size,
                defaults.VictoryCondition, defaults.StartingMoney, true, BattleRuleset.Standard, 0, MapSpec.NO_DOCK_LIMIT).Build();
            BattleSaveHeader header = BattleSaveHeader.Create(GameMode.Skirmish, BattleSaveSlot.Quicksave,
                DateTime.UtcNow, 10f, GameSpeed.Normal);
            BattleSave save = BattleSave.Create(header, BattleSetupSave.From(definition),
                CameraPoseSave.Create(Vector3.zero, Quaternion.identity, 500f),
                Array.Empty<UnitSave>(), Array.Empty<StructureSave>());
            save.CaptureSites = CreateDefaultCaptureSites(settings, definition);
            save.ReinforcementZones = CreateDefaultReinforcementZones(settings, definition);
            BattleSaveValidator validator = new BattleSaveValidator(assets, TestSaveMigrations.Load(), settings);
            Assert.DoesNotThrow(() => validator.Validate(save, definition));
            // Older layouts grew an extra outer relay pair with the roster; such saves no longer match.
            save.ReinforcementZones = new ReinforcementZoneSave[save.ReinforcementZones.Length + 2];
            Assert.That(Assert.Throws<InvalidDataException>(() => validator.Validate(save, definition)).Message,
                Does.Contain("reinforcement zones; the map has"));
        }

        [TestCase(24)]
        [TestCase(36)]
        public void Validator_AcceptsCurrentAndLegacySurvivalSiteCounts(int siteCount)
        {
            using var assets = new CachedAssetService(new AddressableHandleLoader());
            MapGenerationSettings settings = AssetDatabase.LoadAssetAtPath<MapGenerationSettings>(
                "Assets/Settings/Data/Models/Map/MapGenerationSettings.asset");
            BattleDefinition definition = SurvivalPreset.Create(new SurvivalSettings(TestFactions.EMPIRE, null,
                TestFactions.REBELLION, MapSize.Small, EnemyAiDifficulty.Medium, true), TestPlanets.CORUSCANT).Build();
            BattleSaveHeader header = BattleSaveHeader.Create(GameMode.Survival, BattleSaveSlot.Quicksave,
                DateTime.UtcNow, 10f, GameSpeed.Normal);
            BattleSave save = BattleSave.Create(header, BattleSetupSave.From(definition),
                CameraPoseSave.Create(Vector3.zero, Quaternion.identity, 500f),
                Array.Empty<UnitSave>(), Array.Empty<StructureSave>());
            save.Survival = SurvivalSave.Create(1, SurvivalPhase.Preparation, 0f, 0, Array.Empty<UnitTypeSave>(), 0, 0f);
            save.CaptureSites = Enumerable.Range(0, siteCount).Select(_ => CaptureSiteSave.Create(
                PlayerId.None, CaptureSiteState.Neutral, PlayerId.None, 0f, SiteFacilityType.Mining, 0f, 0L)).ToArray();

            var validator = new BattleSaveValidator(assets, TestSaveMigrations.Load(), settings);
            Assert.DoesNotThrow(() => validator.Validate(save, definition));
        }

        [Test]
        public void Validator_RejectsPendingSurvivalUnitThatNoRosterFields()
        {
            using var assets = new CachedAssetService(new AddressableHandleLoader());
            MapGenerationSettings settings = AssetDatabase.LoadAssetAtPath<MapGenerationSettings>(
                "Assets/Settings/Data/Models/Map/MapGenerationSettings.asset");
            BattleDefinition definition = SurvivalPreset.Create(new SurvivalSettings(TestFactions.EMPIRE, null,
                TestFactions.REBELLION, MapSize.Small, EnemyAiDifficulty.Medium, true), TestPlanets.CORUSCANT).Build();
            BattleSaveHeader header = BattleSaveHeader.Create(GameMode.Survival, BattleSaveSlot.Quicksave,
                DateTime.UtcNow, 10f, GameSpeed.Normal);
            BattleSave save = BattleSave.Create(header, BattleSetupSave.From(definition),
                CameraPoseSave.Create(Vector3.zero, Quaternion.identity, 500f),
                Array.Empty<UnitSave>(), Array.Empty<StructureSave>());
            // The legacy Delta-7 is a defined type that no roster fields, so the squadron factory cannot spawn it.
            Assert.That(assets.Load<FactionCatalog>(nameof(FactionCatalog))
                .TryGetSquadronFactionData(TestUnits.DELTA7, out _), Is.False);
            save.Survival = SurvivalSave.Create(1, SurvivalPhase.Preparation, 0f, 0,
                new[] { UnitTypeSave.From(UnitTypeId.Squadron(TestUnits.DELTA7)) }, 0, 0f);
            save.CaptureSites = Enumerable.Range(0, 24).Select(_ => CaptureSiteSave.Create(
                PlayerId.None, CaptureSiteState.Neutral, PlayerId.None, 0f, SiteFacilityType.Mining, 0f, 0L)).ToArray();

            var validator = new BattleSaveValidator(assets, TestSaveMigrations.Load(), settings);
            Assert.That(Assert.Throws<InvalidDataException>(() => validator.Validate(save, definition)).Message,
                Does.Contain("pending wave unit"));
        }

        [TestCase(MapSpec.NO_DOCK_LIMIT)]
        [TestCase(1)]
        [TestCase(0)]
        public void Validator_ExpectsTheDockSitesTheMapMayHold(int dockLimit)
        {
            using var assets = new CachedAssetService(new AddressableHandleLoader());
            MapGenerationSettings settings = AssetDatabase.LoadAssetAtPath<MapGenerationSettings>(
                "Assets/Settings/Data/Models/Map/MapGenerationSettings.asset");
            BattleDefinition defaults = SkirmishPreset.Default(TestGameDefaults.Load());
            BattleDefinition definition = SkirmishPreset.Create(defaults.Slots, defaults.Map.Planet, MapSize.Large,
                defaults.VictoryCondition, defaults.StartingMoney, true, BattleRuleset.Standard, 0, dockLimit).Build();
            BattleSaveHeader header = BattleSaveHeader.Create(GameMode.Skirmish, BattleSaveSlot.Quicksave,
                DateTime.UtcNow, 10f, GameSpeed.Normal);
            BattleSave save = BattleSave.Create(header, BattleSetupSave.From(definition),
                CameraPoseSave.Create(Vector3.zero, Quaternion.identity, 500f),
                Array.Empty<UnitSave>(), Array.Empty<StructureSave>());
            save.ReinforcementZones = CreateDefaultReinforcementZones(settings, definition);
            CaptureSiteSave[] sites = CreateDefaultCaptureSites(settings, definition);
            int docks = Math.Min(dockLimit, settings.GetSize(MapSize.Large).DockCount);
            for (int i = sites.Length - docks; i < sites.Length; i++)
                sites[i] = CaptureSiteSave.Create(TestPlayers.Human, CaptureSiteState.Owned, PlayerId.None,
                    0f, SiteFacilityType.None, 0f, 0L);
            BattleSaveValidator validator = new BattleSaveValidator(assets, TestSaveMigrations.Load(), settings);

            // Only the first dock is guaranteed: a map holds any count from one dock up to all it aims for.
            int fewest = sites.Length - Math.Max(0, docks - 1);
            foreach (int count in new[] { fewest, sites.Length })
            {
                save.CaptureSites = sites.Take(count).ToArray();
                Assert.DoesNotThrow(() => validator.Validate(save, definition), $"{count} sites");
            }

            foreach (int count in new[] { fewest - 1, sites.Length + 1 })
            {
                save.CaptureSites = Enumerable.Range(0, count).Select(_ => CaptureSiteSave.Create(
                    PlayerId.None, CaptureSiteState.Neutral, PlayerId.None, 0f, SiteFacilityType.Mining, 0f, 0L)).ToArray();
                Assert.That(Assert.Throws<InvalidDataException>(() => validator.Validate(save, definition)).Message,
                    Does.Contain("capture sites; the map has"), $"{count} sites");
            }
        }

        private static CaptureSiteSave[] CreateDefaultCaptureSites(MapGenerationSettings mapSettings, BattleDefinition definition)
        {
            MapSizeSettings size = mapSettings.GetSize(definition.Map.Size)
                .ForArchetype(mapSettings.PlanetCatalog.Get(definition.Map.Planet), definition.Slots.Count);
            int count = definition.Slots.Count * (1 + mapSettings.HomeSatelliteCount) +
                mapSettings.MainZoneMiningCount + mapSettings.MainZoneSatelliteCount +
                2 * size.AdditionalZonePairCount * (1 + mapSettings.AdditionalZoneSatelliteCount) +
                size.FreeSatelliteCount + Math.Min(definition.Map.DockLimit, size.DockCount);
            var sites = new CaptureSiteSave[count];
            for (int i = 0; i < count; i++)
                sites[i] = CaptureSiteSave.Create(PlayerId.None, CaptureSiteState.Neutral, PlayerId.None, 0f, SiteFacilityType.Mining, 0f, 0L);
            return sites;
        }

        private static ReinforcementZoneSave[] CreateDefaultReinforcementZones(MapGenerationSettings mapSettings, BattleDefinition definition)
        {
            int count = 1 + 2 * mapSettings.GetSize(definition.Map.Size)
                .ForArchetype(mapSettings.PlanetCatalog.Get(definition.Map.Planet), definition.Slots.Count).AdditionalZonePairCount;
            var zones = new ReinforcementZoneSave[count];
            for (int i = 0; i < count; i++)
                zones[i] = ReinforcementZoneSave.Create(PlayerId.None, PlayerId.None, 0f, false);
            return zones;
        }

        private sealed class ThrowingSaveSource : IBattleSaveSource
        {
            public void Capture(BattleSave save) { }
            public void RestoreBeforeUnits(BattleSave save) =>
                throw new InvalidOperationException("Simulated restore failure.");
            public void RestoreAfterUnits(BattleRestoreContext context) { }
        }

        [UnityTest]
        public IEnumerator SaveActions_DisposedDuringWrite_DoesNotNotifyCompletion() =>
            DisposeDuringSave(false);

        [UnityTest]
        public IEnumerator SaveActions_DisposedDuringFailedWrite_DoesNotNotifyFailure() =>
            DisposeDuringSave(true);

        private IEnumerator DisposeDuringSave(bool fail)
        {
            _state.SetState(BattleState.Running);
            BattleDefinition battle = SkirmishPreset.Default(TestGameDefaults.Load());
            using var repository = new BlockingRepository(fail);
            var service = new BattleSaveService(battle, _state, _camera, _cinematic,
                new BattleClock(_state), repository,
                new UnitSaveService(new EntityLocator(), new PlayerFactoryLookup(), null),
                Array.Empty<IBattleSaveSource>());
            using var actions = new BattleSaveActions(service, repository, null, battle);
            var statuses = new List<string>();
            actions.StatusChanged += statuses.Add;
            Task save = actions.SaveAsync(BattleSaveSlot.Quicksave);
            float deadline = Time.realtimeSinceStartup + 10f;
            try
            {
                while (!repository.Started.IsSet && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(repository.Started.IsSet, Is.True, "Save did not reach the worker thread.");
                Assert.That(service.IsSaving, Is.True);
                Assert.That(statuses.Count, Is.EqualTo(1));
                actions.Dispose();
            }
            finally { repository.Continue.Set(); }
            while (!save.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(save.IsCompleted, Is.True, "Save did not finish after releasing the repository.");
            save.GetAwaiter().GetResult();
            Assert.That(service.IsSaving, Is.False);
            Assert.That(statuses.Count, Is.EqualTo(1), "Disposed battle must not receive a save continuation.");
            Assert.That(actions.Status, Is.EqualTo(statuses[0]));
            Assert.That(actions.CanSave, Is.False);
            Task ignored = actions.SaveAsync(BattleSaveSlot.Quicksave);
            Assert.That(ignored.IsCompleted, Is.True);
            Assert.That(repository.WriteCount, Is.EqualTo(1));
        }

        private sealed class BlockingRepository : IBattleSaveRepository, IDisposable
        {
            private readonly bool _fail;
            public ManualResetEventSlim Started { get; } = new ManualResetEventSlim();
            public ManualResetEventSlim Continue { get; } = new ManualResetEventSlim();
            public int WriteCount { get; private set; }

            public BlockingRepository(bool fail) { _fail = fail; }

            public void Save(BattleSave save)
            {
                WriteCount++;
                Started.Set();
                if (!Continue.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
                if (_fail) throw new IOException("Test write failure.");
            }

            public BattleSave Load(GameMode mode, BattleSaveSlot slot) => throw new NotSupportedException();
            public void Delete(GameMode mode, BattleSaveSlot slot) => throw new NotSupportedException();
            public IReadOnlyList<BattleSaveHeader> List(GameMode mode) => throw new NotSupportedException();
            public void Dispose()
            {
                Started.Dispose();
                Continue.Dispose();
            }
        }

        private BattleSaveService CreateService(BattleDefinition battle) =>
            new BattleSaveService(battle, _state, _camera, _cinematic, new BattleClock(_state), _repository,
                new UnitSaveService(new EntityLocator(), new PlayerFactoryLookup(), null), Array.Empty<IBattleSaveSource>());

        [TestCase(BattleState.NotInitialized, false)]
        [TestCase(BattleState.Loading, false)]
        [TestCase(BattleState.Running, true)]
        [TestCase(BattleState.Paused, true)]
        [TestCase(BattleState.Ended, true)]
        public void QuickLoad_AllowsEndedBattlesButNotStartup(BattleState state, bool allowed)
        {
            var battle = SkirmishPreset.Default(TestGameDefaults.Load());
            _state.SetState(BattleState.Running);
            var service = CreateService(battle);
            _repository.Save(service.Capture(BattleSaveSlot.Quicksave));
            var game = new LoadCommandStub();
            var actions = new BattleSaveActions(service, _repository, game, battle);
            _state.SetState(state);

            actions.QuickLoad();

            Assert.That(game.Loaded != null, Is.EqualTo(allowed));
            Assert.That(service.CanLoad, Is.EqualTo(allowed));
            if (!allowed) Assert.That(actions.Status, Does.StartWith("Load failed:"));
        }

        private sealed class LoadCommandStub : IGameFlow
        {
            public BattleSave Loaded { get; private set; }
            public void ExitGame() { }
            public void StartBattle(BattleDefinition definition) { }
            public void LoadBattle(BattleSave save) => Loaded = save;
        }

        private sealed class FakeCinematic : ICinematicReturnPose
        {
            public bool IsActive { get; set; }
            public Vector3 Position { get; set; }
            public Quaternion Rotation { get; set; } = Quaternion.identity;

            public bool TryGetReturnPose(out Vector3 position, out Quaternion rotation)
            {
                position = Position;
                rotation = Rotation;
                return IsActive;
            }
        }

        private sealed class FakeCamera : ICameraService
        {
            public FakeCamera(Transform transform, float zoomTargetHeight)
            {
                CameraTransform = transform;
                ZoomTargetHeight = zoomTargetHeight;
            }

            public Vector3 CameraPosition => CameraTransform.position;
            public Transform CameraTransform { get; }
            public Vector3 CameraForward => CameraTransform.forward;
            public float FieldOfView => 60f;
            public UnityEngine.Camera SceneCamera => null;
            public float ZoomTargetHeight { get; }

            public Vector3 GetWorldPoint(Vector2 point, Vector3 origin) => default;
            public RaycastHit ScreenPointToRay(Vector2 point) => default;
            public int ScreenPointRaycastAll(Vector2 point, RaycastHit[] results) => 0;
            public Vector3 WorldToViewportPoint(Vector3 point) => default;
            public Vector2 WorldToScreenPoint(Vector3 position) => default;
            public IReadOnlyList<Vector3> GetGroundFootprint(Vector2 min, Vector2 max) => Array.Empty<Vector3>();
            public void MoveTo(Vector3 point) { }
            public void SetPose(Vector3 position, Quaternion rotation) { }
            public float RestoredZoom { get; private set; }
            public void RestorePose(Vector3 position, Quaternion rotation, float zoomTargetHeight)
            {
                CameraTransform.SetPositionAndRotation(position, rotation);
                RestoredZoom = zoomTargetHeight;
            }
            public void SetCullingMask(LayerMask mask) { }
        }
    }
}
