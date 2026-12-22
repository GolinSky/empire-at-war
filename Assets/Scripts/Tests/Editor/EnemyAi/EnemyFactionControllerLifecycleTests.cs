using System;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using EmpireAtWar.Battle.Players;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using ShipEntity = EmpireAtWar.Battle.Entities.Ships.Ship;

namespace EmpireAtWar.Tests.Editor
{
    [Category("EnemyAi")]
    public sealed class EnemyFactionControllerLifecycleTests
    {
        private const BindingFlags PRIVATE_INSTANCE =
            BindingFlags.Instance | BindingFlags.NonPublic;

        [TestCase(false)]
        [TestCase(true)]
        public void Reserve_HoldsMixedWaveUntilSupportOrOpeningRelease(bool openingRelease)
        {
            EnemyBuildQueue queue = new EnemyBuildQueue();
            FactionData data = new FactionData();
            var flagship = new ShipUnitRequest(data, ShipType.Tector);
            var escort = new SquadronUnitRequest(data, SquadronType.V19Torrent);
            List<UnitRequest> arrived = new List<UnitRequest>();
            queue.Add(flagship, 2f);
            queue.Advance(2f, arrived.Add, minimumReadyCombatUnits: 2);
            Assert.That(arrived, Is.Empty);
            Assert.That(queue.Builds[0].TimeLeft, Is.Zero);

            queue.Add(escort, 5f);
            int minimumReady = openingRelease ? 0 : 2;
            queue.Advance(1f, arrived.Add, minimumReady);
            Assert.That(arrived.Count, Is.EqualTo(openingRelease ? 1 : 0));
            queue.Advance(4f, arrived.Add, minimumReady);
            Assert.That(arrived, Is.EqualTo(new UnitRequest[] { flagship, escort }));
            Assert.That(queue.Builds, Is.Empty);
        }

        // A released wave over the spawn budget lands over the next ticks, in order, without waiting for a group again.
        [Test]
        public void Advance_ReleasedWaveOverSpawnBudget_LandsRestOnNextTicksInOrder()
        {
            var queue = new EnemyBuildQueue();
            var data = new FactionData();
            var first = new ShipUnitRequest(data, ShipType.Tector);
            var second = new ShipUnitRequest(data, ShipType.Venator);
            var third = new SquadronUnitRequest(data, SquadronType.V19Torrent);
            var arrived = new List<UnitRequest>();
            queue.Add(first, 1f);
            queue.Add(second, 1f);
            queue.Add(third, 1f);

            queue.Advance(1f, arrived.Add, minimumReadyCombatUnits: 3, maxCombatSpawns: 2);
            Assert.That(arrived, Is.EqualTo(new UnitRequest[] { first, second }));
            Assert.That(queue.HasReleasedBuilds, Is.True);
            Assert.That(queue.Builds.Count, Is.EqualTo(1));

            queue.Advance(0.1f, arrived.Add, minimumReadyCombatUnits: 3, maxCombatSpawns: 2);
            Assert.That(arrived, Is.EqualTo(new UnitRequest[] { first, second, third }));
            Assert.That(queue.HasReleasedBuilds, Is.False);
            Assert.That(queue.Builds, Is.Empty);
        }

        [Test]
        public void Reserve_AtPopulationLimitCanReleaseLoneReadyShipBeforeSlowBatchFinishes()
        {
            EnemyBuildQueue queue = new EnemyBuildQueue();
            FactionData data = new FactionData();
            var flagship = new ShipUnitRequest(data, ShipType.Tector);
            var escort = new ShipUnitRequest(data, ShipType.Venator);
            List<UnitRequest> arrived = new List<UnitRequest>();
            queue.Add(flagship, 2f);
            queue.Add(escort, 30f);

            queue.Advance(7f, arrived.Add, minimumReadyCombatUnits: 2, deploymentWaitLimit: 6f);
            Assert.That(arrived, Is.Empty);
            queue.Advance(1f, arrived.Add, minimumReadyCombatUnits: 2, deploymentWaitLimit: 6f);
            Assert.That(arrived, Is.EqualTo(new UnitRequest[] { flagship }));
            Assert.That(queue.Builds[0].TimeLeft, Is.EqualTo(22f));
        }

        // W18: builds of one type run one at a time; the second is waiting, a held finished ship is not.
        [Test]
        public void CountUnfinished_CountsBuildsInProductionAndWaitingButNotFinishedOnes()
        {
            var queue = new EnemyBuildQueue();
            var data = new FactionData();
            var first = new ShipUnitRequest(data, ShipType.Tector);
            var second = new ShipUnitRequest(data, ShipType.Tector);
            queue.Add(first, 5f);
            queue.Add(second, 5f);

            Assert.That(queue.CountUnfinished(first.Id), Is.EqualTo(2));
            queue.Advance(5f, _ => { }, minimumReadyCombatUnits: int.MaxValue);
            Assert.That(queue.CountUnfinished(first.Id), Is.EqualTo(1), "The finished ship is held, not waiting.");
            Assert.That(queue.Builds, Has.Count.EqualTo(2));
        }

        [Test]
        public void Reserve_WaitsWithoutTaskAndReleasesAllReadyUnitsForDefense()
        {
            var queue = new EnemyBuildQueue();
            var data = new FactionData();
            UnitRequest[] reserve =
            {
                new ShipUnitRequest(data, ShipType.Tector),
                new SquadronUnitRequest(data, SquadronType.V19Torrent),
                new ShipUnitRequest(data, ShipType.Venator),
                new SquadronUnitRequest(data, SquadronType.YWing)
            };
            foreach (UnitRequest request in reserve)
            {
                queue.Add(request, 5f);
            }

            var arrived = new List<UnitRequest>();
            queue.Advance(60f, arrived.Add, minimumReadyCombatUnits: int.MaxValue);
            Assert.That(arrived, Is.Empty);
            Assert.That(queue.GetRemainingTime(reserve[0].Id), Is.Zero);
            Assert.That(queue.GetRemainingTime(reserve[1].Id), Is.Zero);
            Assert.That(queue.Builds, Has.Count.EqualTo(reserve.Length));

            queue.Advance(0f, arrived.Add, minimumReadyCombatUnits: 2);
            Assert.That(arrived, Is.EqualTo(reserve));
            Assert.That(queue.Builds, Is.Empty);
        }

        [Test]
        public void Reserve_DefenseRetryWaitsForAnotherReadyUnit()
        {
            var queue = new EnemyBuildQueue();
            var data = new FactionData();
            var blocked = new ShipUnitRequest(data, ShipType.Venator);
            var escort = new ShipUnitRequest(data, ShipType.Recusant);
            var arrived = new List<UnitRequest>();
            queue.RetryShipDeployment(blocked, 1f);
            queue.Add(escort, 5f);
            queue.Advance(1f, arrived.Add, minimumReadyCombatUnits: 2, batchDeploymentRetries: true);
            Assert.That(arrived, Is.Empty);

            queue.Advance(4f, arrived.Add, minimumReadyCombatUnits: 2, batchDeploymentRetries: true);
            Assert.That(arrived, Is.EqualTo(new UnitRequest[] { blocked, escort }));
        }

        // Round 5, E1f: ships finished together land smallest hull first; other requests keep their place.
        [Test]
        public void Advance_ShipDeployOrder_DeploysSmallestHullFirst()
        {
            var queue = new EnemyBuildQueue();
            var capital = new ShipUnitRequest(new FactionData(), ShipType.Venator);
            var corvette = new ShipUnitRequest(new FactionData(), ShipType.CorellianCorvette);
            var frigate = new ShipUnitRequest(new FactionData(), ShipType.Recusant);
            var hull = new Dictionary<ShipType, float>
            {
                [ShipType.Venator] = 600f, [ShipType.CorellianCorvette] = 80f, [ShipType.Recusant] = 250f
            };
            queue.Add(capital, 1f);
            queue.Add(corvette, 1f);
            queue.Add(frigate, 1f);
            var arrived = new List<UnitRequest>();

            queue.Advance(1f, arrived.Add, shipDeployOrder: (left, right) =>
                hull[((ShipUnitRequest)left).Key].CompareTo(hull[((ShipUnitRequest)right).Key]));

            Assert.That(arrived, Is.EqualTo(new UnitRequest[] { corvette, frigate, capital }));
        }

        [Test]
        public void Advance_ReleasesReadyShipWhenProductionPipelinesAreOccupied()
        {
            EnemyBuildQueue queue = new EnemyBuildQueue();
            var ship = new ShipUnitRequest(new FactionData(), ShipType.Venator);
            List<UnitRequest> arrived = new List<UnitRequest>();
            queue.Add(ship, 1f);
            queue.Advance(1f, arrived.Add, minimumReadyCombatUnits: 2);
            for (int i = 0; i < PurchaseLimits.MAX_ACTIVE_PIPELINES; i++)
            {
                queue.ReserveExternalPipeline(i.ToString());
            }

            queue.Advance(1f, arrived.Add);
            Assert.That(arrived, Is.EqualTo(new UnitRequest[] { ship }));
            Assert.That(queue.Builds, Is.Empty);
        }

        [Test]
        public void RetryDeployment_DoesNotOccupyAnotherShipBuildOfTheSameType()
        {
            EnemyBuildQueue queue = new EnemyBuildQueue();
            FactionData data = new FactionData();
            var queued = new ShipUnitRequest(data, ShipType.Venator);
            var blocked = new ShipUnitRequest(data, ShipType.Venator);
            List<UnitRequest> arrived = new List<UnitRequest>();
            queue.Add(queued, 15f);
            queue.RetryShipDeployment(blocked, 1f);

            queue.Advance(1f, arrived.Add);

            Assert.That(arrived, Is.EqualTo(new[] { blocked }));
            Assert.That(queue.Builds.Count, Is.EqualTo(1));
            Assert.That(queue.Builds[0].TimeLeft, Is.EqualTo(14f));
        }

