using EmpireAtWar.Ui.Hud;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Platform.Assets;
using EmpireAtWar.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;
using UnityEngine.ResourceManagement;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using ShipEntity = EmpireAtWar.Battle.Entities.Ships.Ship;
using MiningFacilityEntity = EmpireAtWar.Battle.Entities.MiningFacilities.MiningFacility;
using SpaceStationEntity = EmpireAtWar.Battle.Entities.SpaceStations.SpaceStation;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Core")]
    public sealed class BattleAssetPreloaderTests
    {
        [TestCase(GameMode.Skirmish, TestFactions.REPUBLIC, TestFactions.SEPARATIST)]
        [TestCase(GameMode.Skirmish, TestFactions.EMPIRE, TestFactions.REBELLION)]
        [TestCase(GameMode.Survival, TestFactions.REPUBLIC, TestFactions.SEPARATIST)]
        [TestCase(GameMode.Survival, TestFactions.EMPIRE, TestFactions.REBELLION)]
        [TestCase(GameMode.BattleSimulation, TestFactions.REPUBLIC, TestFactions.SEPARATIST)]
        [TestCase(GameMode.BattleSimulation, TestFactions.EMPIRE, TestFactions.REBELLION)]
        public void Prepare_TransfersTypedCacheAndItsHandleOwnership(GameMode mode, FactionType first, FactionType second)
        {
            BattleDefinition battle = CreateBattle(mode, first, second);
            using (var loader = new EditorAssetLoader())
            using (var preloader = new BattleAssetPreloader(loader, new UiBattlePreload(), PlanetTestAssets.LoadCatalog()))
            {
                preloader.PrepareAsync(battle, true, CancellationToken.None).GetAwaiter().GetResult();
                int loadedCount = loader.Handles.Count;
                using (CachedAssetService assets = preloader.TakeAssets())
                {
                    preloader.Dispose();
                    Assert.That(loader.Handles.All(handle => handle.IsValid()), Is.True);
                    FactionCatalog factions = assets.Load<FactionCatalog>(nameof(FactionCatalog));
                    UnitCatalog units = assets.Load<UnitCatalog>(nameof(UnitCatalog));
                    SpaceStationData stations = assets.Load<SpaceStationData>(nameof(SpaceStationData));
                    foreach (FactionType factionType in new[] { first, second })
                    {
                        FactionDefinition faction = factions.Get(factionType);
                        foreach (MiningFacilityType mining in faction.MiningFacilities)
                        {
                            if (!battle.HasFeature(BattleFeatures.MiningSites)) break;
                            MiningFacilityDefinition facility = EditorStructureCatalog.LoadFacilities().GetDefinition(mining);
                            assets.LoadComponent<MiningFacilityEntity>(facility.ViewAddress);
                            assets.Load<MiningFacilityData>(facility.DataAddress);
                        }
                        assets.LoadComponent<SpaceStationEntity>(SpaceStationAssets.GetViewKey(faction));
                        foreach (ShipType ship in faction.Ships.Keys)
                        {
                            ShipData data = assets.Load<ShipData>(units.GetShip(ship).Data.AssetGUID);
                            assets.LoadComponent<ShipEntity>(units.GetShip(ship).View.AssetGUID);
                            if (data.Wreck != null) assets.LoadComponent<UnitWreckVfx>(data.Wreck.PrefabKey);
                        }
                        foreach (SquadronType squadron in faction.Squadrons.Keys)
                        {
                            assets.Load<SquadronData>(units.GetSquadron(squadron).Data.AssetGUID);
                            assets.LoadComponent<Squadron>(units.GetSquadron(squadron).View.AssetGUID);
                        }
                        if (stations.TryGetWrecks(factionType, out var stationWrecks))
                            foreach (var stationWreck in stationWrecks.Levels)
                                assets.LoadComponent<UnitWreckVfx>(stationWreck.PrefabKey);
                    }
                    assets.Load<GameObject>("CoreGameUi");
                    assets.Load<GameObject>("ControlGroupUi");
                    foreach (DefendPlatformDefinition platform in EditorStructureCatalog.LoadPlatforms().Platforms)
                    {
                        if (!battle.HasFeature(BattleFeatures.DefendPlatforms)) break;
                        DefendPlatformData data = assets.Load<DefendPlatformData>(platform.DataAddress);
                        assets.LoadComponent<DefendPlatform>(platform.ViewAddress);
                        if (data.Wreck != null) assets.LoadComponent<UnitWreckVfx>(data.Wreck.PrefabKey);
                    }
                    if (mode == GameMode.Survival) assets.Load<GameObject>("SurvivalHudUi");
                    if (mode == GameMode.BattleSimulation) assets.Load<GameObject>("SimulationHudUi");
                    Assert.That(loader.Handles.Count, Is.EqualTo(loadedCount), "Factory keys and types must hit the preload cache.");
                    Assert.That(loader.Handles.All(handle => handle.IsValid()), Is.True);
                    Assert.Throws<InvalidOperationException>(() => preloader.TakeAssets());
                }
                Assert.That(loader.Handles.All(handle => !handle.IsValid()), Is.True);
            }
        }

        [TestCase(TestFactions.REPUBLIC, TestFactions.SEPARATIST)]
        [TestCase(TestFactions.EMPIRE, TestFactions.REBELLION)]
        public void Prepare_WithoutRestoreLeavesUnitViewsAndWrecksToTheWarmup(FactionType first, FactionType second)
        {
            BattleDefinition battle = CreateBattle(GameMode.Skirmish, first, second);
            using (var loader = new EditorAssetLoader())
            using (var preloader = new BattleAssetPreloader(loader, new UiBattlePreload(), PlanetTestAssets.LoadCatalog()))
            {
                preloader.PrepareAsync(battle, false, CancellationToken.None).GetAwaiter().GetResult();
                using (CachedAssetService assets = preloader.TakeAssets())
                {
                    int requiredCount = loader.Handles.Count;
                    List<string> deferred = BattleAssetPreload.DeferredPrefabKeys(assets, battle);
                    Assert.That(loader.Handles.Count, Is.EqualTo(requiredCount), "Deferred keys come from preloaded data.");
                    FactionCatalog factions = assets.Load<FactionCatalog>(nameof(FactionCatalog));
                    UnitCatalog units = assets.Load<UnitCatalog>(nameof(UnitCatalog));
                    ShipDefinition[] ships = new[] { first, second }
                        .SelectMany(faction => factions.Get(faction).Ships.Keys).Select(units.GetShip).ToArray();
                    foreach (ShipDefinition ship in ships)
                    {
                        Assert.That(deferred.Contains(ship.View.AssetGUID), Is.EqualTo(!ship.PreloadView), ship.Key);
                    }
                    if (first == TestFactions.REPUBLIC)
                    {
                        foreach (ShipType required in new[] { TestUnits.CR70, TestUnits.PROVIDENCE })
                        {
                            Assert.That(units.GetShip(required).PreloadView, Is.True, UnitKeys.Get(required));
                            assets.LoadComponent<ShipEntity>(units.GetShip(required).View.AssetGUID);
                        }
                        Assert.That(loader.Handles.Count, Is.EqualTo(requiredCount));
                    }

                    foreach (string key in deferred) assets.BeginPreload<GameObject>(key);
                    assets.CompletePreloadsAsync(CancellationToken.None).GetAwaiter().GetResult();
                    Assert.That(loader.Handles.Count, Is.EqualTo(requiredCount + deferred.Distinct().Count()),
                        "Required preload must not contain deferred prefabs.");

                    int warmedCount = loader.Handles.Count;
                    foreach (ShipDefinition ship in ships)
                    {
                        assets.LoadComponent<ShipEntity>(ship.View.AssetGUID);
                    }
                    assets.LoadComponent<BoxCollider>("MiningFacilityView");
                    foreach (DefendPlatformDefinition platform in EditorStructureCatalog.LoadPlatforms().Platforms)
                    {
                        DefendPlatformData data = assets.Load<DefendPlatformData>(platform.DataAddress);
                        assets.LoadComponent<DefendPlatform>(platform.ViewAddress);
                        if (data.Wreck != null) assets.LoadComponent<UnitWreckVfx>(data.Wreck.PrefabKey);
                    }
                    Assert.That(loader.Handles.Count, Is.EqualTo(warmedCount), "Factory keys must hit the warmed cache.");
                }
                Assert.That(loader.Handles.All(handle => !handle.IsValid()), Is.True);
            }
        }

        // Restoring loads every prefab up front, so nothing of a switched-off feature may appear in the whole set.
        [Test]
        public void Prepare_WithoutPlatformsAndMining_LoadsNothingOfThem()
        {
            BattleDefinition battle = CreateBattle(GameMode.Skirmish, TestFactions.EMPIRE, TestFactions.REBELLION)
                .LimitedTo(BattleFeatures.All & ~(BattleFeatures.DefendPlatforms | BattleFeatures.MiningSites));
            using (var loader = new EditorAssetLoader())
            using (var preloader = new BattleAssetPreloader(loader, new UiBattlePreload(), PlanetTestAssets.LoadCatalog()))
            {
                preloader.PrepareAsync(battle, true, CancellationToken.None).GetAwaiter().GetResult();
                using (preloader.TakeAssets())
                {
                    Object[] loaded = loader.Handles.Select(handle => (Object)handle.Result).ToArray();
                    Assert.That(loaded.OfType<DefendPlatformData>(), Is.Empty);
                    Assert.That(loaded.OfType<MiningFacilityData>(), Is.Empty);
                    foreach (GameObject prefab in loaded.OfType<GameObject>())
                    {
                        Assert.That(prefab.GetComponent<DefendPlatform>(), Is.Null, prefab.name);
                        Assert.That(prefab.GetComponent<MiningFacilityEntity>(), Is.Null, prefab.name);
                    }
                }
            }
        }

        [Test]
        public void PreloadKey_DiffersOnlyForFeaturesThatChangeTheAssets()
        {
            BattleDefinition battle = CreateBattle(GameMode.Skirmish, TestFactions.EMPIRE, TestFactions.REBELLION);
            var key = new BattlePreloadKey(battle, false);
            foreach (BattleFeatures feature in new[] { BattleFeatures.DefendPlatforms, BattleFeatures.MiningSites })
                Assert.That(new BattlePreloadKey(battle.LimitedTo(BattleFeatures.All & ~feature), false),
                    Is.Not.EqualTo(key), feature.ToString());
            Assert.That(new BattlePreloadKey(battle.LimitedTo(BattleFeatures.All & ~BattleFeatures.SuperWeapons), false),
                Is.EqualTo(key), "The super weapons toggle must not load the battle's assets again.");
        }

        // The setup screen knows nothing of the game's features; the battle it starts is limited to them.
        [Test]
        public void Request_IsLimitedToTheGameFeatures_AndMatchesTheStartedBattle()
        {
            const BattleFeatures GAME_FEATURES = BattleFeatures.All & ~BattleFeatures.DefendPlatforms;
            BattleDefinition battle = SkirmishPreset.Default(TestGameDefaults.Load());
            using (var loader = new EditorAssetLoader())
            using (var preloader = new BattleAssetPreloader(loader, new UiBattlePreload(), PlanetTestAssets.LoadCatalog(),
                       settleSeconds: 0f, gameFeatures: GAME_FEATURES))
            {
                preloader.Request(battle);
                int requested = loader.Handles.Count;

                BattleDefinition started = battle.LimitedTo(GAME_FEATURES);
                preloader.Claim(started, false);
                preloader.PrepareAsync(started, false, CancellationToken.None).GetAwaiter().GetResult();

                // The start adds only the map's planet prefab.
                Assert.That(loader.Handles.Count, Is.EqualTo(requested + 1));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Prepare_CancellationOrFailureReleasesAllPendingHandles(bool cancel)
        {
            using (var cancellation = new CancellationTokenSource())
            using (var loader = new EditorAssetLoader())
            using (var preloader = new BattleAssetPreloader(loader, new UiBattlePreload(), PlanetTestAssets.LoadCatalog()))
            {
                if (cancel)
                    loader.AfterLoad = () => { if (loader.Handles.Count == 4) cancellation.Cancel(); };
                else
                    loader.FailKey = "StationLevelData";
                TestDelegate prepare = () => preloader.PrepareAsync(
                    SkirmishPreset.Default(TestGameDefaults.Load()), false, cancellation.Token).GetAwaiter().GetResult();
                if (cancel) Assert.Throws<OperationCanceledException>(prepare);
                else Assert.Throws<InvalidOperationException>(prepare);
                Assert.That(loader.Handles.Count, Is.GreaterThan(1));
                Assert.That(loader.Handles.All(handle => !handle.IsValid()), Is.True);
                Assert.Throws<InvalidOperationException>(() => preloader.TakeAssets());
            }
        }

        // A setup screen requests the assets; Start claims them; the menu scope then closes and cancels.
        [Test]
        public void Request_IsReusedByTheBattleStartAndOutlivesTheSetupScreen()
        {
            BattleDefinition battle = SkirmishPreset.Default(TestGameDefaults.Load());
            using (var loader = new EditorAssetLoader())
            using (var preloader = new BattleAssetPreloader(loader, new UiBattlePreload(), PlanetTestAssets.LoadCatalog(), settleSeconds: 0f))
            {
                preloader.Request(battle);
                int requested = loader.Handles.Count;
                Assert.That(requested, Is.GreaterThan(1));

                preloader.Claim(battle, false);
                preloader.Cancel();
                preloader.PrepareAsync(battle, false, CancellationToken.None).GetAwaiter().GetResult();

                // The start adds only the map's planet prefab.
                Assert.That(loader.Handles.Count, Is.EqualTo(requested + 1), "The battle start must not load the set again.");
                using (preloader.TakeAssets())
                    Assert.That(loader.Handles.All(handle => handle.IsValid()), Is.True);
            }
        }

        [Test]
        public void Request_ForTheSameAssetsLoadsNothingMore()
        {
            using (var loader = new EditorAssetLoader())
            using (var preloader = new BattleAssetPreloader(loader, new UiBattlePreload(), PlanetTestAssets.LoadCatalog(), settleSeconds: 0f))
            {
                preloader.Request(CreateBattle(GameMode.Skirmish, TestFactions.REPUBLIC, TestFactions.SEPARATIST));
                int requested = loader.Handles.Count;

                preloader.Request(CreateBattle(GameMode.Skirmish, TestFactions.REPUBLIC, TestFactions.SEPARATIST));

                Assert.That(loader.Handles.Count, Is.EqualTo(requested));
            }
        }

        private static readonly Exception[] REQUEST_FAILURES =
        {
            new InvalidOperationException("Injected asset-load failure."),
            new KeyNotFoundException("Injected unexpected failure.")
        };

        // Nobody awaits a setup-screen request, so a failure of any type is logged and leaves nothing behind.
        [TestCaseSource(nameof(REQUEST_FAILURES))]
        public void Request_ThatFailsIsLoggedAndReleased_AndTheSameBattleCanBeRequestedAgain(Exception failure)
        {
            BattleDefinition battle = SkirmishPreset.Default(TestGameDefaults.Load());
            using (var loader = new EditorAssetLoader { FailKey = "StationLevelData", Failure = failure })
            using (var preloader = new BattleAssetPreloader(loader, new UiBattlePreload(), PlanetTestAssets.LoadCatalog(), settleSeconds: 0f))
            {
                LogAssert.Expect(LogType.Exception, new Regex(Regex.Escape(failure.Message)));
                preloader.Request(battle);

                Assert.That(loader.Handles, Is.Not.Empty);
                Assert.That(loader.Handles.All(handle => !handle.IsValid()), Is.True);

                loader.FailKey = null;
                preloader.Request(battle);
                Assert.That(loader.Handles.Any(handle => handle.IsValid()), Is.True, "A failed request must not block the next one.");
            }
        }

        [Test]
        public void Request_ForOtherAssetsReleasesThePreviousSetFirst()
        {
            using (var loader = new EditorAssetLoader())
            using (var preloader = new BattleAssetPreloader(loader, new UiBattlePreload(), PlanetTestAssets.LoadCatalog(), settleSeconds: 0f))
            {
                preloader.Request(CreateBattle(GameMode.Skirmish, TestFactions.REPUBLIC, TestFactions.SEPARATIST));
                List<AsyncOperationHandle> first = loader.Handles.ToList();

                preloader.Request(CreateBattle(GameMode.Skirmish, TestFactions.EMPIRE, TestFactions.REBELLION));

                Assert.That(first.All(handle => !handle.IsValid()), Is.True);
                Assert.That(loader.Handles.Count, Is.GreaterThan(first.Count));
            }
        }

        [Test]
        public void Cancel_ReleasesTheRequestedSet_AndABattleStartForOtherAssetsReleasesItToo()
        {
            using (var loader = new EditorAssetLoader())
            using (var preloader = new BattleAssetPreloader(loader, new UiBattlePreload(), PlanetTestAssets.LoadCatalog(), settleSeconds: 0f))
            {
                preloader.Request(CreateBattle(GameMode.Skirmish, TestFactions.REPUBLIC, TestFactions.SEPARATIST));
                preloader.Cancel();
                Assert.That(loader.Handles.All(handle => !handle.IsValid()), Is.True);

                preloader.Request(CreateBattle(GameMode.Skirmish, TestFactions.REPUBLIC, TestFactions.SEPARATIST));
                List<AsyncOperationHandle> requested = loader.Handles.Where(handle => handle.IsValid()).ToList();
                preloader.Claim(CreateBattle(GameMode.Skirmish, TestFactions.EMPIRE, TestFactions.REBELLION), false);

                Assert.That(requested, Is.Not.Empty);
                Assert.That(requested.All(handle => !handle.IsValid()), Is.True);
            }
        }

        // Restart: the closing battle hands its assets to the battle that is starting.
        [Test]
        public void Restart_KeepsTheClosingBattlesAssetsForTheNewBattle()
        {
            BattleDefinition battle = SkirmishPreset.Default(TestGameDefaults.Load());
            using (var loader = new EditorAssetLoader())
            using (var preloader = new BattleAssetPreloader(loader, new UiBattlePreload(), PlanetTestAssets.LoadCatalog(), settleSeconds: 0f))
            {
                preloader.PrepareAsync(battle, false, CancellationToken.None).GetAwaiter().GetResult();
                CachedAssetService assets = preloader.TakeAssets();
                int loaded = loader.Handles.Count;

                preloader.Claim(battle, false);
                Assert.That(preloader.TryKeep(battle, assets), Is.True);
                preloader.PrepareAsync(battle, false, CancellationToken.None).GetAwaiter().GetResult();

                Assert.That(loader.Handles.Count, Is.EqualTo(loaded), "A restart must not load the battle's assets again.");
                using (CachedAssetService restarted = preloader.TakeAssets())
                {
                    Assert.That(restarted, Is.SameAs(assets));
                    Assert.That(loader.Handles.All(handle => handle.IsValid()), Is.True);
                }
            }
        }

        [Test]
        public void ClosingBattle_IsNotKeptWithoutAStartingBattleOrForOtherAssets()
        {
            BattleDefinition battle = CreateBattle(GameMode.Skirmish, TestFactions.REPUBLIC, TestFactions.SEPARATIST);
            using (var loader = new EditorAssetLoader())
            using (var preloader = new BattleAssetPreloader(loader, new UiBattlePreload(), PlanetTestAssets.LoadCatalog(), settleSeconds: 0f))
            {
                preloader.PrepareAsync(battle, false, CancellationToken.None).GetAwaiter().GetResult();
                using (CachedAssetService assets = preloader.TakeAssets())
                {
                    // Exit to the menu: no battle is starting.
                    Assert.That(preloader.TryKeep(battle, assets), Is.False);

                    preloader.Claim(CreateBattle(GameMode.Skirmish, TestFactions.EMPIRE, TestFactions.REBELLION), false);
                    Assert.That(preloader.TryKeep(battle, assets), Is.False);
                }
            }
        }

        private static BattleDefinition CreateBattle(GameMode mode, FactionType first, FactionType second)
        {
            if (mode == GameMode.Survival)
                return SurvivalPreset.Create(new SurvivalSettings(first, first, second, MapSize.Small,
                    EnemyAiDifficulty.Medium, true), TestPlanets.CORUSCANT).Build();
            if (mode == GameMode.BattleSimulation)
            {
                var catalog = AssetDatabase.LoadAssetAtPath<FactionCatalog>(AssetDatabase.GUIDToAssetPath(
                    AssetDatabase.FindAssets("t:FactionCatalog").Single()));
                var firstFleet = new[] { new SimulationFleetEntry(UnitTypeId.Ship(catalog.Get(first).Ships.Keys.First()), 1) };
                var secondFleet = new[] { new SimulationFleetEntry(UnitTypeId.Ship(catalog.Get(second).Ships.Keys.First()), 1) };
                return SimulationPreset.Create(new SimulationSetup(first, second, firstFleet, secondFleet, 1000f, 30f, false), TestPlanets.CORUSCANT).Build();
            }
            var players = new[]
            {
                new PlayerSlot(new PlayerId(0), new TeamId(0), first, PlayerController.Human, EnemyAiDifficulty.Medium, 0),
                new PlayerSlot(new PlayerId(1), new TeamId(1), second, PlayerController.Ai, EnemyAiDifficulty.Medium, 1)
            };
            return SkirmishPreset.Create(players, TestPlanets.CORUSCANT, MapSize.Small,
                BattleVictoryCondition.DestroyEnemyFleet, 1000f, true, BattleRuleset.Standard, 123, MapSpec.NO_DOCK_LIMIT).Build();
        }

        private sealed class EditorAssetLoader : IAssetHandleLoader, IDisposable
        {
            private readonly ResourceManager _resourceManager = new ResourceManager();
            private readonly AssetMappingData _mapping = AssetDatabase.LoadAssetAtPath<AssetMappingData>(
                "Assets/Settings/AssetMappingData.asset");
            private readonly AddressableAssetSettings _settings = AddressableAssetSettingsDefaultObject.Settings;

            public List<AsyncOperationHandle> Handles { get; } = new List<AsyncOperationHandle>();
            public string FailKey { get; set; }
            public Exception Failure { get; set; } = new InvalidOperationException("Injected asset-load failure.");
            public Action AfterLoad { get; set; } = () => { };

            public AsyncOperationHandle<TSource> Load<TSource>(string key) where TSource : Object
            {
                if (key == FailKey) throw Failure;
                string resolved = _mapping.GetAssetKey(key);
                AddressableAssetEntry entry = _settings.FindAssetEntry(resolved) ?? _settings.groups
                    .SelectMany(group => group.entries).SingleOrDefault(candidate => candidate.address == resolved);
                Assert.That(entry, Is.Not.Null, $"Missing Addressable key: {key} ({resolved}).");
                TSource asset = AssetDatabase.LoadAssetAtPath<TSource>(entry.AssetPath);
                Assert.That(asset, Is.Not.Null, $"{key} must resolve as {typeof(TSource).Name}: {entry.AssetPath}.");
                AsyncOperationHandle<TSource> handle = _resourceManager.CreateCompletedOperation(asset, string.Empty);
                Handles.Add(handle);
                AfterLoad();
                return handle;
            }

            public void Dispose()
            {
                foreach (AsyncOperationHandle handle in Handles)
                    if (handle.IsValid()) handle.Release();
                _resourceManager.Dispose();
            }
        }
    }
}