        [Test]
        public void RetryDeployment_AccumulatesBlockedSecondsUntilCleared()
        {
            EnemyBuildQueue queue = new EnemyBuildQueue();
            var ship = new ShipUnitRequest(new FactionData(), ShipType.Venator);

            queue.RetryShipDeployment(ship, 1f);
            queue.RetryShipDeployment(ship, 1f);
            Assert.That(queue.GetDeploymentBlockedSeconds(ship), Is.EqualTo(2f));

            queue.ClearDeploymentBlock(ship);
            Assert.That(queue.GetDeploymentBlockedSeconds(ship), Is.Zero);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void HomeDefense_DeploysCompletedWaveTogetherOrRetriesWithoutUsingDefaultZone(bool defenseAvailable)
        {
            var data = ScriptableObject.CreateInstance<ReinforcementData>();
            var shipObject = new GameObject("Withdrawal reinforcement");
            try
            {
                SetBackingField(data, nameof(ReinforcementData.MaxUnitCapacity), 10);
                var faction = new FactionData();
                SetBackingField(faction, nameof(FactionData.MaxCount), 1);
                SetBackingField(faction, nameof(FactionData.BuildTime), 2);
                SetBackingField(faction, nameof(FactionData.UnitCapacity), 1);
                Vector3 fallback = new Vector3(40f, 0f, -900f);
                var ai = new RallyAiState { Rally = fallback };
                var wallet = new TrackingWallet();
                var limits = new EnemyUnitLimitModel();
                var spawnPoints = new RallyShipSpawnPoints { IsAvailable = defenseAvailable };
                var factory = new TrackingShipFactory();
                var controller = CreateProduction(aiState: ai, model: new EnemyFactionModel(null, null),
                    shipFactory: factory, miningFacilityFactory: null, defendPlatformFactory: null,
                    research: null,
                    economyProvider: new TrackingEconomyProvider(), wallet: wallet, shipSpawnPoints: spawnPoints,
                    unitLimitModel: limits, reinforcementData: data,
                    enemyStructurePlacementService: new UnavailableStructurePlacement(),
                    productionAccess: new OperationalProductionAccess(), squadronLauncher: null,
                    squadronCommander: null, owner: TestPlayers.CreateDuel().Get(TestPlayers.Enemy),
                    playerRegistry: new PlayerRegistry(), stationFactory: null, profiles: FrigateCatalog(),
                    secondStation: new SecondStationLevelModel(), forwardAnchors: NoForwardSpawnAnchors.Instance, economyModel: null);
                var request = new ShipUnitRequest(faction, ShipType.Venator);
                var escort = new ShipUnitRequest(faction, ShipType.Recusant);
                controller.Purchase(request);
                controller.Advance(1f);
                controller.Purchase(escort);
                controller.Advance(1f);
                Assert.That(controller.PendingBuilds[0].TimeLeft, Is.Zero);
                Assert.That(factory.Created, Is.Empty);
                Assert.That(spawnPoints.Calls, Is.Empty);

                controller.Advance(1f);

                Assert.That(spawnPoints.Calls, Is.EqualTo(new[] { "defense", "defense" }));
                Assert.That(spawnPoints.Anchor, Is.EqualTo(fallback));
                Assert.That(spawnPoints.Owner, Is.EqualTo(TestPlayers.Enemy));
                Assert.That(wallet.SpendCount, Is.EqualTo(2));
                Assert.That(wallet.RefundCount, Is.Zero);
                Assert.That(limits.CurrentUnitCapacity, Is.EqualTo(2));
                if (!defenseAvailable)
                {
                    Assert.That(factory.Created, Is.Empty);
                    Assert.That(controller.PendingBuilds.Count, Is.EqualTo(2));
                    Assert.That(controller.PendingBuilds[0].Request, Is.SameAs(request));
                    Assert.That(controller.PendingBuilds[0].TimeLeft, Is.Zero);
                    Assert.That(controller.PendingBuilds[1].Request, Is.SameAs(escort));
                    Assert.That(controller.PendingBuilds[1].TimeLeft, Is.Zero);

                    spawnPoints.IsAvailable = true;
                    controller.Advance(0.5f);
                    Assert.That(spawnPoints.Calls.Count, Is.EqualTo(2));
                    controller.Advance(0.5f);
                    Assert.That(spawnPoints.Calls, Is.EqualTo(new[] { "defense", "defense", "defense", "defense" }));
                }

                Assert.That(factory.Created, Is.EqualTo(new[] { ShipType.Venator, ShipType.Recusant }));
                Assert.That(factory.Positions, Is.EqualTo(new[] { fallback + Vector3.right, fallback + Vector3.right }));
                Assert.That(controller.PendingBuilds, Is.Empty);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(shipObject);
                UnityEngine.Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void SurroundedStation_CompletedShipDeploysWithinHoldCap()
        {
            var data = ScriptableObject.CreateInstance<ReinforcementData>();
            var shipObject = new GameObject("Emergency ship");
            try
            {
                SetBackingField(data, nameof(ReinforcementData.MaxUnitCapacity), 10);
                var faction = new FactionData();
                SetBackingField(faction, nameof(FactionData.MaxCount), 2);
                SetBackingField(faction, nameof(FactionData.BuildTime), 1);
                SetBackingField(faction, nameof(FactionData.UnitCapacity), 1);
                Vector3 rally = new Vector3(100f, 0f, -500f);
                var ai = new RallyAiState { Rally = rally };
                var spawnPoints = new RallyShipSpawnPoints { IsAvailable = false };
                var factory = new TrackingShipFactory();
                var model = new EnemyFactionModel(null, null);
                var controller = CreateProduction(aiState: ai, model: model,
                    shipFactory: factory, miningFacilityFactory: null, defendPlatformFactory: null,
                    research: null, economyProvider: new TrackingEconomyProvider(), wallet: new TrackingWallet(),
                    shipSpawnPoints: spawnPoints, unitLimitModel: new EnemyUnitLimitModel(),
                    reinforcementData: data, enemyStructurePlacementService: new UnavailableStructurePlacement(),
                    productionAccess: new OperationalProductionAccess(), squadronLauncher: null,
                    squadronCommander: null, owner: TestPlayers.CreateDuel().Get(TestPlayers.Enemy),
                    playerRegistry: new PlayerRegistry(), stationFactory: null, profiles: FrigateCatalog(),
                    secondStation: new SecondStationLevelModel(), forwardAnchors: NoForwardSpawnAnchors.Instance, economyModel: null);

                controller.Purchase(new ShipUnitRequest(faction, ShipType.Venator));
                controller.Purchase(new ShipUnitRequest(faction, ShipType.Recusant));
                controller.Advance(1f);
                Assert.That(factory.Created, Is.Empty);
                Assert.That(model.HeldShips, Is.EqualTo(2));

                for (int second = 0; second < 15; second++)
                {
                    controller.Advance(1f);
                }

                Assert.That(factory.Created, Is.EquivalentTo(new[] { ShipType.Venator, ShipType.Recusant }));
                Assert.That(controller.PendingBuilds, Is.Empty);
                Assert.That(model.HeldShips, Is.Zero);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(shipObject);
                UnityEngine.Object.DestroyImmediate(data);
            }
        }

        // A defense wave is judged once as a whole, but lands at most the spawn budget per tick.
        [Test]
        public void DefenseWave_OverSpawnBudget_LandsRestNextTickAtDefensePoints()
        {
            var data = ScriptableObject.CreateInstance<ReinforcementData>();
            try
            {
                const int BUDGET = EnemyDeploymentRules.MAX_COMBAT_SPAWNS_PER_TICK;
                ShipType[] types = { ShipType.Venator, ShipType.Recusant, ShipType.Tector };
                Assert.That(types.Length, Is.GreaterThan(BUDGET).And.LessThanOrEqualTo(BUDGET * 2));
                SetBackingField(data, nameof(ReinforcementData.MaxUnitCapacity), 10);
                var faction = new FactionData();
                SetBackingField(faction, nameof(FactionData.MaxCount), 1);
                SetBackingField(faction, nameof(FactionData.BuildTime), 1);
                SetBackingField(faction, nameof(FactionData.UnitCapacity), 1);
                Vector3 rally = new Vector3(40f, 0f, -900f);
                var spawnPoints = new RallyShipSpawnPoints { IsAvailable = true };
                var factory = new TrackingShipFactory();
                var wallet = new TrackingWallet();
                var controller = CreateProduction(aiState: new RallyAiState { Rally = rally },
                    model: new EnemyFactionModel(null, null),
                    shipFactory: factory, miningFacilityFactory: null, defendPlatformFactory: null,
                    research: null, economyProvider: new TrackingEconomyProvider(), wallet: wallet,
                    shipSpawnPoints: spawnPoints, unitLimitModel: new EnemyUnitLimitModel(),
                    reinforcementData: data, enemyStructurePlacementService: new UnavailableStructurePlacement(),
                    productionAccess: new OperationalProductionAccess(), squadronLauncher: null,
                    squadronCommander: null, owner: TestPlayers.CreateDuel().Get(TestPlayers.Enemy),
                    playerRegistry: new PlayerRegistry(), stationFactory: null, profiles: FrigateCatalog(),
                    secondStation: new SecondStationLevelModel(), forwardAnchors: NoForwardSpawnAnchors.Instance, economyModel: null);
                foreach (ShipType type in types)
                {
                    controller.Purchase(new ShipUnitRequest(faction, type));
                }

                controller.Advance(1f);
                Assert.That(factory.Created, Has.Count.EqualTo(BUDGET));
                Assert.That(controller.PendingBuilds, Has.Count.EqualTo(types.Length - BUDGET));

                controller.Advance(0.1f);
                Assert.That(factory.Created, Is.EquivalentTo(types));
                Assert.That(factory.Positions, Is.All.EqualTo(rally + Vector3.right));
                Assert.That(spawnPoints.Calls, Is.All.EqualTo("defense"));
                Assert.That(controller.PendingBuilds, Is.Empty);
                Assert.That(wallet.RefundCount, Is.Zero);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void DefenseWave_OneBlockedShip_DeploysOpenShipAfterHoldLimit()
        {
            var data = ScriptableObject.CreateInstance<ReinforcementData>();
            var shipObject = new GameObject("Partial wave ship");
            try
            {
                SetBackingField(data, nameof(ReinforcementData.MaxUnitCapacity), 10);
                var faction = new FactionData();
                SetBackingField(faction, nameof(FactionData.MaxCount), 2);
                SetBackingField(faction, nameof(FactionData.BuildTime), 1);
                SetBackingField(faction, nameof(FactionData.UnitCapacity), 1);
                var ai = new RallyAiState { Rally = new Vector3(40f, 0f, -900f) };
                var spawnPoints = new BlockedShipSpawnPoints { IsBlocked = true };
                var factory = new TrackingShipFactory();
                var controller = CreateProduction(aiState: ai, model: new EnemyFactionModel(null, null),
                    shipFactory: factory, miningFacilityFactory: null, defendPlatformFactory: null,
                    research: null, economyProvider: new TrackingEconomyProvider(), wallet: new TrackingWallet(),
                    shipSpawnPoints: spawnPoints, unitLimitModel: new EnemyUnitLimitModel(),
                    reinforcementData: data, enemyStructurePlacementService: new UnavailableStructurePlacement(),
                    productionAccess: new OperationalProductionAccess(), squadronLauncher: null,
                    squadronCommander: null, owner: TestPlayers.CreateDuel().Get(TestPlayers.Enemy),
                    playerRegistry: new PlayerRegistry(), stationFactory: null, profiles: FrigateCatalog(),
                    secondStation: new SecondStationLevelModel(), forwardAnchors: NoForwardSpawnAnchors.Instance, economyModel: null);

                controller.Purchase(new ShipUnitRequest(faction, ShipType.Venator));
                controller.Purchase(new ShipUnitRequest(faction, ShipType.Recusant));
                controller.Advance(1f);
                Assert.That(factory.Created, Is.Empty);

                for (int second = 0; second < 8; second++)
                {
                    controller.Advance(1f);
                }

                Assert.That(factory.Created, Does.Contain(ShipType.Recusant));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(shipObject);
                UnityEngine.Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void LateDispose_CancelsPendingBuildAndIsIdempotent()
        {
            EnemyFactionModel model =
                new EnemyFactionModel(null, null);
            ReinforcementData reinforcementData =
                ScriptableObject.CreateInstance<ReinforcementData>();

            try
            {
                FactionData factionData = new FactionData();
                SetBackingField(factionData, nameof(FactionData.MaxCount), 1);
                SetBackingField(factionData, nameof(FactionData.BuildTime), 10);
                SetBackingField(factionData, nameof(FactionData.UnitCapacity), 1);
                SetBackingField(
                    reinforcementData,
                    nameof(ReinforcementData.MaxUnitCapacity),
                    10);

                EnemyUnitLimitModel unitLimitModel = new EnemyUnitLimitModel();
                TrackingEconomyProvider economyProvider =
                    new TrackingEconomyProvider();
                EnemyProductionService controller = CreateProduction(aiState: new IdleAiState(),
                    model: model,
                    shipFactory: null,
                    miningFacilityFactory: null,
                    defendPlatformFactory: null,
                    research: null,
                    economyProvider: economyProvider,
                    wallet: new TrackingWallet(),
                    shipSpawnPoints: null,
                    unitLimitModel: unitLimitModel,
                    reinforcementData: reinforcementData,
                    enemyStructurePlacementService: new UnavailableStructurePlacement(),
                    productionAccess: new OperationalProductionAccess(),
                    squadronLauncher: null,
                    squadronCommander: null,
                    owner: TestPlayers.CreateDuel().Get(TestPlayers.Enemy),
                    playerRegistry: new PlayerRegistry(), stationFactory: null, profiles: FrigateCatalog(),
                    secondStation: new SecondStationLevelModel(), forwardAnchors: NoForwardSpawnAnchors.Instance, economyModel: null);

                controller.Initialize();
                controller.Purchase(
                    new ShipUnitRequest(factionData, ShipType.Venator));

                Assert.That(controller.PendingBuilds.Count, Is.EqualTo(1));
                Assert.That(controller.PendingBuilds[0].TimeLeft, Is.EqualTo(10f));
                Assert.That(unitLimitModel.CurrentUnitCapacity, Is.EqualTo(1));
                Assert.That(unitLimitModel.ShipOrdersCount, Is.EqualTo(1));

                controller.LateDispose();
                controller.LateDispose();

                Assert.That(controller.PendingBuilds, Is.Empty);
                Assert.That(unitLimitModel.CurrentUnitCapacity, Is.Zero);
                Assert.That(unitLimitModel.ShipOrdersCount, Is.Zero);
                Assert.That(economyProvider.RemoveCount, Is.EqualTo(1));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
            }
        }

        // W69/D6: a new type waits for a free pipeline; the same type joins its pipeline. A ship type has no
        // purchase limit beyond the human queue limit, whatever its MaxCount.
        [Test]
        public void Purchase_FullPipelinesRejectANewTypeBeforeSpending_TheSameTypeStillQueues()
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            try
            {
                SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), 100);
                FactionData data = new FactionData();
                SetBackingField(data, nameof(FactionData.MaxCount), 2);
                SetBackingField(data, nameof(FactionData.BuildTime), 10);
                SetBackingField(data, nameof(FactionData.UnitCapacity), 1);
                TrackingWallet wallet = new TrackingWallet();
                EnemyUnitLimitModel limits = new EnemyUnitLimitModel();
                EnemyProductionService controller = CreateProduction(aiState: new IdleAiState(),
                    model: new EnemyFactionModel(null, null),
                    shipFactory: null,
                    miningFacilityFactory: null,
                    defendPlatformFactory: null,
                    research: null,
                    economyProvider: new TrackingEconomyProvider(),
                    wallet: wallet,
                    shipSpawnPoints: null,
                    unitLimitModel: limits,
                    reinforcementData: reinforcementData,
                    enemyStructurePlacementService: new UnavailableStructurePlacement(),
                    productionAccess: new OperationalProductionAccess(),
                    squadronLauncher: null,
                    squadronCommander: null,
                    owner: TestPlayers.CreateDuel().Get(TestPlayers.Enemy),
                    playerRegistry: new PlayerRegistry(), stationFactory: null, profiles: FrigateCatalog(),
                    secondStation: new SecondStationLevelModel(), forwardAnchors: NoForwardSpawnAnchors.Instance, economyModel: null);
                ShipType[] types = (ShipType[])Enum.GetValues(typeof(ShipType));
                for (int i = 0; i < PurchaseLimits.MAX_ACTIVE_PIPELINES; i++)
                {
                    controller.Purchase(new ShipUnitRequest(data, types[i]));
                }

                controller.Purchase(new ShipUnitRequest(data, types[PurchaseLimits.MAX_ACTIVE_PIPELINES]));
                Assert.That(wallet.SpendCount, Is.EqualTo(7));
                Assert.That(limits.CurrentUnitCapacity, Is.EqualTo(7));
                Assert.That(limits.ShipOrdersCount, Is.EqualTo(7));

                int sameType = data.MaxCount;
                Assert.That(PurchaseLimits.GetQueueLimit(new ShipUnitRequest(data, types[0])),
                    Is.GreaterThan(sameType), "MaxCount no longer limits a ship type.");
                for (int i = 0; i < sameType; i++)
                {
                    controller.Purchase(new ShipUnitRequest(data, types[0]));
                }

                int bought = PurchaseLimits.MAX_ACTIVE_PIPELINES + sameType;
                Assert.That(wallet.SpendCount, Is.EqualTo(bought));
                Assert.That(limits.CurrentUnitCapacity, Is.EqualTo(bought * data.UnitCapacity));
                Assert.That(limits.ShipOrdersCount, Is.EqualTo(bought));
                Assert.That(controller.PendingBuilds.Count, Is.EqualTo(bought));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
            }
        }

        [Test]
        public void ScheduledBuildFailure_RefundsOnceAndDoesNotBlockLaterBuilds()
        {
            EnemyFactionModel model =
                new EnemyFactionModel(null, null);
            ReinforcementData reinforcementData =
                ScriptableObject.CreateInstance<ReinforcementData>();

            try
            {
                FactionData factionData = new FactionData();
                SetBackingField(factionData, nameof(FactionData.MaxCount), 1);
                SetBackingField(factionData, nameof(FactionData.BuildTime), 10);
                SetBackingField(factionData, nameof(FactionData.UnitCapacity), 1);
                SetBackingField(
                    reinforcementData,
                    nameof(ReinforcementData.MaxUnitCapacity),
                    10);

                EnemyUnitLimitModel unitLimitModel = new EnemyUnitLimitModel();
                TrackingWallet wallet = new TrackingWallet();
                EnemyProductionService controller = CreateProduction(aiState: new IdleAiState(),
                    model: model,
                    shipFactory: null,
                    miningFacilityFactory: null,
                    defendPlatformFactory: null,
                    research: null,
                    economyProvider: new TrackingEconomyProvider(),
                    wallet: wallet,
                    shipSpawnPoints: null,
                    unitLimitModel: unitLimitModel,
                    reinforcementData: reinforcementData,
                    enemyStructurePlacementService: new UnavailableStructurePlacement(),
                    productionAccess: new OperationalProductionAccess(),
                    squadronLauncher: null,
                    squadronCommander: null,
                    owner: TestPlayers.CreateDuel().Get(TestPlayers.Enemy),
                    playerRegistry: new PlayerRegistry(), stationFactory: null, profiles: FrigateCatalog(),
                    secondStation: new SecondStationLevelModel(), forwardAnchors: NoForwardSpawnAnchors.Instance, economyModel: null);
                ShipUnitRequest request =
                    new ShipUnitRequest(factionData, ShipType.Venator);
                Regex failure = new Regex(
                    @"^\[EnemyAI:Production\] Build failed for " +
                    @"ShipUnitRequest \(Venator\)\. Purchase refunded\.");

                controller.Purchase(request);
                LogAssert.Expect(LogType.Error, failure);
                controller.Advance(10f);

                Assert.That(wallet.RefundCount, Is.EqualTo(1));
                Assert.That(unitLimitModel.ShipOrdersCount, Is.Zero);
                Assert.That(wallet.LastRefunded, Is.SameAs(request));
                Assert.That(unitLimitModel.CurrentUnitCapacity, Is.Zero);
                Assert.That(controller.PendingBuilds, Is.Empty);

                controller.Purchase(request);
                Assert.That(controller.PendingBuilds.Count, Is.EqualTo(1), "A failed build must not block the next purchase.");
                LogAssert.Expect(LogType.Error, failure);
                controller.Advance(10f);

                Assert.That(wallet.RefundCount, Is.EqualTo(2));
                Assert.That(controller.PendingBuilds, Is.Empty);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
            }
        }

        // Round 5, E1a/E1d: no station pressure → forward beside own units first; none open → relay or station
        // search in the same tick; a defended station → rear mode, no forward search.
        [TestCase(true, false, "forward")]
        [TestCase(false, false, "near")]
        [TestCase(true, true, "rear")]
        public void ShipDeployment_ChoosesForwardOrFallbackOrRearMode(bool forwardOpen, bool defendHome,
            string expected)
        {
            var data = ScriptableObject.CreateInstance<ReinforcementData>();
            var shipObject = new GameObject("Forward deployment ship");
            try
            {
                SetBackingField(data, nameof(ReinforcementData.MaxUnitCapacity), 10);
                var faction = new FactionData();
                SetBackingField(faction, nameof(FactionData.MaxCount), 1);
                SetBackingField(faction, nameof(FactionData.BuildTime), 1);
                SetBackingField(faction, nameof(FactionData.UnitCapacity), 1);
                Vector3 task = new Vector3(0f, 0f, 1500f);
                Vector3 wing = new Vector3(200f, 0f, 1200f);
                var spawnPoints = new ForwardShipSpawnPoints { ForwardOpen = forwardOpen };
                var anchors = new FixedForwardAnchors(new ForwardSpawnAnchor(wing, "wing"));
                var factory = new TrackingShipFactory();
                var controller = CreateProduction(
                    aiState: new TaskAiState { Rally = task, DefendHome = defendHome },
                    model: new EnemyFactionModel(null, null),
                    shipFactory: factory, miningFacilityFactory: null, defendPlatformFactory: null, research: null,
                    economyProvider: new TrackingEconomyProvider(), wallet: new TrackingWallet(),
                    shipSpawnPoints: spawnPoints, unitLimitModel: new EnemyUnitLimitModel(), reinforcementData: data,
                    enemyStructurePlacementService: new UnavailableStructurePlacement(),
                    productionAccess: new OperationalProductionAccess(), squadronLauncher: null,
                    squadronCommander: null, owner: TestPlayers.CreateDuel().Get(TestPlayers.Enemy),
                    playerRegistry: new PlayerRegistry(), stationFactory: null, profiles: FrigateCatalog(),
                    secondStation: new SecondStationLevelModel(), forwardAnchors: anchors, economyModel: null);

                controller.Purchase(new ShipUnitRequest(faction, ShipType.Venator));
                controller.Advance(1f);

                if (expected == "rear")
                {
                    Assert.That(anchors.Calls, Is.Zero, "A defended station never looks for forward points.");
                    Assert.That(spawnPoints.Calls, Does.Not.Contain("forward"));
                    return;
                }
                Assert.That(factory.Created, Is.EqualTo(new[] { ShipType.Venator }), "The ship lands in this tick.");
                Assert.That(anchors.LastTask, Is.EqualTo(task), "Units nearest the ship's task come first.");
                Assert.That(spawnPoints.ForwardUnits, Is.EqualTo(new[] { wing }));
                Assert.That(spawnPoints.Calls[0], Is.EqualTo("forward"));
                if (expected == "forward")
                {
                    Assert.That(spawnPoints.Calls, Is.EqualTo(new[] { "forward" }));
                    Assert.That(factory.Positions[0], Is.EqualTo(ForwardShipSpawnPoints.FORWARD_POINT));
                }
                else
                {
                    Assert.That(spawnPoints.Calls, Is.EqualTo(new[] { "forward", "near" }));
                    Assert.That(factory.Positions[0], Is.EqualTo(ForwardShipSpawnPoints.NEAR_POINT));
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(shipObject);
                UnityEngine.Object.DestroyImmediate(data);
            }
        }

        // Battle 20261208_015149: every AI ship landed with its station's heading. A flank wave faces the enemy it
        // flanks from its own landing point, with the heading its hull was tested with.
        [Test]
        public void FlankLanding_FacesTheEnemyItFlanks()
        {
            var data = ScriptableObject.CreateInstance<ReinforcementData>();
            try
            {
                SetBackingField(data, nameof(ReinforcementData.MaxUnitCapacity), 10);
                var faction = new FactionData();
                SetBackingField(faction, nameof(FactionData.MaxCount), 2);
                SetBackingField(faction, nameof(FactionData.BuildTime), 1);
                SetBackingField(faction, nameof(FactionData.UnitCapacity), 1);
                Vector3 enemy = new Vector3(1500f, 0f, 1500f);
                var spawnPoints = new ForwardShipSpawnPoints { ForwardOpen = true, FlankOpen = true };
                var factory = new TrackingShipFactory();
                var controller = CreateProduction(
                    aiState: new FlankAiState { Rally = new Vector3(0f, 0f, 1500f) },
                    model: new EnemyFactionModel(null, null),
                    shipFactory: factory, miningFacilityFactory: null, defendPlatformFactory: null, research: null,
                    economyProvider: new TrackingEconomyProvider(), wallet: new TrackingWallet(),
                    shipSpawnPoints: spawnPoints, unitLimitModel: new EnemyUnitLimitModel(), reinforcementData: data,
                    enemyStructurePlacementService: new UnavailableStructurePlacement(),
                    productionAccess: new OperationalProductionAccess(), squadronLauncher: null,
                    squadronCommander: null, owner: TestPlayers.CreateDuel().Get(TestPlayers.Enemy),
                    playerRegistry: new PlayerRegistry(), stationFactory: null, profiles: FrigateCatalog(),
                    secondStation: new SecondStationLevelModel(), forwardAnchors: new FlankAnchors(enemy),
                    economyModel: null);

                controller.Purchase(new ShipUnitRequest(faction, ShipType.Venator));
                controller.Purchase(new ShipUnitRequest(faction, ShipType.Venator));
                controller.Advance(1f);

                Assert.That(spawnPoints.Calls, Does.Contain("flank"), "Two ready ships make a flank wave.");
                Assert.That(factory.Positions, Does.Contain(ForwardShipSpawnPoints.FLANK_POINT));
                for (int i = 0; i < factory.Positions.Count; i++)
                {
                    Vector3 toEnemy = enemy - factory.Positions[i];
                    toEnemy.y = 0f;
                    Assert.That(Quaternion.Angle(factory.Rotations[i], Quaternion.LookRotation(toEnemy)),
                        Is.LessThan(0.01f), $"Ship {i} at {factory.Positions[i]} faces the enemy it flanks.");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(data);
            }
        }

        // User 2026-11-26: the AI buys past the fleet cap into a reserve; reserve ships land only into live capacity, and
        // freed capacity goes first to the oldest waiting ship (an Executor), so smaller ships cannot take every slot.
        // A losing fight fields the whole cap (G4), so the cap itself is the limit here.
        [Test]
        public void ReserveShips_LandIntoLiveCapacity_OldestWaitingShipFirst()
        {
            var data = ScriptableObject.CreateInstance<ReinforcementData>();
            var shipObject = new GameObject("Reserve test ship");
            try
            {
                const int MAX_UNIT_CAPACITY = 10;
                SetBackingField(data, nameof(ReinforcementData.MaxUnitCapacity), MAX_UNIT_CAPACITY);
                FactionData bigData = CreateShipData(unitCapacity: 6);
                FactionData smallData = CreateShipData(unitCapacity: 2);
                var limits = new EnemyUnitLimitModel();
                var spawnPoints = new BlockedShipSpawnPoints { IsBlocked = false };
                var factory = new TrackingShipFactory();
                var controller = CreateProduction(aiState: new IdleAiState(fightingUnequal: true), model: new EnemyFactionModel(null, null),
                    shipFactory: factory, miningFacilityFactory: null, defendPlatformFactory: null, research: null,
                    economyProvider: new TrackingEconomyProvider(), wallet: new TrackingWallet(), shipSpawnPoints: spawnPoints,
                    unitLimitModel: limits, reinforcementData: data,
                    enemyStructurePlacementService: new UnavailableStructurePlacement(),
                    productionAccess: new OperationalProductionAccess(), squadronLauncher: null,
                    squadronCommander: null, owner: TestPlayers.CreateDuel().Get(TestPlayers.Enemy),
                    playerRegistry: new PlayerRegistry(), stationFactory: null, profiles: FrigateCatalog(),
                    secondStation: new SecondStationLevelModel(), forwardAnchors: NoForwardSpawnAnchors.Instance, economyModel: null);
                var lost = new ShipUnitRequest(bigData, ShipType.Recusant);
                controller.Purchase(lost);
                controller.Purchase(new ShipUnitRequest(smallData, ShipType.Munificent));
                controller.Advance(1f);
                Assert.That(limits.DeployedUnitCapacity, Is.EqualTo(bigData.UnitCapacity + smallData.UnitCapacity));

                var waiting = new ShipUnitRequest(bigData, ShipType.Venator);
                var later = new ShipUnitRequest(smallData, ShipType.Arquitens);
                controller.Purchase(waiting);
                controller.Purchase(later);
                controller.Advance(1f);

                Assert.That(limits.CurrentUnitCapacity, Is.GreaterThan(MAX_UNIT_CAPACITY), "Bought past the fleet cap.");
                Assert.That(limits.DeployedUnitCapacity, Is.LessThanOrEqualTo(MAX_UNIT_CAPACITY));
                Assert.That(factory.Created, Is.EqualTo(new[] { ShipType.Recusant, ShipType.Munificent }),
                    "The small ship fits alone but waits: the freed slots are kept for the older big ship.");
                Assert.That(controller.PendingBuilds.Select(build => build.Request), Is.EquivalentTo(new[] { waiting, later }));

                limits.Release(lost);
                controller.Advance(1f);

                Assert.That(factory.Created, Is.EqualTo(new[]
                    { ShipType.Recusant, ShipType.Munificent, ShipType.Venator, ShipType.Arquitens }));
                Assert.That(controller.PendingBuilds, Is.Empty);
                Assert.That(limits.DeployedUnitCapacity, Is.LessThanOrEqualTo(MAX_UNIT_CAPACITY));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(shipObject);
                UnityEngine.Object.DestroyImmediate(data);
            }
        }

        // G4 (D4, 2026-11-30): normal play fields only the field share of the cap; the rest waits as paid reserve. A
        // flagship lands into the room above the share, and a losing fight fields the whole cap.
        [TestCase(false, false, false)]
        [TestCase(false, true, true)]
        [TestCase(true, false, true)]
        public void ReserveShips_FieldTheShareOfTheCapUntilAFightIsUnequal(bool fightingUnequal, bool flagship,
            bool expectLanded)
        {
            var data = ScriptableObject.CreateInstance<ReinforcementData>();
            var shipObject = new GameObject("Field share test ship");
            try
            {
                const int MAX_UNIT_CAPACITY = 100;
                SetBackingField(data, nameof(ReinforcementData.MaxUnitCapacity), MAX_UNIT_CAPACITY);
                int share = EnemyFieldCapacityRule.GetFieldCapacity(MAX_UNIT_CAPACITY, 1, false);
                Assume.That(share, Is.LessThan(MAX_UNIT_CAPACITY - EnemyFieldCapacityRule.FLAGSHIP_CAPACITY));
                FactionData fillData = CreateShipData(unitCapacity: share);
                FactionData lastData = CreateShipData(unitCapacity: flagship ? EnemyFieldCapacityRule.FLAGSHIP_CAPACITY : 1);
                var limits = new EnemyUnitLimitModel();
                var factory = new TrackingShipFactory();
                var controller = CreateProduction(aiState: new IdleAiState(fightingUnequal),
                    model: new EnemyFactionModel(null, null),
                    shipFactory: factory, miningFacilityFactory: null, defendPlatformFactory: null, research: null,
                    economyProvider: new TrackingEconomyProvider(), wallet: new TrackingWallet(),
                    shipSpawnPoints: new BlockedShipSpawnPoints { IsBlocked = false },
                    unitLimitModel: limits, reinforcementData: data,
                    enemyStructurePlacementService: new UnavailableStructurePlacement(),
                    productionAccess: new OperationalProductionAccess(), squadronLauncher: null,
                    squadronCommander: null, owner: TestPlayers.CreateDuel().Get(TestPlayers.Enemy),
                    playerRegistry: new PlayerRegistry(), stationFactory: null, profiles: FrigateCatalog(),
                    secondStation: new SecondStationLevelModel(), forwardAnchors: NoForwardSpawnAnchors.Instance, economyModel: null);
                controller.Purchase(new ShipUnitRequest(fillData, ShipType.Recusant));
                controller.Advance(1f);
                Assert.That(limits.DeployedUnitCapacity, Is.EqualTo(share));

                controller.Purchase(new ShipUnitRequest(lastData, ShipType.Munificent));
                controller.Advance(1f);

                Assert.That(factory.Created.Contains(ShipType.Munificent), Is.EqualTo(expectLanded));
                Assert.That(limits.DeployedUnitCapacity, Is.LessThanOrEqualTo(MAX_UNIT_CAPACITY));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(shipObject);
                UnityEngine.Object.DestroyImmediate(data);
            }
        }

        // User 2026-12-08 (battle 20261208_103424): after the opening the strongest held ship lands first.
        [Test]
        public void ReserveShips_AfterTheOpening_StrongestHeldShipLandsFirst()
        {
            var data = ScriptableObject.CreateInstance<ReinforcementData>();
            try
            {
                SetBackingField(data, nameof(ReinforcementData.MaxUnitCapacity), 10);
                var limits = new EnemyUnitLimitModel();
                var factory = new TrackingShipFactory();
                EnemyProductionService controller = CreateLandingProduction(new LandingAiState(), data, limits, factory);
                controller.Purchase(new ShipUnitRequest(CreatePricedShipData(4, 10), ShipType.Recusant));
                controller.Advance(1f);

                var cheap = new ShipUnitRequest(CreatePricedShipData(4, 100), ShipType.Munificent);
                var dear = new ShipUnitRequest(CreatePricedShipData(6, 1000), ShipType.Venator);
                controller.Purchase(cheap);
                controller.Purchase(dear);
                controller.Advance(1f);

                Assert.That(factory.Created, Is.EqualTo(new[] { ShipType.Recusant, ShipType.Venator }),
                    "The dearer ship takes the free capacity although the cheaper one was bought first.");
                Assert.That(controller.PendingBuilds.Select(build => build.Request), Is.EquivalentTo(new[] { cheap }));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(data);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ReserveShips_SmallerShipsWaitForTheStrongestDuringTheHold_AndLandAfterIt(bool fleetEmergency)
        {
            var data = ScriptableObject.CreateInstance<ReinforcementData>();
            new BattleClock(null);
            try
            {
                SetBackingField(data, nameof(ReinforcementData.MaxUnitCapacity), 10);
                var limits = new EnemyUnitLimitModel();
                var factory = new TrackingShipFactory();
                EnemyProductionService controller = CreateLandingProduction(
                    new LandingAiState { FleetEmergency = fleetEmergency }, data, limits, factory);
                controller.Purchase(new ShipUnitRequest(CreatePricedShipData(8, 10), ShipType.Recusant));
                controller.Advance(1f);

                var dear = new ShipUnitRequest(CreatePricedShipData(6, 1000), ShipType.Venator);
                var small = new ShipUnitRequest(CreatePricedShipData(2, 100), ShipType.Munificent);
                controller.Purchase(dear);
                controller.Purchase(small);
                controller.Advance(1f);

                Assert.That(factory.Created.Contains(ShipType.Munificent), Is.EqualTo(fleetEmergency),
                    "The small ship fits but waits while the hold keeps the room for the stronger ship; a fleet emergency lands it.");
                if (fleetEmergency)
                {
                    return;
                }

                new BattleClock(null).Restore(EnemyDeploymentRules.STRONGEST_SHIP_HOLD_SECONDS);
                controller.Advance(1f);

                Assert.That(factory.Created, Is.EqualTo(new[] { ShipType.Recusant, ShipType.Munificent }),
                    "After the hold the next ship that fits lands.");
                Assert.That(controller.PendingBuilds.Select(build => build.Request), Is.EquivalentTo(new[] { dear }));
                Assert.That(limits.DeployedUnitCapacity, Is.LessThanOrEqualTo(10));
            }
            finally
            {
                new BattleClock(null);
                UnityEngine.Object.DestroyImmediate(data);
            }
        }

        // Run G (user 2026-12-09; battle 20261209_223547: an Executor bought at minute 16.1 never landed): while the
        // strongest held ship is a flagship, a fleet emergency does not skip its hold and the hold does not expire. One
        // capacity below the flagship size keeps the 180 s expiry and the emergency skip.
        [TestCase(true, false)]
        [TestCase(true, true)]
        [TestCase(false, false)]
        [TestCase(false, true)]
        public void ReserveShips_FlagshipHold_SurvivesEmergencyAndTime(bool flagship, bool fleetEmergency)
        {
            var data = ScriptableObject.CreateInstance<ReinforcementData>();
            new BattleClock(null);
            try
            {
                const int MAX_UNIT_CAPACITY = 100;
                const int FIELDED = 85;
                SetBackingField(data, nameof(ReinforcementData.MaxUnitCapacity), MAX_UNIT_CAPACITY);
                int waiterCapacity = flagship
                    ? EnemyFieldCapacityRule.FLAGSHIP_CAPACITY : EnemyFieldCapacityRule.FLAGSHIP_CAPACITY - 1;
                Assume.That(FIELDED + waiterCapacity, Is.GreaterThan(MAX_UNIT_CAPACITY), "The waiter does not fit.");
                var limits = new EnemyUnitLimitModel();
                var factory = new TrackingShipFactory();
                EnemyProductionService controller = CreateLandingProduction(
                    new LandingAiState { FleetEmergency = fleetEmergency }, data, limits, factory);
                controller.Purchase(new ShipUnitRequest(CreatePricedShipData(FIELDED, 10), ShipType.Recusant));
                controller.Advance(1f);

                var waiter = new ShipUnitRequest(CreatePricedShipData(waiterCapacity, 1000), ShipType.Venator);
                var small = new ShipUnitRequest(CreatePricedShipData(2, 100), ShipType.Munificent);
                controller.Purchase(waiter);
                controller.Purchase(small);
                controller.Advance(1f);

                Assert.That(factory.Created.Contains(ShipType.Munificent), Is.EqualTo(!flagship && fleetEmergency),
                    "A fleet emergency lands the small ship past a non-flagship hold only.");
                if (!flagship && fleetEmergency)
                {
                    return;
                }

                new BattleClock(null).Restore(EnemyDeploymentRules.STRONGEST_SHIP_HOLD_SECONDS);
                controller.Advance(1f);

                Assert.That(factory.Created.Contains(ShipType.Munificent), Is.EqualTo(!flagship),
                    "The hold expires for a non-flagship only.");
                Assert.That(factory.Created.Contains(ShipType.Venator), Is.False);
                Assert.That(limits.DeployedUnitCapacity, Is.LessThanOrEqualTo(MAX_UNIT_CAPACITY));
            }
            finally
            {
                new BattleClock(null);
                UnityEngine.Object.DestroyImmediate(data);
            }
        }

        // Run G: defending the home station (a critical station is always defended) lands the smaller ships past a
        // flagship's hold; the flagship still waits for room.
        [TestCase(false)]
        [TestCase(true)]
        public void ReserveShips_FlagshipHold_HomeDefenseLandsTheSmallerShips(bool stationCritical)
        {
            var data = ScriptableObject.CreateInstance<ReinforcementData>();
            new BattleClock(null);
            try
            {
                const int MAX_UNIT_CAPACITY = 100;
                SetBackingField(data, nameof(ReinforcementData.MaxUnitCapacity), MAX_UNIT_CAPACITY);
                var limits = new EnemyUnitLimitModel();
                var factory = new TrackingShipFactory();
                var state = new LandingAiState();
                EnemyProductionService controller = CreateLandingProduction(state, data, limits, factory);
                controller.Purchase(new ShipUnitRequest(CreatePricedShipData(85, 10), ShipType.Recusant));
                controller.Advance(1f);

                controller.Purchase(new ShipUnitRequest(
                    CreatePricedShipData(EnemyFieldCapacityRule.FLAGSHIP_CAPACITY, 1000), ShipType.Venator));
                controller.Purchase(new ShipUnitRequest(CreatePricedShipData(2, 100), ShipType.Munificent));
                controller.Purchase(new ShipUnitRequest(CreatePricedShipData(2, 100), ShipType.Arquitens));
                controller.Advance(1f);
                Assert.That(factory.Created, Is.EqualTo(new[] { ShipType.Recusant }), "The flagship hold keeps the room.");

                state.DefendHome = true;
                state.IsStationCritical = stationCritical;
                controller.Advance(1f);

                Assert.That(factory.Created, Is.EquivalentTo(new[]
                    { ShipType.Recusant, ShipType.Munificent, ShipType.Arquitens }));
                Assert.That(limits.DeployedUnitCapacity, Is.LessThanOrEqualTo(MAX_UNIT_CAPACITY));
            }
            finally
            {
                new BattleClock(null);
                UnityEngine.Object.DestroyImmediate(data);
            }
        }

        // Run G: only a ship the whole field cap can take holds without bound; a larger one keeps the bounded hold.
        [TestCase(EnemyFieldCapacityRule.FLAGSHIP_CAPACITY - 1, 120, false)]
        [TestCase(EnemyFieldCapacityRule.FLAGSHIP_CAPACITY, 120, true)]
        [TestCase(120, 120, true)]
        [TestCase(121, 120, false)]
        public void FlagshipHold_NeedsTheFlagshipSizeAndRoomInTheWholeCap(int waiterCapacity, int maxUnitCapacity,
            bool expected)
        {
            Assert.That(EnemyDeploymentRules.IsFlagshipHold(waiterCapacity, maxUnitCapacity), Is.EqualTo(expected));
        }

        private EnemyProductionService CreateLandingProduction(IEnemyAiStateProvider aiState, ReinforcementData data,
            EnemyUnitLimitModel limits, TrackingShipFactory factory) =>
            CreateProduction(aiState: aiState, model: new EnemyFactionModel(null, null),
                shipFactory: factory, miningFacilityFactory: null, defendPlatformFactory: null, research: null,
                economyProvider: new TrackingEconomyProvider(), wallet: new TrackingWallet(),
                shipSpawnPoints: new BlockedShipSpawnPoints { IsBlocked = false },
                unitLimitModel: limits, reinforcementData: data,
                enemyStructurePlacementService: new UnavailableStructurePlacement(),
                productionAccess: new OperationalProductionAccess(), squadronLauncher: null,
                squadronCommander: null, owner: TestPlayers.CreateDuel().Get(TestPlayers.Enemy),
                playerRegistry: new PlayerRegistry(), stationFactory: null, profiles: FrigateCatalog(),
                secondStation: new SecondStationLevelModel(), forwardAnchors: NoForwardSpawnAnchors.Instance,
                economyModel: null);

        private static FactionData CreatePricedShipData(int unitCapacity, int price)
        {
            FactionData faction = CreateShipData(unitCapacity);
            SetBackingField(faction, nameof(FactionData.Price), price);
            return faction;
        }

        /// <summary>Past the opening (ships fielded, an outer zone held), fielding the whole cap.</summary>
        private sealed class LandingAiState : IEnemyAiStateProvider
        {
            public bool FleetEmergency { get; set; }
            /// <summary>The own station is pressed: finished ships land as a home defense.</summary>
            public bool DefendHome { get; set; }
            public bool IsStationCritical { get; set; }
            public EnemyStrategicState CurrentState => EnemyStrategicState.Hold;
            public int ActiveShipCount => EnemyDeploymentRules.MINIMUM_REINFORCEMENT_WAVE;
            public bool IsFightingUnequal => true;

            public bool TryGetReinforcementRally(out Vector3 rally, out bool defendHome)
            {
                rally = default;
                defendHome = DefendHome;
                return DefendHome;
            }

            public bool TryGetFleetEmergency(out float timeToLossSeconds, out Vector3 point)
            {
                timeToLossSeconds = FleetEmergency ? 1f : float.PositiveInfinity;
                point = default;
                return FleetEmergency;
            }

            public void FillDefenseDeploymentThreats(PlacementThreatSnapshot threats) => threats.Clear();
        }

        private static FactionData CreateShipData(int unitCapacity)
        {
            var faction = new FactionData();
            SetBackingField(faction, nameof(FactionData.MaxCount), 10);
            SetBackingField(faction, nameof(FactionData.BuildTime), 1);
            SetBackingField(faction, nameof(FactionData.UnitCapacity), unitCapacity);
            return faction;
        }

        [Test]
        public void BlockedShip_RetainsPurchaseAndRetriesWithoutDelayingOtherBuilds()
        {
            var data = ScriptableObject.CreateInstance<ReinforcementData>();
            var shipObject = new GameObject("Deployment test ship");
            try
            {
                SetBackingField(data, nameof(ReinforcementData.MaxUnitCapacity), 10);
                var faction = new FactionData();
                SetBackingField(faction, nameof(FactionData.MaxCount), 1);
                SetBackingField(faction, nameof(FactionData.BuildTime), 10);
                SetBackingField(faction, nameof(FactionData.UnitCapacity), 1);
                var wallet = new TrackingWallet();
                var limits = new EnemyUnitLimitModel();
                var spawnPoints = new BlockedShipSpawnPoints();
                var factory = new TrackingShipFactory();
                var controller = CreateProduction(aiState: new IdleAiState(), model: new EnemyFactionModel(null, null),
                    shipFactory: factory, miningFacilityFactory: null, defendPlatformFactory: null, research: null,
                    economyProvider: new TrackingEconomyProvider(), wallet: wallet, shipSpawnPoints: spawnPoints,
                    unitLimitModel: limits, reinforcementData: data,
                    enemyStructurePlacementService: new UnavailableStructurePlacement(),
                    productionAccess: new OperationalProductionAccess(), squadronLauncher: null,
                    squadronCommander: null, owner: TestPlayers.CreateDuel().Get(TestPlayers.Enemy),
                    playerRegistry: new PlayerRegistry(), stationFactory: null, profiles: FrigateCatalog(),
                    secondStation: new SecondStationLevelModel(), forwardAnchors: NoForwardSpawnAnchors.Instance, economyModel: null);
                var blocked = new ShipUnitRequest(faction, ShipType.Venator);
                controller.Purchase(blocked);
                controller.Purchase(new ShipUnitRequest(faction, ShipType.Recusant));

                controller.Advance(10f);

                Assert.That(factory.Created, Is.EqualTo(new[] { ShipType.Recusant }));
                Assert.That(controller.PendingBuilds.Count, Is.EqualTo(1));
                Assert.That(controller.PendingBuilds[0].Request, Is.SameAs(blocked));
                Assert.That(controller.PendingBuilds[0].TimeLeft, Is.Zero);
                Assert.That(wallet.RefundCount, Is.Zero);
                Assert.That(limits.CurrentUnitCapacity, Is.EqualTo(2));
                Assert.That(limits.ShipOrdersCount, Is.EqualTo(2));
                Assert.That(limits.ReleaseVersion, Is.Zero);

                Assert.That(limits.GetReservedCount(UnitLimitKey.From(blocked)), Is.EqualTo(1),
                    "The blocked ship retains its unit limit reservation.");
                Assert.That(controller.CanQueue(blocked.Id, PurchaseLimits.GetQueueLimit(blocked)), Is.True,
                    "A held ship is the reserve pool, not the queue: its type queues again, as for a human (D6).");
                // Each retry queries the living stations, the default zone, then falls back to a random spawn point.
                controller.Advance(0.5f);
                Assert.That(spawnPoints.BlockedShipAttempts, Is.EqualTo(3));
                controller.Advance(0.5f);
                Assert.That(spawnPoints.BlockedShipAttempts, Is.EqualTo(6));
                Assert.That(wallet.RefundCount, Is.Zero);

                spawnPoints.IsBlocked = false;
                controller.Advance(1f);

                Assert.That(factory.Created, Is.EqualTo(new[] { ShipType.Recusant, ShipType.Venator }));
                Assert.That(controller.PendingBuilds, Is.Empty);
                Assert.That(wallet.SpendCount, Is.EqualTo(2));
                Assert.That(limits.CurrentUnitCapacity, Is.EqualTo(2));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(shipObject);
                UnityEngine.Object.DestroyImmediate(data);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BlockedShip_ProductionLostDuringRetry_ReleasesPendingReinforcement(bool hosted)
        {
            var data = ScriptableObject.CreateInstance<ReinforcementData>();
            try
            {
                SetBackingField(data, nameof(ReinforcementData.MaxUnitCapacity), 10);
                var faction = new FactionData();
                SetBackingField(faction, nameof(FactionData.MaxCount), 1);
                SetBackingField(faction, nameof(FactionData.BuildTime), 10);
                SetBackingField(faction, nameof(FactionData.UnitCapacity), 1);
                var wallet = new TrackingWallet();
                var limits = new EnemyUnitLimitModel();
                var access = new OperationalProductionAccess
                {
                    ProductionHost = hosted ? TestPlayers.Human : TestPlayers.Enemy
                };
                var controller = CreateProduction(aiState: new IdleAiState(), model: new EnemyFactionModel(null, null),
                    shipFactory: null, miningFacilityFactory: null, defendPlatformFactory: null, research: null,
                    economyProvider: new TrackingEconomyProvider(), wallet: wallet,
                    shipSpawnPoints: new BlockedShipSpawnPoints(), unitLimitModel: limits, reinforcementData: data,
                    enemyStructurePlacementService: new UnavailableStructurePlacement(),
                    productionAccess: access, squadronLauncher: null, squadronCommander: null,
                    owner: TestPlayers.CreateDuel().Get(TestPlayers.Enemy), playerRegistry: new PlayerRegistry(), stationFactory: null, profiles: FrigateCatalog(),
                    secondStation: new SecondStationLevelModel(), forwardAnchors: NoForwardSpawnAnchors.Instance, economyModel: null);
                controller.Purchase(new ShipUnitRequest(faction, ShipType.Venator));
                controller.Advance(10f);
                Assert.That(controller.HasPendingReinforcement, Is.True);

                access.CanProduce = false;
                if (!hosted)
                {
                    LogAssert.Expect(LogType.Error, new Regex(@"^\[EnemyAI:Production\] Build failed for ShipUnitRequest"));
                }

                controller.Advance(1f);

                Assert.That(controller.HasPendingReinforcement, Is.False);
                Assert.That(wallet.RefundCount, Is.EqualTo(1));
                Assert.That(limits.CurrentUnitCapacity, Is.Zero);
                Assert.That(limits.ShipOrdersCount, Is.Zero);
                controller.Advance(10f);
                Assert.That(wallet.RefundCount, Is.EqualTo(1));
            }
            finally { UnityEngine.Object.DestroyImmediate(data); }
        }

        // Run H: the queue cancel the order swap uses refunds the full price, releases the reservation and frees the line;
        // CanQueueInPlaceOf already answers as if the order were gone.
        [Test]
        public void CancelQueuedShip_RefundsReleasesAndFreesTheQueue()
        {
            var data = ScriptableObject.CreateInstance<ReinforcementData>();
            try
            {
                var wallet = new TrackingWallet();
                var limits = new EnemyUnitLimitModel();
                EnemyProductionService controller = CreateQueueProduction(data, wallet, limits,
                    new EnemyFactionModel(null, null), out FactionData faction);
                var order = new ShipUnitRequest(faction, ShipType.Venator);
                controller.Purchase(order);
                controller.Advance(1f);
                string id = ShipType.Venator.ToString();
                Assume.That(controller.CanQueue(id, faction.MaxCount), Is.False, "The order fills its queue.");
                Assert.That(controller.CanQueueInPlaceOf(order, id, faction.MaxCount), Is.True);

                controller.CancelQueuedShip(order);

                Assert.That(wallet.RefundCount, Is.EqualTo(1));
                Assert.That(wallet.LastRefunded, Is.SameAs(order));
                Assert.That(controller.HasPendingReinforcement, Is.False);
                Assert.That(limits.CurrentUnitCapacity, Is.Zero);
                Assert.That(limits.ShipOrdersCount, Is.Zero);
                Assert.That(controller.CanQueue(id, faction.MaxCount), Is.True);
            }
            finally { UnityEngine.Object.DestroyImmediate(data); }
        }

        // The queue refund for a saved fleet plan ship (user 2026-12-07) still cancels a queued ship of at most half its
        // price through the same cancel.
        [Test]
        public void SavedPlanShip_QueueRefund_StillCancelsACheapQueuedShip()
        {
            var data = ScriptableObject.CreateInstance<ReinforcementData>();
            try
            {
                var wallet = new TrackingWallet();
                var limits = new EnemyUnitLimitModel();
                var model = new EnemyFactionModel(null, null);
                EnemyProductionService controller = CreateQueueProduction(data, wallet, limits, model,
                    out FactionData faction);
                var order = new ShipUnitRequest(faction, ShipType.Venator);
                controller.Purchase(order);
                controller.Advance(1f);
                Assume.That(controller.HasPendingReinforcement, Is.True);

                model.SavedShipPrice = 4f * faction.Price;
                model.SavedShipMoneyNeeded = faction.Price;
                controller.Advance(1f);

                Assert.That(wallet.RefundCount, Is.EqualTo(1));
                Assert.That(wallet.LastRefunded, Is.SameAs(order));
                Assert.That(controller.HasPendingReinforcement, Is.False);
                Assert.That(limits.CurrentUnitCapacity, Is.Zero);
            }
            finally { UnityEngine.Object.DestroyImmediate(data); }
        }

        /// <summary>A ship of price 1,000, build 10 s, capacity 1 and queue limit 1, with room for 10.</summary>
        private static EnemyProductionService CreateQueueProduction(ReinforcementData data, TrackingWallet wallet,
            EnemyUnitLimitModel limits, EnemyFactionModel model, out FactionData faction)
        {
            SetBackingField(data, nameof(ReinforcementData.MaxUnitCapacity), 10);
            faction = new FactionData();
            SetBackingField(faction, nameof(FactionData.MaxCount), 1);
            SetBackingField(faction, nameof(FactionData.BuildTime), 10);
            SetBackingField(faction, nameof(FactionData.UnitCapacity), 1);
            SetBackingField(faction, nameof(FactionData.Price), 1000);
            return CreateProduction(aiState: new IdleAiState(), model: model,
                shipFactory: null, miningFacilityFactory: null, defendPlatformFactory: null, research: null,
                economyProvider: new TrackingEconomyProvider(), wallet: wallet,
                shipSpawnPoints: new BlockedShipSpawnPoints(), unitLimitModel: limits, reinforcementData: data,
                enemyStructurePlacementService: new UnavailableStructurePlacement(),
                productionAccess: new OperationalProductionAccess { ProductionHost = TestPlayers.Enemy },
                squadronLauncher: null, squadronCommander: null,
                owner: TestPlayers.CreateDuel().Get(TestPlayers.Enemy), playerRegistry: new PlayerRegistry(),
                stationFactory: null, profiles: FrigateCatalog(), secondStation: new SecondStationLevelModel(),
                forwardAnchors: NoForwardSpawnAnchors.Instance, economyModel: new FixedMoney());
        }

        private sealed class FixedMoney : IEconomyModelObserver
        {
            public event Action<float> OnMoneyChanged
            {
                add { }
                remove { }
            }

            public float Money => 0f;
        }

        [Test]
        public void ResearchPurchase_CompletesTierOnBuildAndFreesTheLine()
        {
            FactionResearchModel research = new FactionResearchModel(new FactionRoster(
                LoadSharedData<FactionCatalog>().Get(FactionType.Empire),
                LoadSharedData<MiningFacilityCatalog>(),
                LoadSharedData<DefendPlatformCatalog>(),
                LoadSharedData<SuperWeaponCatalog>()));
            Assert.That(research.TryGetNextTier(ResearchType.IncreasedProduction, out ResearchTierData tier), Is.True);
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();

            try
            {
                SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), 10);
                EnemyUnitLimitModel unitLimitModel = new EnemyUnitLimitModel();
                EnemyProductionService controller = CreateProduction(aiState: new IdleAiState(),
                    model: new EnemyFactionModel(null, null),
                    shipFactory: null,
                    miningFacilityFactory: null,
                    defendPlatformFactory: null,
                    research: research,
                    economyProvider: new TrackingEconomyProvider(),
                    wallet: new TrackingWallet(),
                    shipSpawnPoints: null,
                    unitLimitModel: unitLimitModel,
                    reinforcementData: reinforcementData,
                    enemyStructurePlacementService: new UnavailableStructurePlacement(),
                    productionAccess: new OperationalProductionAccess(),
                    squadronLauncher: null,
                    squadronCommander: null,
                    owner: TestPlayers.CreateDuel().Get(TestPlayers.Enemy),
                    playerRegistry: new PlayerRegistry(), stationFactory: null, profiles: FrigateCatalog(),
                    secondStation: new SecondStationLevelModel(), forwardAnchors: NoForwardSpawnAnchors.Instance, economyModel: null);
                ResearchUnitRequest request =
                    new ResearchUnitRequest(tier.FactionData, ResearchType.IncreasedProduction, 1);

                controller.Purchase(request);

                Assert.That(unitLimitModel.GetReservedCount(UnitLimitKey.From(request)), Is.EqualTo(1));
                Assert.That(research.GetCompletedTiers(ResearchType.IncreasedProduction), Is.Zero);

                controller.Advance(tier.FactionData.BuildTime);

                Assert.That(research.GetCompletedTiers(ResearchType.IncreasedProduction), Is.EqualTo(1));
                Assert.That(research.IncomeMultiplier, Is.GreaterThan(1f));
                Assert.That(unitLimitModel.GetReservedCount(UnitLimitKey.From(request)), Is.Zero);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
            }
        }

        [Test]
        public void Initialize_ResetsStructurePlacementStateOncePerBattle()
        {
            EnemyFactionModel model =
                new EnemyFactionModel(null, null);

            TrackingStructurePlacement structurePlacement =
                new TrackingStructurePlacement();
            EnemyProductionService controller = CreateProduction(aiState: new IdleAiState(),
                model: model,
                shipFactory: null,
                miningFacilityFactory: null,
                defendPlatformFactory: null,
                research: null,
                economyProvider: new TrackingEconomyProvider(),
                wallet: null,
                shipSpawnPoints: null,
                unitLimitModel: new EnemyUnitLimitModel(),
                reinforcementData: null,
                enemyStructurePlacementService: structurePlacement,
                productionAccess: new OperationalProductionAccess(),
                squadronLauncher: null,
                squadronCommander: null,
                owner: TestPlayers.CreateDuel().Get(TestPlayers.Enemy),
                playerRegistry: new PlayerRegistry(), stationFactory: null, profiles: FrigateCatalog(),
                    secondStation: new SecondStationLevelModel(), forwardAnchors: NoForwardSpawnAnchors.Instance, economyModel: null);

            controller.Initialize();
            controller.Initialize();

            Assert.That(structurePlacement.ResetCount, Is.EqualTo(1));

            controller.LateDispose();
        }

        // W69: platforms and miners wait their queue build time like a human's before placement; a paid structure with no
        // point stays queued and retries instead of a refund-and-rebuy loop.
        [TestCase(false)]
        [TestCase(true)]
        public void StructurePurchase_WaitsItsBuildTime_ThenRetriesPlacementWhilePaid(bool platform)
        {
            var data = ScriptableObject.CreateInstance<ReinforcementData>();
            try
            {
                SetBackingField(data, nameof(ReinforcementData.MaxUnitCapacity), 10);
                var faction = new FactionData();
                SetBackingField(faction, nameof(FactionData.MaxCount), 1);
                SetBackingField(faction, nameof(FactionData.BuildTime), 30);
                SetBackingField(faction, nameof(FactionData.UnitCapacity), 1);
                var wallet = new TrackingWallet();
                var limits = new EnemyUnitLimitModel();
                var placement = new UnavailableStructurePlacement();
                var controller = CreateProduction(aiState: new IdleAiState(), model: new EnemyFactionModel(null, null),
                    shipFactory: null, miningFacilityFactory: null, defendPlatformFactory: null, research: null,
                    economyProvider: new TrackingEconomyProvider(), wallet: wallet, shipSpawnPoints: null,
                    unitLimitModel: limits, reinforcementData: data,
                    enemyStructurePlacementService: placement,
                    productionAccess: new OperationalProductionAccess(), squadronLauncher: null,
                    squadronCommander: null, owner: TestPlayers.CreateDuel().Get(TestPlayers.Enemy),
                    playerRegistry: new PlayerRegistry(), stationFactory: null, profiles: FrigateCatalog(),
                    secondStation: new SecondStationLevelModel(), forwardAnchors: NoForwardSpawnAnchors.Instance, economyModel: null);
                UnitRequest request = platform
                    ? new DefendPlatformUnitRequest(faction, DefendPlatformType.Xq6)
                    : new MiningFacilityUnitRequest(faction, MiningFacilityType.CommonMiner);

                controller.Purchase(request);

                Assert.That(wallet.SpendCount, Is.EqualTo(1));
                Assert.That(controller.PendingBuilds, Has.Count.EqualTo(1));
                Assert.That(controller.HasPlatformInProgress, Is.EqualTo(platform),
                    "A queued platform counts as the platform in progress; a miner does not.");
                controller.Advance(faction.BuildTime - 1f);
                Assert.That(placement.DeferredCount, Is.Zero, "No placement before the queue build time.");

                controller.Advance(1f);
                Assert.That(placement.DeferredCount, Is.EqualTo(1), "Placement is tried once the build completes.");
                Assert.That(wallet.RefundCount, Is.Zero);
                Assert.That(controller.PendingBuilds, Has.Count.EqualTo(1), "The paid structure waits for a point.");
                Assert.That(limits.GetReservedCount(UnitLimitKey.From(request)), Is.EqualTo(1),
                    "The paid structure keeps its purchase slot.");
                Assert.That(limits.CurrentUnitCapacity, Is.Zero, "Structures never use population, as for a human.");
                Assert.That(controller.HasPlatformInProgress, Is.EqualTo(platform));
            }
            finally { UnityEngine.Object.DestroyImmediate(data); }
        }

        // W69: with no team base left, a completed structure cannot be placed; it is refunded so it never keeps a
        // defeated faction alive.
        [Test]
        public void StructureBuild_WithoutTeamBase_IsRefunded()
        {
            var data = ScriptableObject.CreateInstance<ReinforcementData>();
            try
            {
                SetBackingField(data, nameof(ReinforcementData.MaxUnitCapacity), 10);
                var faction = new FactionData();
                SetBackingField(faction, nameof(FactionData.MaxCount), 1);
                SetBackingField(faction, nameof(FactionData.BuildTime), 30);
                SetBackingField(faction, nameof(FactionData.UnitCapacity), 1);
                var wallet = new TrackingWallet();
                var limits = new EnemyUnitLimitModel();
                var access = new OperationalProductionAccess();
                var controller = CreateProduction(aiState: new IdleAiState(), model: new EnemyFactionModel(null, null),
                    shipFactory: null, miningFacilityFactory: null, defendPlatformFactory: null, research: null,
                    economyProvider: new TrackingEconomyProvider(), wallet: wallet, shipSpawnPoints: null,
                    unitLimitModel: limits, reinforcementData: data,
                    enemyStructurePlacementService: new UnavailableStructurePlacement(),
                    productionAccess: access, squadronLauncher: null,
                    squadronCommander: null, owner: TestPlayers.CreateDuel().Get(TestPlayers.Enemy),
                    playerRegistry: new PlayerRegistry(), stationFactory: null, profiles: FrigateCatalog(),
                    secondStation: new SecondStationLevelModel(), forwardAnchors: NoForwardSpawnAnchors.Instance, economyModel: null);
                var platform = new DefendPlatformUnitRequest(faction, DefendPlatformType.Xq6);
                controller.Purchase(platform);

                access.CanProduce = false;
                controller.Advance(faction.BuildTime);

                Assert.That(wallet.RefundCount, Is.EqualTo(1));
                Assert.That(controller.HasPendingReinforcement, Is.False);
                Assert.That(limits.GetReservedCount(UnitLimitKey.From(platform)), Is.Zero);
            }
            finally { UnityEngine.Object.DestroyImmediate(data); }
        }

        // W69: the per-type queue limit of ships is the human one, not the unit's MaxCount.
        [Test]
        public void Purchase_PerTypeQueueLimit_IsTheHumanLimit()
        {
            var data = ScriptableObject.CreateInstance<ReinforcementData>();
            try
            {
                SetBackingField(data, nameof(ReinforcementData.MaxUnitCapacity), 1000);
                var faction = new FactionData();
                SetBackingField(faction, nameof(FactionData.BuildTime), 10);
                SetBackingField(faction, nameof(FactionData.UnitCapacity), 1);
                // MaxCount above the human queue limit: only the queue limit stops the purchases.
                SetBackingField(faction, nameof(FactionData.MaxCount), 100);
                int humanLimit = PurchaseLimits.GetQueueLimit(new ShipUnitRequest(faction, ShipType.Venator));
                Assert.That(humanLimit, Is.LessThan(faction.MaxCount));
                var controller = CreateProduction(aiState: new IdleAiState(), model: new EnemyFactionModel(null, null),
                    shipFactory: null, miningFacilityFactory: null, defendPlatformFactory: null, research: null,
                    economyProvider: new TrackingEconomyProvider(), wallet: new TrackingWallet(), shipSpawnPoints: null,
                    unitLimitModel: new EnemyUnitLimitModel(), reinforcementData: data,
                    enemyStructurePlacementService: new UnavailableStructurePlacement(),
                    productionAccess: new OperationalProductionAccess(), squadronLauncher: null,
                    squadronCommander: null, owner: TestPlayers.CreateDuel().Get(TestPlayers.Enemy),
                    playerRegistry: new PlayerRegistry(), stationFactory: null, profiles: FrigateCatalog(),
                    secondStation: new SecondStationLevelModel(), forwardAnchors: NoForwardSpawnAnchors.Instance, economyModel: null);

                for (int i = 0; i < faction.MaxCount; i++)
                {
                    controller.Purchase(new ShipUnitRequest(faction, ShipType.Venator));
                }

                Assert.That(controller.PendingBuilds, Has.Count.EqualTo(humanLimit));
                controller.LateDispose();
            }
            finally { UnityEngine.Object.DestroyImmediate(data); }
        }

        // W56: with no living own station, an assault capital lands beside the escorted group body, never at a relay or
        // an allied base; with no body to join it is held, then refunded.
        [TestCase(true)]
        [TestCase(false)]
        public void AssaultCapital_WithoutOwnStation_LandsOnlyBesideTheBody(bool bodyAnchor)
        {
            var data = ScriptableObject.CreateInstance<ReinforcementData>();
            var shipObject = new GameObject("Capital deployment ship");
            try
            {
                SetBackingField(data, nameof(ReinforcementData.MaxUnitCapacity), 1000);
                var roster = new FactionRoster(LoadSharedData<FactionCatalog>().Get(FactionType.Empire),
                    LoadSharedData<MiningFacilityCatalog>(), LoadSharedData<DefendPlatformCatalog>(),
                    LoadSharedData<SuperWeaponCatalog>());
                KeyValuePair<ShipType, FactionData> capital =
                    roster.Ships.FirstOrDefault(ship => ship.Value.AvailableLevel >= 4);
                Assert.That(capital.Value, Is.Not.Null, "The Empire roster unlocks a ship at level 4 or later.");
                var spawnPoints = new ForwardShipSpawnPoints { ForwardOpen = true };
                var factory = new TrackingShipFactory();
                var wallet = new TrackingWallet();
                var limits = new EnemyUnitLimitModel();
                IEnemyForwardSpawnAnchors anchors = bodyAnchor
                    ? new FixedForwardAnchors(new ForwardSpawnAnchor(new Vector3(200f, 0f, 1200f), "ship"))
                    : NoForwardSpawnAnchors.Instance;
                var controller = CreateProduction(
                    aiState: new TaskAiState { Rally = new Vector3(0f, 0f, 1500f) },
                    model: new EnemyFactionModel(null, roster),
                    shipFactory: factory, miningFacilityFactory: null, defendPlatformFactory: null, research: null,
                    economyProvider: new TrackingEconomyProvider(), wallet: wallet,
                    shipSpawnPoints: spawnPoints, unitLimitModel: limits, reinforcementData: data,
                    enemyStructurePlacementService: new UnavailableStructurePlacement(),
                    // An allied base still produces; the own station is gone.
                    productionAccess: new OperationalProductionAccess { HasHostBaseOverride = false },
                    squadronLauncher: null, squadronCommander: null,
                    owner: TestPlayers.CreateDuel().Get(TestPlayers.Enemy),
                    playerRegistry: new PlayerRegistry(), stationFactory: null,
                    profiles: CapitalCatalog(capital.Key),
                    secondStation: new SecondStationLevelModel(), forwardAnchors: anchors, economyModel: null);

                controller.Purchase(new ShipUnitRequest(capital.Value, capital.Key));
                controller.Advance(capital.Value.BuildTime);

                if (bodyAnchor)
                {
                    Assert.That(factory.Created, Is.EqualTo(new[] { capital.Key }));
                    Assert.That(factory.Positions[0], Is.EqualTo(ForwardShipSpawnPoints.FORWARD_POINT));
                    return;
                }
                Assert.That(factory.Created, Is.Empty, "No relay or allied-base landing without a body.");
                Assert.That(spawnPoints.Calls, Does.Not.Contain("near"));
                Assert.That(wallet.RefundCount, Is.Zero, "Held while a body may still gather.");
                for (int i = 0; i < 30 && wallet.RefundCount == 0; i++)
                {
                    controller.Advance(1f);
                }

                Assert.That(wallet.RefundCount, Is.EqualTo(1), "A capital with nowhere to land is not bought.");
                Assert.That(factory.Created, Is.Empty);
                Assert.That(controller.PendingBuilds, Is.Empty);
                Assert.That(limits.CurrentUnitCapacity, Is.Zero);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(shipObject);
                UnityEngine.Object.DestroyImmediate(data);
            }
        }

        // W68: with a planned attack wave the finished ship lands beside the nearest own unit at the wave target through the
        // planned-wave anchors (relaxed escort filters); without one the normal forward anchors are used.
        [TestCase(true)]
        [TestCase(false)]
        public void PlannedWave_LandsThroughThePlannedWaveAnchors(bool planned)
        {
            var data = ScriptableObject.CreateInstance<ReinforcementData>();
            var shipObject = new GameObject("Planned wave ship");
            try
            {
                SetBackingField(data, nameof(ReinforcementData.MaxUnitCapacity), 1000);
                var roster = new FactionRoster(LoadSharedData<FactionCatalog>().Get(FactionType.Empire),
                    LoadSharedData<MiningFacilityCatalog>(), LoadSharedData<DefendPlatformCatalog>(),
                    LoadSharedData<SuperWeaponCatalog>());
                KeyValuePair<ShipType, FactionData> ship =
                    roster.Ships.FirstOrDefault(entry => entry.Value.AvailableLevel <= 1);
                Assert.That(ship.Value, Is.Not.Null, "The Empire roster has a ship at level 1.");
                var spawnPoints = new ForwardShipSpawnPoints { ForwardOpen = true };
                var factory = new TrackingShipFactory();
                var anchors = new FixedForwardAnchors(new ForwardSpawnAnchor(new Vector3(200f, 0f, 1200f), "ship"));
                Vector3 target = new Vector3(0f, 0f, 1500f);
                var controller = CreateProduction(
                    aiState: new TaskAiState { Rally = target, PlannedWave = planned ? target : (Vector3?)null },
                    model: new EnemyFactionModel(null, roster),
                    shipFactory: factory, miningFacilityFactory: null, defendPlatformFactory: null, research: null,
                    economyProvider: new TrackingEconomyProvider(), wallet: new TrackingWallet(),
                    shipSpawnPoints: spawnPoints, unitLimitModel: new EnemyUnitLimitModel(), reinforcementData: data,
                    enemyStructurePlacementService: new UnavailableStructurePlacement(),
                    productionAccess: new OperationalProductionAccess(),
                    squadronLauncher: null, squadronCommander: null,
                    owner: TestPlayers.CreateDuel().Get(TestPlayers.Enemy),
                    playerRegistry: new PlayerRegistry(), stationFactory: null, profiles: FrigateCatalog(),
                    secondStation: new SecondStationLevelModel(), forwardAnchors: anchors, economyModel: null);

                controller.Purchase(new ShipUnitRequest(ship.Value, ship.Key));
                controller.Advance(ship.Value.BuildTime);

                Assert.That(factory.Created, Is.EqualTo(new[] { ship.Key }));
                Assert.That(factory.Positions[0], Is.EqualTo(ForwardShipSpawnPoints.FORWARD_POINT));
                Assert.That(anchors.LastTask, Is.EqualTo(target));
                Assert.That(anchors.PlannedWaveCalls, Is.EqualTo(planned ? 1 : 0));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(shipObject);
                UnityEngine.Object.DestroyImmediate(data);
            }
        }

        // 2026-11-27 online match: capitals finished at the field cap waited in the queue while the assault gate counted
        // only landed ones, so the AI never attacked. The controller now reports held assault capitals to the gate.
        [Test]
        public void HeldAssaultCapital_IsReportedToTheAssaultGate()
        {
            var data = ScriptableObject.CreateInstance<ReinforcementData>();
            var shipObject = new GameObject("Held capital ship");
            try
            {
                SetBackingField(data, nameof(ReinforcementData.MaxUnitCapacity), 1000);
                var roster = new FactionRoster(LoadSharedData<FactionCatalog>().Get(FactionType.Empire),
                    LoadSharedData<MiningFacilityCatalog>(), LoadSharedData<DefendPlatformCatalog>(),
                    LoadSharedData<SuperWeaponCatalog>());
                KeyValuePair<ShipType, FactionData> capital =
                    roster.Ships.FirstOrDefault(ship => ship.Value.AvailableLevel >= 4);
                Assert.That(capital.Value, Is.Not.Null, "The Empire roster unlocks a ship at level 4 or later.");
                var model = new EnemyFactionModel(null, roster) { CurrentLevel = 4 };
                var factory = new TrackingShipFactory();
                var controller = CreateProduction(
                    aiState: new TaskAiState { Rally = new Vector3(0f, 0f, 1500f) },
                    model: model,
                    shipFactory: factory, miningFacilityFactory: null, defendPlatformFactory: null, research: null,
                    economyProvider: new TrackingEconomyProvider(), wallet: new TrackingWallet(),
                    shipSpawnPoints: new ForwardShipSpawnPoints { ForwardOpen = true },
                    unitLimitModel: new EnemyUnitLimitModel(), reinforcementData: data,
                    enemyStructurePlacementService: new UnavailableStructurePlacement(),
                    productionAccess: new OperationalProductionAccess { HasHostBaseOverride = false },
                    squadronLauncher: null, squadronCommander: null,
                    owner: TestPlayers.CreateDuel().Get(TestPlayers.Enemy),
                    playerRegistry: new PlayerRegistry(), stationFactory: null,
                    profiles: RosterCatalog(roster, capital.Key),
                    secondStation: new SecondStationLevelModel(), forwardAnchors: NoForwardSpawnAnchors.Instance,
                    economyModel: null);

                controller.Purchase(new ShipUnitRequest(capital.Value, capital.Key));
                Assert.That(model.HeldAssaultCapitals, Is.Zero, "A capital still in production is not held.");
                controller.Advance(capital.Value.BuildTime);

                Assert.That(factory.Created, Is.Empty, "No body to land beside: the capital waits in the queue.");
                Assert.That(model.HeldAssaultCapitals, Is.EqualTo(1));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(shipObject);
                UnityEngine.Object.DestroyImmediate(data);
            }
        }

        /// <summary>The given type rates as a capital, every other roster ship as a frigate.</summary>
        private static UnitCombatProfileCatalog RosterCatalog(FactionRoster roster, ShipType capital)
        {
            var catalog = new UnitCombatProfileCatalog(null, null, null, null);
            var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                .GetField("_profiles", PRIVATE_INSTANCE).GetValue(catalog);
            foreach (ShipType ship in roster.Ships.Keys)
            {
                profiles.Add(UnitTypeId.Ship(ship), new UnitCombatProfile(
                    ship == capital ? ShipClass.Capital : ShipClass.Frigate, 1f, 0f,
                    new float[ForceComposition.ClassSlots], new float[ForceComposition.ClassSlots],
                    new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>()));
            }

            return catalog;
        }

        /// <summary>Every ship of the given type rates as a capital; other types are unknown to the catalog.</summary>
        private static UnitCombatProfileCatalog CapitalCatalog(ShipType capital)
        {
            var catalog = new UnitCombatProfileCatalog(null, null, null, null);
            var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                .GetField("_profiles", PRIVATE_INSTANCE).GetValue(catalog);
            profiles.Add(UnitTypeId.Ship(capital), new UnitCombatProfile(ShipClass.Capital, 1f, 0f,
                new float[ForceComposition.ClassSlots], new float[ForceComposition.ClassSlots],
                new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>()));
            return catalog;
        }

        /// <summary>Every ship type rates as a plain frigate: for tests where unit ratings play no part.</summary>
        private static UnitCombatProfileCatalog FrigateCatalog()
        {
            var catalog = new UnitCombatProfileCatalog(null, null, null, null);
            var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                .GetField("_profiles", PRIVATE_INSTANCE).GetValue(catalog);
            foreach (ShipType ship in Enum.GetValues(typeof(ShipType)))
            {
                profiles[UnitTypeId.Ship(ship)] = new UnitCombatProfile(ShipClass.Frigate, 1f, 0f,
                    new float[ForceComposition.ClassSlots], new float[ForceComposition.ClassSlots],
                    new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>());
            }

            return catalog;
        }

        private static T LoadSharedData<T>() where T : ScriptableObject
        {
            T data = AssetDatabase.LoadAssetAtPath<T>(
                "Assets/Settings/Data/Factions/Shared/" + typeof(T).Name + ".asset");
            Assert.That(data, Is.Not.Null, typeof(T).Name);
            return data;
        }

        [Test]
        public void HostedPurchase_RejectsUpgradesAndRefundsQueuedShipAfterHostLoss()
        {
            var data = ScriptableObject.CreateInstance<ReinforcementData>();
            try
            {
                SetBackingField(data, nameof(ReinforcementData.MaxUnitCapacity), 10);
                var faction = new FactionData();
                SetBackingField(faction, nameof(FactionData.MaxCount), 1);
                SetBackingField(faction, nameof(FactionData.BuildTime), 10);
                SetBackingField(faction, nameof(FactionData.UnitCapacity), 1);
                var access = new OperationalProductionAccess { ProductionHost = TestPlayers.Human };
                var wallet = new TrackingWallet();
                var limits = new EnemyUnitLimitModel(); var model = new EnemyFactionModel(null, null);
                var controller = CreateProduction(aiState: new IdleAiState(), model: model, shipFactory: null,
                    miningFacilityFactory: null, defendPlatformFactory: null, research: null,
                    economyProvider: new TrackingEconomyProvider(), wallet: wallet, shipSpawnPoints: null,
                    unitLimitModel: limits, reinforcementData: data, enemyStructurePlacementService: new UnavailableStructurePlacement(),
                    productionAccess: access, squadronLauncher: null, squadronCommander: null,
                    owner: TestPlayers.CreateDuel().Get(TestPlayers.Enemy), playerRegistry: new PlayerRegistry(), stationFactory: null, profiles: FrigateCatalog(),
                    secondStation: new SecondStationLevelModel(), forwardAnchors: NoForwardSpawnAnchors.Instance, economyModel: null);
                controller.Purchase(new LevelUnitRequest(faction, 1));
                Assert.That(wallet.SpendCount, Is.Zero);
                Assert.That(controller.ForceUpgradeStation(), Is.False);
                controller.Purchase(new ShipUnitRequest(faction, ShipType.Venator));
                Assert.That(wallet.SpendCount, Is.EqualTo(1));
                access.CanProduce = false;
                controller.Advance(10f);
                Assert.That(wallet.RefundCount, Is.EqualTo(1));
                Assert.That(limits.CurrentUnitCapacity, Is.Zero);
                Assert.That(limits.ShipOrdersCount, Is.Zero);
                controller.LateDispose();
            }
            finally { UnityEngine.Object.DestroyImmediate(data); }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SecondStation_RefundsAnUnsupportedUpgrade_AndKeepsAnUnplaceableStationQueued(bool upgrade)
        {
            var data = ScriptableObject.CreateInstance<ReinforcementData>();
            var levels = ScriptableObject.CreateInstance<StationLevelData>();
            try
            {
                var faction = new FactionData();
                SetBackingField(faction, nameof(FactionData.MaxCount), 1);
                SetBackingField(faction, nameof(FactionData.UnitCapacity), 1);
                var secondStationData = new FactionData();
                SetBackingField(secondStationData, nameof(FactionData.AvailableLevel), 2);
                typeof(StationLevelData).GetField("secondStation", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(levels, secondStationData);
                var wallet = new TrackingWallet();
                var limits = new EnemyUnitLimitModel();
                var controller = CreateProduction(aiState: new IdleAiState(),
                    model: new EnemyFactionModel(levels, null), shipFactory: null,
                    miningFacilityFactory: null, defendPlatformFactory: null, research: null,
                    economyProvider: new TrackingEconomyProvider(), wallet: wallet, shipSpawnPoints: null,
                    unitLimitModel: limits, reinforcementData: data,
                    enemyStructurePlacementService: new UnavailableStructurePlacement { IsRecovering = true },
                    productionAccess: new OperationalProductionAccess(),
                    squadronLauncher: null, squadronCommander: null,
                    owner: TestPlayers.CreateDuel().Get(TestPlayers.Enemy), playerRegistry: new PlayerRegistry(), stationFactory: null, profiles: FrigateCatalog(),
                    secondStation: new SecondStationLevelModel(), forwardAnchors: NoForwardSpawnAnchors.Instance, economyModel: null);
                UnitRequest request = upgrade ? new SecondStationLevelUnitRequest(faction, 1) : new SecondStationUnitRequest(faction);

                controller.Purchase(request);
                Assert.That(wallet.SpendCount, Is.Zero);
                Assert.That(controller.PendingBuilds, Is.Empty);

                controller.RestorePendingBuild(request, 30f);
                Assert.That(limits.GetReservedCount(UnitLimitKey.From(request)), Is.EqualTo(1));
                // A restored upgrade keeps its build time; with no second station it is refunded when it completes.
                controller.Advance(30f);
                if (upgrade)
                {
                    Assert.That(wallet.RefundCount, Is.EqualTo(1));
                    Assert.That(controller.PendingBuilds, Is.Empty);
                    Assert.That(limits.GetReservedCount(UnitLimitKey.From(request)), Is.Zero);
                    controller.Advance(1f);
                    Assert.That(wallet.RefundCount, Is.EqualTo(1));
                    return;
                }

                // Round 6 (G6d): a paid station with no placement point stays queued and retries; no refund-and-rebuy.
                Assert.That(wallet.RefundCount, Is.Zero);
                Assert.That(controller.PendingBuilds, Has.Count.EqualTo(1));
                Assert.That(limits.GetReservedCount(UnitLimitKey.From(request)), Is.EqualTo(1));
                controller.Advance(30f);
                Assert.That(wallet.RefundCount, Is.Zero);
                Assert.That(controller.PendingBuilds, Has.Count.EqualTo(1));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(data);
                UnityEngine.Object.DestroyImmediate(levels);
            }
        }

        // W1: the AI upgrades its second station with the real build time, never past the main station's level, one
        // upgrade at a time, and gets the money back when the station dies first.
        [TestCase(false)]
        [TestCase(true)]
        public void SecondStationUpgrade_BuildsBelowTheMainLevel_AndIsRefundedWhenTheStationFalls(bool stationFalls)
        {
            var data = ScriptableObject.CreateInstance<ReinforcementData>();
            try
            {
                var upgrade = new FactionData();
                SetBackingField(upgrade, nameof(FactionData.MaxCount), 1);
                SetBackingField(upgrade, nameof(FactionData.BuildTime), 10);
                var wallet = new TrackingWallet();
                var model = new EnemyFactionModel(null, null) { CurrentLevel = 2 };
                var secondStation = new SecondStationLevelModel { IsBuilt = true };
                var controller = CreateProduction(aiState: new IdleAiState(), model: model, shipFactory: null,
                    miningFacilityFactory: null, defendPlatformFactory: null, research: null,
                    economyProvider: new TrackingEconomyProvider(), wallet: wallet, shipSpawnPoints: null,
                    unitLimitModel: new EnemyUnitLimitModel(), reinforcementData: data,
                    enemyStructurePlacementService: new UnavailableStructurePlacement(),
                    productionAccess: new OperationalProductionAccess(), squadronLauncher: null,
                    squadronCommander: null, owner: TestPlayers.CreateDuel().Get(TestPlayers.Enemy),
                    playerRegistry: new PlayerRegistry(), stationFactory: null, profiles: FrigateCatalog(),
                    secondStation: secondStation, forwardAnchors: NoForwardSpawnAnchors.Instance, economyModel: null);
                controller.Initialize();

                controller.Purchase(new SecondStationLevelUnitRequest(upgrade, 1));
                controller.Purchase(new SecondStationLevelUnitRequest(upgrade, 1));
                Assert.That(wallet.SpendCount, Is.EqualTo(1), "One second-station upgrade at a time.");
                Assert.That(controller.IsUpgradingSecondStation, Is.True);

                if (stationFalls)
                {
                    secondStation.HandleLost();
                    Assert.That(wallet.RefundCount, Is.EqualTo(1));
                    Assert.That(controller.PendingBuilds, Is.Empty);
                    controller.LateDispose();
                    return;
                }

                controller.Advance(upgrade.BuildTime - 1f);
                Assert.That(secondStation.CurrentLevel, Is.EqualTo(1), "The upgrade takes its build time.");
                controller.Advance(1f);
                Assert.That(secondStation.CurrentLevel, Is.EqualTo(2));
                Assert.That(controller.IsUpgradingSecondStation, Is.False);

                controller.Purchase(new SecondStationLevelUnitRequest(upgrade, 2));
                Assert.That(wallet.SpendCount, Is.EqualTo(1), "Never past the main station's level.");
                controller.LateDispose();
            }
            finally { UnityEngine.Object.DestroyImmediate(data); }
        }

        [Test]
        public void StationUpgrade_WaitsForBuildTimeAndBlocksASecondPurchase()
        {
            var data = ScriptableObject.CreateInstance<ReinforcementData>();
            try
            {
                var upgrade = new FactionData();
                SetBackingField(upgrade, nameof(FactionData.MaxCount), 1);
                SetBackingField(upgrade, nameof(FactionData.BuildTime), 10);
                var wallet = new TrackingWallet();
                var model = new EnemyFactionModel(null, null);
                var controller = CreateProduction(aiState: new IdleAiState(), model: model, shipFactory: null,
                    miningFacilityFactory: null, defendPlatformFactory: null, research: null,
                    economyProvider: new TrackingEconomyProvider(), wallet: wallet, shipSpawnPoints: null,
                    unitLimitModel: new EnemyUnitLimitModel(), reinforcementData: data,
                    enemyStructurePlacementService: new UnavailableStructurePlacement(),
                    productionAccess: new OperationalProductionAccess(), squadronLauncher: null,
                    squadronCommander: null, owner: TestPlayers.CreateDuel().Get(TestPlayers.Enemy),
                    playerRegistry: new PlayerRegistry(), stationFactory: null, profiles: FrigateCatalog(),
                    secondStation: new SecondStationLevelModel(), forwardAnchors: NoForwardSpawnAnchors.Instance, economyModel: null);

                controller.Purchase(new LevelUnitRequest(upgrade, 1));
                controller.Purchase(new LevelUnitRequest(upgrade, 1));

                Assert.That(wallet.SpendCount, Is.EqualTo(1));
                Assert.That(controller.IsUpgradingStation, Is.True);
                controller.Advance(9f);
                Assert.That(model.CurrentLevel, Is.EqualTo(1));
                controller.Advance(1f);
                Assert.That(model.CurrentLevel, Is.EqualTo(2));
                Assert.That(controller.IsUpgradingStation, Is.False);
            }
            finally { UnityEngine.Object.DestroyImmediate(data); }
        }

        private static EnemyProductionService CreateProduction(
            IEconomyProvider economyProvider,
            IWallet wallet,
            IShipSpawnPoints shipSpawnPoints,
            IEnemyStructurePlacementService enemyStructurePlacementService,
            IProductionAccess productionAccess,
            ISquadronLauncher squadronLauncher,
            IEnemySquadronCommander squadronCommander,
            IPlayerRegistry playerRegistry,
            EnemyFactionModel model,
            ShipFactory shipFactory,
            MiningFacilityFactory miningFacilityFactory,
            DefendPlatformFactory defendPlatformFactory,
            FactionResearchModel research,
            EnemyUnitLimitModel unitLimitModel,
            ReinforcementData reinforcementData,
            PlayerSlot owner,
            IEnemyAiStateProvider aiState,
            SpaceStationFactory stationFactory,
            UnitCombatProfileCatalog profiles,
            SecondStationLevelModel secondStation,
            IEnemyForwardSpawnAnchors forwardAnchors,
            IEconomyModelObserver economyModel) =>
            new EnemyProductionService(economyProvider, wallet, shipSpawnPoints, enemyStructurePlacementService,
                productionAccess, squadronLauncher, squadronCommander, playerRegistry, model, shipFactory,
                miningFacilityFactory, defendPlatformFactory, research, unitLimitModel, reinforcementData, owner,
                aiState, stationFactory, profiles, secondStation, forwardAnchors, economyModel);

        private static void SetBackingField<T>(
            object target,
            string propertyName,
            T value)
        {
            FieldInfo field = target.GetType().GetField(
                $"<{propertyName}>k__BackingField",
                PRIVATE_INSTANCE);
            Assert.That(field, Is.Not.Null);
            field.SetValue(target, value);
        }

        private sealed class IdleAiState : IEnemyAiStateProvider
        {
            public IdleAiState(bool fightingUnequal = false) => IsFightingUnequal = fightingUnequal;
            public bool IsFightingUnequal { get; }
            public EnemyStrategicState CurrentState => EnemyStrategicState.Hold;
            public int ActiveShipCount => 0;
            public bool TryGetReinforcementRally(out Vector3 rally, out bool defendHome)
            {
                rally = default;
                defendHome = false;
                return false;
            }
        }

        private sealed class TaskAiState : IEnemyAiStateProvider
        {
            public EnemyStrategicState CurrentState => EnemyStrategicState.CaptureZone;
            public int ActiveShipCount => 0;
            public Vector3 Rally { get; set; }
            public bool DefendHome { get; set; }
            public Vector3? PlannedWave { get; set; }

            public bool TryGetReinforcementRally(out Vector3 rally, out bool defendHome)
            {
                rally = Rally;
                defendHome = DefendHome;
                return true;
            }

            public bool TryGetPlannedWave(out Vector3 target)
            {
                target = PlannedWave ?? default;
                return PlannedWave.HasValue;
            }

            public void FillDefenseDeploymentThreats(PlacementThreatSnapshot threats) => threats.Clear();
        }

        private sealed class FixedForwardAnchors : IEnemyForwardSpawnAnchors
        {
            private readonly ForwardSpawnAnchor _anchor;

            public int Calls { get; private set; }
            public int PlannedWaveCalls { get; private set; }
            public Vector3 LastTask { get; private set; }

            public FixedForwardAnchors(ForwardSpawnAnchor anchor) => _anchor = anchor;

            public bool Collect(Vector3 task, IReadOnlyList<Vector3> landedShips, bool capital,
            List<ForwardSpawnAnchor> anchors,
                out Vector3 awayFrom)
            {
                Calls++;
                LastTask = task;
                anchors.Clear();
                anchors.Add(_anchor);
                awayFrom = Vector3.zero;
                return true;
            }

            public bool CollectPlannedWave(Vector3 task, IReadOnlyList<Vector3> landedShips,
                List<ForwardSpawnAnchor> anchors, out Vector3 awayFrom)
            {
                PlannedWaveCalls++;
                return Collect(task, landedShips, false, anchors, out awayFrom);
            }

            public bool IsFarTask(Vector3 task) => false;
        }

        /// <summary>A task with no stake at home, and any flank wave holds long enough.</summary>
        private sealed class FlankAiState : IEnemyAiStateProvider
        {
            public EnemyStrategicState CurrentState => EnemyStrategicState.CaptureZone;
            public int ActiveShipCount => 0;
            public Vector3 Rally { get; set; }

            public bool TryGetReinforcementRally(out Vector3 rally, out bool defendHome)
            {
                rally = Rally;
                defendHome = false;
                return true;
            }

            public float GetFlankWaveHoldSeconds(ForceComposition wave, Vector3 enemyCenter) =>
                float.PositiveInfinity;

            public void FillDefenseDeploymentThreats(PlacementThreatSnapshot threats) => threats.Clear();
        }

        /// <summary>One own ship fights the enemy at a fixed center; no forward anchors.</summary>
        private sealed class FlankAnchors : IEnemyForwardSpawnAnchors
        {
            private readonly Vector3 _enemyCenter;

            public FlankAnchors(Vector3 enemyCenter) => _enemyCenter = enemyCenter;

            public bool Collect(Vector3 task, IReadOnlyList<Vector3> landedShips, bool capital,
                List<ForwardSpawnAnchor> anchors, out Vector3 awayFrom)
            {
                anchors.Clear();
                awayFrom = default;
                return false;
            }

            public bool CollectPlannedWave(Vector3 task, IReadOnlyList<Vector3> landedShips,
                List<ForwardSpawnAnchor> anchors, out Vector3 awayFrom) =>
                Collect(task, landedShips, false, anchors, out awayFrom);

            public bool CollectFlank(Vector3 task, List<Vector3> fighters, out Vector3 enemyCenter)
            {
                fighters.Clear();
                fighters.Add(_enemyCenter + new Vector3(-600f, 0f, 0f));
                enemyCenter = _enemyCenter;
                return true;
            }

            public bool IsFarTask(Vector3 task) => false;
        }

        private sealed class ForwardShipSpawnPoints : IShipSpawnPoints
        {
            public static readonly Vector3 FORWARD_POINT = new Vector3(300f, 0f, 1400f);
            public static readonly Vector3 NEAR_POINT = new Vector3(0f, 0f, -800f);
            public static readonly Vector3 FLANK_POINT = new Vector3(900f, 0f, 1700f);

            public bool ForwardOpen { get; set; }
            public bool FlankOpen { get; set; }
            public List<string> Calls { get; } = new List<string>();
            public List<Vector3> ForwardUnits { get; } = new List<Vector3>();

            public bool TryGetSpawnPositionNearUnits(PlayerId owner, ShipType shipType, IReadOnlyList<Vector3> units,
                Vector3 awayFrom, ShipLandingFacing facing, out Vector3 position, out ForwardSpawnAttempt attempt)
            {
                Calls.Add("forward");
                ForwardUnits.AddRange(units);
                attempt = new ForwardSpawnAttempt { UnitIndex = ForwardOpen ? 0 : -1, Points = 1 };
                position = ForwardOpen ? FORWARD_POINT : default;
                return ForwardOpen;
            }

            public bool TryGetFlankSpawnPosition(PlayerId owner, ShipType shipType, IReadOnlyList<Vector3> units,
                Vector3 enemyCenter, ShipLandingFacing facing, out Vector3 position)
            {
                Calls.Add("flank");
                position = FlankOpen ? FLANK_POINT : default;
                return FlankOpen;
            }

            public float GetHullRadius(ShipType shipType) => 0f;

            // The real heading rule with no hostiles in sight: a point to face, else the identity station heading.
            public Quaternion GetLandingRotation(PlayerId owner, Vector3 position, ShipLandingFacing facing,
                out Vector3? faceAt)
            {
                var spawnFacing = new CenteredSpawnFacing();
                faceAt = facing.TryGetTarget(spawnFacing, owner, position, out Vector3 target) ? (Vector3?)target : null;
                return facing.GetRotation(spawnFacing, owner, position);
            }

            public bool TryGetSpawnPositionNear(PlayerId owner, ShipType shipType, Vector3 target,
                ShipLandingFacing facing, out Vector3 position)
            {
                Calls.Add("near");
                position = NEAR_POINT;
                return true;
            }

            public bool TryGetRearSpawnPosition(PlayerId owner, ShipType shipType, Vector3 anchor,
                PlacementThreatSnapshot threats, bool requireThreatSafety, ShipLandingFacing facing,
                out Vector3 position)
            {
                Calls.Add("rear");
                position = anchor + Vector3.back * 500f;
                return true;
            }

            public bool TryGetRandomSpawnPosition(PlayerId owner, ShipType shipType, ShipLandingFacing facing,
                out Vector3 position) => Fail("random", out position);

            public bool TryGetStationSpawnPosition(PlayerId owner, ShipType shipType, ShipLandingFacing facing,
                out Vector3 position) => Fail("station", out position);

            public bool TryGetDefaultZoneSpawnPosition(PlayerId owner, ShipType shipType, ShipLandingFacing facing,
                out Vector3 position) => Fail("default", out position);

            public void ReserveDefenseLanding(object token, PlayerId owner, ShipType shipType, Vector3 position,
                ShipLandingFacing facing) { }

            public void ReleaseDefenseLanding(object token) { }

            public bool TryGetWideDefenseSpawnPosition(PlayerId owner, ShipType shipType, Vector3 anchor,
                PlacementThreatSnapshot threats, ShipLandingFacing facing, out Vector3 position) =>
                Fail("wide", out position);

            private bool Fail(string call, out Vector3 position)
            {
                Calls.Add(call);
                position = default;
                return false;
            }
        }

        private sealed class RallyAiState : IEnemyAiStateProvider
        {
            public EnemyStrategicState CurrentState => EnemyStrategicState.RetreatValue;
            public int ActiveShipCount => 0;
            public Vector3 Rally { get; set; }

            public bool TryGetReinforcementRally(out Vector3 rally, out bool defendHome)
            {
                rally = Rally;
                defendHome = true;
                return true;
            }

            public void FillDefenseDeploymentThreats(PlacementThreatSnapshot threats) => threats.Clear();
        }

        private sealed class RallyShipSpawnPoints : IShipSpawnPoints
        {
            public bool TryGetSpawnPositionNearUnits(PlayerId owner, ShipType shipType, IReadOnlyList<Vector3> units,
                Vector3 awayFrom, ShipLandingFacing facing, out Vector3 position, out ForwardSpawnAttempt attempt)
            {
                attempt = new ForwardSpawnAttempt { UnitIndex = -1 };
                position = default;
                return false;
            }

            public float GetHullRadius(ShipType shipType) => 0f;

            public Quaternion GetLandingRotation(PlayerId owner, Vector3 position, ShipLandingFacing facing,
                out Vector3? faceAt)
            {
                faceAt = null;
                return Quaternion.identity;
            }

            public List<string> Calls { get; } = new List<string>();
            public bool IsAvailable { get; set; }
            public Vector3 Anchor { get; private set; }
            public PlayerId Owner { get; private set; }

            private bool TryGetDefenseSpawnPosition(PlayerId owner, ShipType shipType, Vector3 anchor,
                PlacementThreatSnapshot threats, out Vector3 position)
            {
                Calls.Add("defense");
                Owner = owner;
                Anchor = anchor;
                position = anchor + Vector3.right;
                return IsAvailable;
            }

            public bool TryGetDefaultZoneSpawnPosition(PlayerId owner, ShipType shipType, ShipLandingFacing facing,
                out Vector3 position)
            {
                Calls.Add("default");
                position = new Vector3(20f, 0f, -700f);
                return true;
            }

            public bool TryGetSpawnPositionNear(PlayerId owner, ShipType shipType, Vector3 target,
                ShipLandingFacing facing, out Vector3 position)
            {
                Calls.Add("near");
                position = default;
                return false;
            }

            public bool TryGetRandomSpawnPosition(PlayerId owner, ShipType shipType, ShipLandingFacing facing,
                out Vector3 position)
            {
                Calls.Add("random");
                position = default;
                return false;
            }

            public bool TryGetStationSpawnPosition(PlayerId owner, ShipType shipType, ShipLandingFacing facing,
                out Vector3 position)
            {
                position = default;
                return false;
            }

            public void ReserveDefenseLanding(object token, PlayerId owner, ShipType shipType, Vector3 position,
                ShipLandingFacing facing) { }
            public void ReleaseDefenseLanding(object token) { }

            private bool TryGetBestDefenseSpawnPosition(PlayerId owner, ShipType shipType, Vector3 anchor,
                PlacementThreatSnapshot threats, out Vector3 position)
            {
                Calls.Add("best");
                position = default;
                return false;
            }

            // Rear rings behave like the station-perimeter searches this fake already records.
            public bool TryGetRearSpawnPosition(PlayerId owner, ShipType shipType, Vector3 anchor,
                PlacementThreatSnapshot threats, bool requireThreatSafety, ShipLandingFacing facing,
                out Vector3 position) =>
                requireThreatSafety
                    ? TryGetDefenseSpawnPosition(owner, shipType, anchor, threats, out position)
                    : TryGetBestDefenseSpawnPosition(owner, shipType, anchor, threats, out position);

            public bool TryGetWideDefenseSpawnPosition(PlayerId owner, ShipType shipType, Vector3 anchor,
                PlacementThreatSnapshot threats, ShipLandingFacing facing, out Vector3 position) =>
                TryGetBestDefenseSpawnPosition(owner, shipType, anchor, threats, out position);
        }

        private sealed class BlockedShipSpawnPoints : IShipSpawnPoints
        {
            public bool TryGetSpawnPositionNearUnits(PlayerId owner, ShipType shipType, IReadOnlyList<Vector3> units,
                Vector3 awayFrom, ShipLandingFacing facing, out Vector3 position, out ForwardSpawnAttempt attempt)
            {
                attempt = new ForwardSpawnAttempt { UnitIndex = -1 };
                position = default;
                return false;
            }

            public float GetHullRadius(ShipType shipType) => 0f;

            public Quaternion GetLandingRotation(PlayerId owner, Vector3 position, ShipLandingFacing facing,
                out Vector3? faceAt)
            {
                faceAt = null;
                return Quaternion.identity;
            }

            public bool IsBlocked { get; set; } = true;
            public int BlockedShipAttempts { get; private set; }

            public bool TryGetRandomSpawnPosition(PlayerId owner, ShipType shipType, ShipLandingFacing facing,
                out Vector3 position)
            {
                position = Vector3.zero;
                if (shipType != ShipType.Venator)
                {
                    return true;
                }

                BlockedShipAttempts++;
                return !IsBlocked;
            }

            public bool TryGetSpawnPositionNear(PlayerId owner, ShipType shipType, Vector3 target,
                ShipLandingFacing facing, out Vector3 position) =>
                TryGetRandomSpawnPosition(owner, shipType, facing, out position);

            public bool TryGetDefaultZoneSpawnPosition(PlayerId owner, ShipType shipType, ShipLandingFacing facing,
                out Vector3 position) =>
                TryGetRandomSpawnPosition(owner, shipType, facing, out position);

            public bool TryGetStationSpawnPosition(PlayerId owner, ShipType shipType, ShipLandingFacing facing,
                out Vector3 position) =>
                TryGetRandomSpawnPosition(owner, shipType, facing, out position);

            public void ReserveDefenseLanding(object token, PlayerId owner, ShipType shipType, Vector3 position,
                ShipLandingFacing facing) { }
            public void ReleaseDefenseLanding(object token) { }

            public bool TryGetRearSpawnPosition(PlayerId owner, ShipType shipType, Vector3 anchor,
                PlacementThreatSnapshot threats, bool requireThreatSafety, ShipLandingFacing facing,
                out Vector3 position) =>
                TryGetRandomSpawnPosition(owner, shipType, facing, out position);

            public bool TryGetWideDefenseSpawnPosition(PlayerId owner, ShipType shipType, Vector3 anchor,
                PlacementThreatSnapshot threats, ShipLandingFacing facing, out Vector3 position) =>
                TryGetRandomSpawnPosition(owner, shipType, facing, out position);
        }

        private sealed class TrackingShipFactory : ShipFactory
        {
            public List<ShipType> Created { get; } = new List<ShipType>();
            public List<Vector3> Positions { get; } = new List<Vector3>();
            public List<Quaternion> Rotations { get; } = new List<Quaternion>();

            public TrackingShipFactory() : base(null, null, null, null, null, null, null, null)
            {
            }

            public override IEntity Create(PlayerId owner, ShipType shipType, Vector3 position, Quaternion rotation)
            {
                Created.Add(shipType);
                Positions.Add(position);
                Rotations.Add(rotation);
                return new TrackedShip(owner);
            }
        }

        /// <summary>A landed ship as the deployment sees it: an entity with a death event.</summary>
        private sealed class TrackedShip : IEntity, IUnitDestroyedFacade
        {
            public TrackedShip(PlayerId owner) => Owner = owner;

            public event Action Destroyed;

            public long Id => 0;
            public IEntityStatus Status => null;
            public PlayerId Owner { get; }

            public void Die() => Destroyed?.Invoke();

            public TFacade GetFacade<TFacade>() where TFacade : IEntityFacade =>
                TryGetFacade(out TFacade facade) ? facade : throw new KeyNotFoundException(typeof(TFacade).Name);

            public bool TryGetFacade<TFacade>(out TFacade facade) where TFacade : IEntityFacade
            {
                if (this is TFacade self)
                {
                    facade = self;
                    return true;
                }
                facade = default;
                return false;
            }
        }

        private sealed class UnavailableStructurePlacement : IEnemyStructurePlacementService
        {
            public bool IsRecovering { get; set; }
            /// <summary>Placement attempts that found no point.</summary>
            public int DeferredCount { get; private set; }
            public bool TryGetPosition(out Vector3 position)
            {
                position = default;
                return false;
            }

            public bool TryGetScoutTarget(out Vector3 position)
            {
                position = default;
                return false;
            }

            public void RecordPlacement(string request, Vector3 position) { }
            public void RecordDeferred(string request, float refund) => DeferredCount++;
            public void RecordStationBuilt(Vector3 position) { }

            public void RecordDestroyedPosition(Vector3 position)
            {
            }

            public void Reset()
            {
            }
        }

        private sealed class TrackingStructurePlacement : IEnemyStructurePlacementService
        {
            public bool IsRecovering => false;
            public int ResetCount { get; private set; }

            public bool TryGetPosition(out Vector3 position)
            {
                position = default;
                return false;
            }

            public bool TryGetScoutTarget(out Vector3 position)
            {
                position = default;
                return false;
            }

            public void RecordPlacement(string request, Vector3 position) { }
            public void RecordDeferred(string request, float refund) { }
            public void RecordStationBuilt(Vector3 position) { }

            public void RecordDestroyedPosition(Vector3 position)
            {
            }

            public void Reset()
            {
                ResetCount++;
            }
        }

        private sealed class OperationalProductionAccess : IProductionAccess
        {
            public PlayerId ProductionHost { get; set; } = TestPlayers.Enemy;

            public bool CanProduce { get; set; } = true;
            public bool? HasHostBaseOverride { get; set; }
            public bool HasHostBase => HasHostBaseOverride ?? CanProduce;

            // No station entity in these fixtures: ship deployment skips the rear-of-station search.
            public bool TryGetProductionBase(out IEntity station)
            {
                station = null;
                return false;
            }
        }

        private sealed class TrackingEconomyProvider : IEconomyProvider
        {
            public void AddMoney(float amount) { }

            public int RemoveCount { get; private set; }

            public void AddProvider(IIncomeProvider incomeProvider)
            {
            }

            public void RemoveProvider(IIncomeProvider incomeProvider)
            {
                RemoveCount++;
            }

            public void RecalculateIncome(IIncomeProvider incomeProvider)
            {
            }
        }

        private sealed class TrackingWallet : IWallet
        {
            public int RefundCount { get; private set; }
            public int SpendCount { get; private set; }
            public UnitRequest LastRefunded { get; private set; }

            public bool TrySpend(UnitRequest unitRequest)
            {
                SpendCount++;
                return true;
            }

            public void Refund(UnitRequest unitRequest)
            {
                RefundCount++;
                LastRefunded = unitRequest;
            }
        }
    }
}
