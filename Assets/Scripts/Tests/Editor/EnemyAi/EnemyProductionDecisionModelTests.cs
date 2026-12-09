using System;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Squadrons;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using IShipEntity = EmpireAtWar.Battle.Entities.Ships.IShipEntity;

namespace EmpireAtWar.Tests.Editor
{
    [Category("EnemyAi")]
    public sealed class EnemyProductionDecisionModelTests
    {
        /// <summary>A capture fleet needs quick ships (<see cref="IEnemyAiStateProvider.NeedsQuickShips"/>).</summary>
        private const bool CAPTURE_NEEDS_QUICK_SHIPS = true;

        [TestCase(true, EnemyProductionCategory.Ship)]
        [TestCase(false, EnemyProductionCategory.None)]
        public void CriticalStation_OnlyBuysCombatUnitsThatCanArrive(bool canBuildShip, EnemyProductionCategory expected)
        {
            EnemyProductionSnapshot snapshot = Snapshot(
                mines: 5, ships: 10, shipsOrdered: 100, level: 5, critical: true, canBuildShip: canBuildShip);

            Assert.That(new EnemyProductionDecisionModel().Evaluate(snapshot), Is.EqualTo(expected));
        }

        [TestCase(0, true, false, EnemyProductionCategory.Mining)]
        [TestCase(4, true, true, EnemyProductionCategory.Mining)]
        [TestCase(4, false, false, EnemyProductionCategory.None)]
        public void BelowMiningTarget_BuysOrSavesForMinersBeforeOtherWork(int mines, bool affordable,
            bool critical, EnemyProductionCategory expected)
        {
            EnemyProductionSnapshot snapshot = Snapshot(mines: mines, level: 1, ships: 0, shipsOrdered: 0,
                canBuildMining: affordable, critical: critical);

            Assert.That(new EnemyProductionDecisionModel().Evaluate(snapshot), Is.EqualTo(expected));
        }

        [TestCase(true, EnemyProductionCategory.Level)]
        [TestCase(false, EnemyProductionCategory.None)]
        public void OpeningLevel_BuysOrSavesForUpgrade(bool upgradeAffordable, EnemyProductionCategory expected)
        {
            EnemyProductionSnapshot snapshot = Snapshot(level: 1, ships: 0, shipsOrdered: 0,
                canLevelUp: upgradeAffordable);

            Assert.That(new EnemyProductionDecisionModel().Evaluate(snapshot), Is.EqualTo(expected));
        }

        [Test]
        public void MiningResearch_TakesPriorityOverMinersAndUnlockedLevel()
        {
            EnemyProductionSnapshot snapshot = Snapshot(level: 1, mines: 0, ships: 0, miningResearch: true);

            Assert.That(new EnemyProductionDecisionModel().Evaluate(snapshot), Is.EqualTo(EnemyProductionCategory.Research));
        }

        [Test]
        public void OpeningWithoutCorvette_TakesLevelTwoAsSoonAsAffordable()
        {
            EnemyProductionSnapshot snapshot = Snapshot(level: 1, ships: 0, shipsOrdered: 0, canOrderShips: false);

            Assert.That(new EnemyProductionDecisionModel().Evaluate(snapshot), Is.EqualTo(EnemyProductionCategory.Level));
        }

        [Test]
        public void OpeningUpgradeInProgress_BuysSquadrons()
        {
            EnemyProductionSnapshot snapshot = Snapshot(level: 1, ships: 1, shipsOrdered: 1,
                hasLevelOption: false, canOrderShips: false);

            Assert.That(new EnemyProductionDecisionModel().Evaluate(snapshot), Is.EqualTo(EnemyProductionCategory.Ship));
        }

        [TestCase(0, true)]
        [TestCase(2, true)]
        [TestCase(3, false)]
        public void NeedsMinimumFleet_UntilThreeShips(int shipCount, bool expected)
        {
            Assert.That(new EnemyProductionDecisionModel().NeedsMinimumFleet(shipCount), Is.EqualTo(expected));
        }

        [Test]
        public void DepletedFleet_RebuildsWhenEconomicFloorIsMetAndNoUpgradeDue()
        {
            EnemyProductionSnapshot snapshot = Snapshot(ships: 2, shipsOrdered: 2,
                fleetDefendsBase: true, incomeResearch: true, platforms: 0);

            Assert.That(new EnemyProductionDecisionModel().Evaluate(snapshot), Is.EqualTo(EnemyProductionCategory.Ship));
        }

        // P6 (user 2026-11-23): at the unit cap money is held only while fighting, and only for what one loss makes room for.
        [Test]
        public void ShipReserve_AtTheCapOnlyWhileFighting_AndNeverAboveTheChoice()
        {
            const float CHOICE = 3000f;
            const float REPLACEMENT = 1200f;

            Assert.That(EnemyPurchaseMath.SelectShipReserve(CHOICE, true, false, 0f), Is.EqualTo(CHOICE),
                "A ship that fits keeps its whole price.");
            Assert.That(EnemyPurchaseMath.SelectShipReserve(CHOICE, false, false, REPLACEMENT), Is.Zero,
                "A quiet fleet at the cap lets satellites spend.");
            Assert.That(EnemyPurchaseMath.SelectShipReserve(CHOICE, false, true, REPLACEMENT),
                Is.EqualTo(REPLACEMENT), "A fighting fleet at the cap keeps one replacement paid.");
            Assert.That(EnemyPurchaseMath.SelectShipReserve(REPLACEMENT, false, true, CHOICE),
                Is.EqualTo(REPLACEMENT), "Never more than the chosen ship.");
        }

        [TestCase(4, 0, 4, true)]
        [TestCase(5, 0, 4, false)]
        [TestCase(5, 1, 4, true)]
        [TestCase(1, 0, 0, false)]
        public void FitsAfterOneLoss_FreeCapacityPlusTheLargestOwnShip(int capacity, int free, int largestOwn,
            bool expected)
        {
            Assert.That(EnemyPurchaseMath.FitsAfterOneLoss(capacity, free, largestOwn), Is.EqualTo(expected));
        }

        // P2: ship orders never drop when ships die, so a wiped fleet must not wait for a due level.
        [Test]
        public void WipedFleet_RebuildsBeforeALevelDueByOrders()
        {
            var model = new EnemyProductionDecisionModel();
            EnemyProductionSnapshot wiped = Snapshot(ships: 0, shipsOrdered: 10, canLevelUp: true);
            EnemyProductionSnapshot standing = Snapshot(ships: 10, shipsOrdered: 10, canLevelUp: true);

            Assert.That(model.NeedsMinimumFleet(wiped.ShipCount), Is.True);
            Assert.That(model.IsLevelDue(wiped), Is.False);
            Assert.That(model.Evaluate(wiped), Is.EqualTo(EnemyProductionCategory.Ship));
            Assert.That(model.IsLevelDue(standing), Is.True, "A standing fleet still upgrades once enough ships were ordered.");
        }

        [Test]
        public void DepletedFleet_SavesForSelectedShip()
        {
            EnemyProductionSnapshot snapshot = Snapshot(ships: 1, canBuildShip: false, platforms: 0,
                incomeResearch: true);

            Assert.That(new EnemyProductionDecisionModel().Evaluate(snapshot), Is.EqualTo(EnemyProductionCategory.None));
        }

        [TestCase(true, EnemyProductionCategory.Level)]
        [TestCase(false, EnemyProductionCategory.None)]
        public void DueLevel_IsBoughtOrSavedForBeforeOptionalUnits(bool canLevelUp, EnemyProductionCategory expected)
        {
            EnemyProductionSnapshot snapshot = Snapshot(shipsOrdered: 2, canLevelUp: canLevelUp,
                incomeResearch: true, combatResearch: true, platforms: 0);

            Assert.That(new EnemyProductionDecisionModel().Evaluate(snapshot), Is.EqualTo(expected));
        }

        [TestCase(false, false, EnemyProductionCategory.None)]
        [TestCase(true, true, EnemyProductionCategory.Ship)]
        public void ChosenShipUnaffordable_WaitsUnlessCriticalAndAffordable(bool critical, bool canBuildShip,
            EnemyProductionCategory expected)
        {
            EnemyProductionSnapshot snapshot = Snapshot(ships: 4, shipsOrdered: 1, level: 2,
                hasLevelOption: false, canLevelUp: false, canBuildDefense: false,
                hasShipOption: true, canBuildShip: canBuildShip, critical: critical);

            Assert.That(new EnemyProductionDecisionModel().Evaluate(snapshot), Is.EqualTo(expected));
        }

        [TestCase(true, false, false, EnemyProductionCategory.Research)]
        [TestCase(false, true, false, EnemyProductionCategory.Defense)]
        [TestCase(false, false, true, EnemyProductionCategory.Research)]
        [TestCase(false, false, false, EnemyProductionCategory.Ship)]
        public void StableFleet_UsesSharedTechnologyAndDefensePriorities(bool incomeResearch, bool missingDefense,
            bool combatResearch, EnemyProductionCategory expected)
        {
            EnemyProductionSnapshot snapshot = Snapshot(incomeResearch: incomeResearch,
                combatResearch: combatResearch, platforms: missingDefense ? 0 : 1);

            Assert.That(new EnemyProductionDecisionModel().Evaluate(snapshot), Is.EqualTo(expected));
        }

        [Test]
        public void NoShipOptionAndNothingElseAffordable_ResearchesCombat()
        {
            EnemyProductionSnapshot snapshot = Snapshot(hasShipOption: false, canBuildShip: false,
                hasLevelOption: false, canLevelUp: false, canBuildDefense: false, combatResearch: true);

            Assert.That(new EnemyProductionDecisionModel().Evaluate(snapshot), Is.EqualTo(EnemyProductionCategory.Research));
        }

        [Test]
        public void CaptureFleet_BalancesQuickShipsWithSlowerReinforcements()
        {
            EnemyProductionDecisionModel model = new EnemyProductionDecisionModel();
            float firstLight = model.CalculateShipPriority(
                CAPTURE_NEEDS_QUICK_SHIPS,3, 0, 5, 2);
            float firstMedium = model.CalculateShipPriority(
                CAPTURE_NEEDS_QUICK_SHIPS,3, 0, 10, 4);
            float firstHeavy = model.CalculateShipPriority(
                CAPTURE_NEEDS_QUICK_SHIPS,3, 0, 25, 6);
            float sixthLight = model.CalculateShipPriority(
                CAPTURE_NEEDS_QUICK_SHIPS,7, 5, 5, 2);
            float thirdMedium = model.CalculateShipPriority(
                CAPTURE_NEEDS_QUICK_SHIPS,7, 2, 10, 4);

            Assert.That(firstLight, Is.LessThan(firstMedium));
            Assert.That(firstMedium, Is.LessThan(firstHeavy));
            Assert.That(firstHeavy, Is.LessThan(sixthLight));
            Assert.That(firstHeavy, Is.LessThan(thirdMedium));
        }

        [Test]
        public void CaptureFleet_DoesNotPreferAQuickShipThatFightsPoorlyForItsPrice()
        {
            EnemyProductionDecisionModel model = new EnemyProductionDecisionModel();
            // A transport builds faster than a frigate but delivers a third of its value per credit.
            float transport = model.CalculateShipPriority(
                CAPTURE_NEEDS_QUICK_SHIPS,3, 0, 20, 1, combatValuePerCredit: 0.1f);
            float frigate = model.CalculateShipPriority(
                CAPTURE_NEEDS_QUICK_SHIPS,3, 0, 30, 3, combatValuePerCredit: 0.3f);

            Assert.That(frigate, Is.LessThan(transport));
        }

        // 2026-12-01: no flagship shortcut. A scarce big ship ranks by the balance like any other; the fleet plan's
        // SuperHeavy job buys dreadnoughts. A ship that does not fit still ranks after the same ship fitting (W46).
        [Test]
        public void ScarceBigShip_HasNoShortcut_AndRanksAfterItselfWhenItDoesNotFit()
        {
            EnemyProductionDecisionModel model = new EnemyProductionDecisionModel();
            float light = model.CalculateShipPriority(CAPTURE_NEEDS_QUICK_SHIPS,3, 0, 5, 1);
            float scarceBig = model.CalculateShipPriority(CAPTURE_NEEDS_QUICK_SHIPS,3, 0, 90, 5);
            float scarceBigNoFit = model.CalculateShipPriority(CAPTURE_NEEDS_QUICK_SHIPS,3, 0, 90, 5,
                fitsCapacity: false);

            Assert.That(scarceBig, Is.GreaterThan(light));
            Assert.That(scarceBigNoFit, Is.GreaterThan(scarceBig));
        }

        private static EnemyProductionSnapshot Snapshot(
            bool fleetDefendsBase = false,
            int mines = 5, int ships = 3, int shipsOrdered = 1, int platforms = 1, int level = 2,
            bool hasShipOption = true, bool canBuildShip = true, bool canBuildMining = true,
            bool hasLevelOption = true, bool canLevelUp = true, bool canBuildDefense = true,
            bool incomeResearch = false, bool combatResearch = false, bool canOrderShips = true,
            bool critical = false, bool miningResearch = false) =>
            new EnemyProductionSnapshot(fleetDefendsBase, mines, ships, shipsOrdered, platforms, level, 5, 1,
                hasMiningOption: true, hasShipOption: hasShipOption, canBuildShip: canBuildShip,
                canBuildMining: canBuildMining, canBuildDefense: canBuildDefense, hasLevelUpOption: hasLevelOption,
                canLevelUp: canLevelUp, canResearchIncome: incomeResearch, canResearchCombat: combatResearch,
                canOrderShips: canOrderShips, isStationCritical: critical, canResearchPriorityIncome: miningResearch);
    }

    [Category("EnemyAi")]
    public sealed class EnemyProductionStrategyTests
    {
        private const string SHARED_FACTION_DATA_PATH = "Assets/Settings/Data/Factions/Shared/";

        private const BindingFlags PRIVATE_INSTANCE =
            BindingFlags.Instance | BindingFlags.NonPublic;

        private const int MAX_UNIT_CAPACITY = 60;
        /// <summary>Longer than any production interval: one scheduler step runs one evaluation.</summary>
        private const float TICK_SECONDS = 10f;

        [TestCase(EnemyAiDifficulty.Easy)]
        [TestCase(EnemyAiDifficulty.Medium)]
        [TestCase(EnemyAiDifficulty.Hard)]
        [TestCase(EnemyAiDifficulty.UltraHard)]
        public void Opening_BuysMinersAndEarlyResearchThenContinuesProductionDuringUpgrade(EnemyAiDifficulty difficulty)
        {
            var reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.PatrolFrigate, ShipType.C9979);
            var clock = new BattleClock(null);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                var unitLimits = new EnemyUnitLimitModel();
                var research = new FactionResearchModel(CreateRoster(definition));
                var entities = new EntityLocator();
                var catalog = UniformValueCatalog(definition, ShipClass.Corvette);
                var purchases = new RecordingPurchaseProcessor();
                SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), MAX_UNIT_CAPACITY);
                var scheduler = new EnemyAiScheduler(new ReplayNotifier<BattleState>(BattleState.Running));
                scheduler.Initialize();
                var strategy = new EnemyProductionStrategy(
                    factionModel: factionModel,
                    research: research,
                    purchaseProcessor: purchases,
                    requestFactory: new UnitRequestFactory(),
                    economyModel: new EconomyModelStub(10000f),
                    stateProvider: new StateProviderStub(),
                    decisionModel: new EnemyProductionDecisionModel(),
                    unitLimitModel: unitLimits,
                    reinforcementData: reinforcementData,
                    enemyStructurePlacementService: new StructurePlacementServiceStub(),
                    productionAccess: new OperationalProductionAccess(),
                    forceBuilder: new ForceCompositionBuilder(entities, catalog, new AiWorldSnapshot(entities)),
                    profileCatalog: catalog,
                    counterModel: null,
                    intelRegistry: new TeamIntelRegistry(),
                    owner: TestPlayers.CreateDuel(difficulty).Get(TestPlayers.Enemy),
                    stationPressure: new EnemyStationPressureTracker(),
                    scheduler: scheduler,
                    squadrons: new NoPatrolSquadronCommander(),
                    secondStation: new SecondStationLevelModel(),
                    fleetPlan: NoFleetPlan(),
                    incomeRate: new IncomeRateStub());

                strategy.Start();
                Assert.That(strategy.OpeningMiningPending, Is.True);
                scheduler.Step(10f);
                Assert.That(purchases.LastRequest, Is.TypeOf<ResearchUnitRequest>());
                var miningResearch = (ResearchUnitRequest)purchases.LastRequest;
                Assert.That(miningResearch.Key, Is.EqualTo(ResearchType.IncreasedProduction));
                Assert.That(miningResearch.Tier, Is.EqualTo(1));
                research.Complete(ResearchType.IncreasedProduction);
                int miningLimit = factionModel.MiningFactions.First().Value.MaxCount;
                for (int i = 0; i < miningLimit; i++)
                {
                    scheduler.Step(10f);
                    Assert.That(purchases.LastRequest, Is.TypeOf<MiningFacilityUnitRequest>());
                    UnitRequest request = purchases.LastRequest;
                    unitLimits.Adopt(UnitLimitKey.From(request), request.FactionData.UnitCapacity);
                }
                Assert.That(strategy.OpeningMiningPending, Is.False);

                scheduler.Step(10f);
                Assert.That(purchases.LastRequest, Is.TypeOf<LevelUnitRequest>());
                Assert.That(((LevelUnitRequest)purchases.LastRequest).Key, Is.EqualTo(1));

                purchases.IsUpgradingStation = true;
                strategy.PriorityConstructionPending = true;
                for (int i = 0; i < 3; i++)
                {
                    scheduler.Step(10f);
                    Assert.That(purchases.LastRequest, Is.TypeOf<SquadronUnitRequest>());
                    UnitRequest request = purchases.LastRequest;
                    unitLimits.Adopt(UnitLimitKey.From(request), request.FactionData.UnitCapacity);
                }

                // Wings capture the opening: no corvette in the first 30 s.
                scheduler.Step(10f);
                Assert.That(purchases.Purchases.OfType<ShipUnitRequest>(), Is.Empty);
                // Before the first ship the wings stop at the opening cap, however long ships stay locked.
                strategy.PriorityConstructionPending = false;
                for (int i = 0; i < 8; i++)
                {
                    int before = purchases.Purchases.Count;
                    scheduler.Step(10f);
                    if (purchases.Purchases.Count > before && purchases.LastRequest is SquadronUnitRequest wing)
                    {
                        unitLimits.Adopt(UnitLimitKey.From(wing), wing.FactionData.UnitCapacity);
                    }
                }
                int openingCap = EnemyWingPricing.HasCheapFighterWing(factionModel.SquadronFactionData, catalog)
                    ? EnemyWingPricing.CHEAP_OPENING_WING_CAP : EnemyWingPricing.OPENING_WING_CAP;
                Assert.That(purchases.Purchases.OfType<SquadronUnitRequest>().Count(), Is.LessThanOrEqualTo(openingCap));
                Assert.That(purchases.Purchases.OfType<ShipUnitRequest>(), Is.Empty);
                strategy.PriorityConstructionPending = true;
                // Satellites and mines on captured sites are paid before any ship.
                clock.Restore(EnemyProductionStrategy.OPENING_NO_CORVETTE_SECONDS);
                scheduler.Step(10f);
                Assert.That(purchases.Purchases.OfType<ShipUnitRequest>(), Is.Empty);

                strategy.PriorityConstructionPending = false;
                scheduler.Step(10f);
                Assert.That(purchases.LastRequest, Is.TypeOf<ShipUnitRequest>());
                unitLimits.RecordShipOrder();
                scheduler.Step(10f);
                Assert.That(purchases.LastRequest, Is.TypeOf<ShipUnitRequest>());
                Assert.That(purchases.Purchases.OfType<ShipUnitRequest>().Count(), Is.EqualTo(2));

                purchases.IsUpgradingStation = false;
                research.TryGetNextTier(ResearchType.IncreasedProduction, out ResearchTierData productionTier);
                factionModel.CurrentLevel = productionTier.FactionData.AvailableLevel;
                scheduler.Step(10f);
                Assert.That(purchases.LastRequest, Is.TypeOf<ResearchUnitRequest>());
                // Station income may unlock at the same level and outranks production.
                var incomeResearch = (ResearchUnitRequest)purchases.LastRequest;
                Assert.That(incomeResearch.Key,
                    Is.EqualTo(ResearchType.IncreasedProduction).Or.EqualTo(ResearchType.IncreasedStationIncome));
                Assert.That(incomeResearch.Tier, Is.EqualTo(research.GetCompletedTiers(incomeResearch.Key) + 1));
            }
            finally
            {
                clock.Restore(0f);
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        [TestCase(
            EnemyAiDifficulty.Easy,
            ShipType.Arquitens,
            ShipType.Venator)]
        [TestCase(
            EnemyAiDifficulty.Medium,
            ShipType.Arquitens,
            ShipType.Venator)]
        [TestCase(
            EnemyAiDifficulty.Hard,
            ShipType.Venator,
            ShipType.Arquitens)]
        [TestCase(
            EnemyAiDifficulty.UltraHard,
            ShipType.Venator,
            ShipType.Arquitens)]
        public void PreferredShipAtLimit_SelectsAnotherAvailableShip(
            EnemyAiDifficulty difficulty,
            ShipType preferredShip,
            ShipType expectedShip)
        {
            ReinforcementData reinforcementData =
                ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition =
                CopyDefinition(FactionType.Republic, ShipType.Arquitens, ShipType.Venator);
            // Both ships sit inside the tier span (the station's level and one below).
            SetBackingField(definition.Ships[ShipType.Arquitens], nameof(FactionData.AvailableLevel), 4);
            SetBackingField(definition.Ships[ShipType.Venator], nameof(FactionData.AvailableLevel), 5);

            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 5;
                SetBackingField(
                    reinforcementData,
                    nameof(ReinforcementData.MaxUnitCapacity),
                    MAX_UNIT_CAPACITY);
                PlayerSlot owner = TestPlayers.CreateDuel(difficulty).Get(TestPlayers.Enemy);

                EnemyUnitLimitModel unitLimitModel = new EnemyUnitLimitModel();
                ReserveEconomicFloor(factionModel, unitLimitModel, factionModel.MiningFactions.First().Value.MaxCount);
                ReserveDefensePlatform(factionModel, unitLimitModel);
                ReserveCaptureWings(factionModel, unitLimitModel);

                FactionData preferredData =
                    factionModel.ShipFactionData[preferredShip];
                // D6: the only human per-type limit on a ship is a hero, which exists once while queued or alive.
                typeof(FactionData).GetField("isHero", PRIVATE_INSTANCE).SetValue(preferredData, true);
                Assert.That(
                    unitLimitModel.TryReserve(new ShipUnitRequest(preferredData, preferredShip), MAX_UNIT_CAPACITY),
                    Is.True);

                RecordingPurchaseProcessor purchaseProcessor =
                    new RecordingPurchaseProcessor();
                var entities = new EntityLocator();
                var scheduler = new EnemyAiScheduler(new ReplayNotifier<BattleState>(BattleState.Running));
                scheduler.Initialize();
                EnemyProductionStrategy strategy = new EnemyProductionStrategy(
                    factionModel: factionModel,
                    research: CreateCompletedResearch(definition),
                    purchaseProcessor: purchaseProcessor,
                    requestFactory: new UnitRequestFactory(),
                    economyModel: new EconomyModelStub(10000f),
                    stateProvider: new StateProviderStub(),
                    decisionModel: new EnemyProductionDecisionModel(),
                    unitLimitModel: unitLimitModel,
                    reinforcementData: reinforcementData,
                    enemyStructurePlacementService: new StructurePlacementServiceStub(),
                    productionAccess: new OperationalProductionAccess(),
                    // No hostile units exist, so the size-based selection runs; every ship rates the same per credit.
                    forceBuilder: new ForceCompositionBuilder(entities,
                        new UnitCombatProfileCatalog(null, null, null, null), new AiWorldSnapshot(entities)),
                    profileCatalog: UniformValueCatalog(definition),
                    counterModel: new EnemyCounterProductionModel(new NeutralShipClassMatchups()),
                    intelRegistry: new TeamIntelRegistry(),
                    owner: owner, stationPressure: new EnemyStationPressureTracker(),
                    scheduler: scheduler,
                    squadrons: new NoPatrolSquadronCommander(),
                    secondStation: new SecondStationLevelModel(),
                    fleetPlan: NoFleetPlan(),
                    incomeRate: new IncomeRateStub());

                strategy.Start();
                strategy.Tick(0f);
                scheduler.Step(0f);

                Assert.That(
                    purchaseProcessor.LastRequest,
                    Is.TypeOf<ShipUnitRequest>());
                Assert.That(
                    ((ShipUnitRequest)purchaseProcessor.LastRequest).Key,
                    Is.EqualTo(expectedShip));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        [TestCase(5000f, ShipType.Recusant, false)]
        [TestCase(1500f, null, false)]
        [TestCase(0f, null, false)]
        // Round 6 (G4): a one-ship fleet buys the best ship that fits and is paid for now instead of saving.
        [TestCase(5000f, ShipType.Munificent, true)]
        public void UltraHardRebuild_BuysTheBestShipItCanPayNowAndRechecksLosses(
            float money,
            ShipType? expectedShip,
            bool capacityBlocked)
        {
            ReinforcementData reinforcementData =
                ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition =
                CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            SetBackingField(definition.Ships[ShipType.Munificent], nameof(FactionData.BuildTime), 20);
            SetBackingField(definition.Ships[ShipType.Recusant], nameof(FactionData.BuildTime), 30);
            // Both ships sit inside the tier span (the station's level and one below).
            SetBackingField(definition.Ships[ShipType.Munificent], nameof(FactionData.AvailableLevel), 4);
            SetBackingField(definition.Ships[ShipType.Recusant], nameof(FactionData.AvailableLevel), 5);

            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 5;
                SetBackingField(
                    reinforcementData,
                    nameof(ReinforcementData.MaxUnitCapacity),
                    MAX_UNIT_CAPACITY);
                PlayerSlot owner = TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard).Get(TestPlayers.Enemy);

                EnemyUnitLimitModel unitLimitModel = new EnemyUnitLimitModel();
                ReserveEconomicFloor(factionModel, unitLimitModel, factionModel.MiningFactions.First().Value.MaxCount);
                ReserveDefensePlatform(factionModel, unitLimitModel);
                ReserveCaptureWings(factionModel, unitLimitModel);
                FactionData existingShipData =
                    factionModel.ShipFactionData[ShipType.Munificent];
                Assert.That(
                    unitLimitModel.TryReserve(
                        GetUnitId<ShipUnitRequest>(ShipType.Munificent.ToString()),
                        existingShipData.MaxCount,
                        existingShipData.UnitCapacity,
                        MAX_UNIT_CAPACITY),
                    Is.True);

                RecordingPurchaseProcessor purchaseProcessor =
                    new RecordingPurchaseProcessor();
                var entities = new EntityLocator();
                var scheduler = new EnemyAiScheduler(new ReplayNotifier<BattleState>(BattleState.Running));
                scheduler.Initialize();
                EnemyProductionStrategy strategy = new EnemyProductionStrategy(
                    factionModel: factionModel,
                    // All research is done so only the ship rebuild competes for money.
                    research: CreateCompletedResearch(definition),
                    purchaseProcessor: purchaseProcessor,
                    requestFactory: new UnitRequestFactory(),
                    economyModel: new EconomyModelStub(money),
                    stateProvider: new StateProviderStub(),
                    decisionModel: new EnemyProductionDecisionModel(),
                    unitLimitModel: unitLimitModel,
                    reinforcementData: reinforcementData,
                    enemyStructurePlacementService: new StructurePlacementServiceStub(),
                    productionAccess: new OperationalProductionAccess(),
                    // No hostile units exist, so the size-based selection runs; every ship rates the same per credit.
                    forceBuilder: new ForceCompositionBuilder(entities,
                        new UnitCombatProfileCatalog(null, null, null, null), new AiWorldSnapshot(entities)),
                    profileCatalog: UniformValueCatalog(definition),
                    counterModel: new EnemyCounterProductionModel(new NeutralShipClassMatchups()),
                    intelRegistry: new TeamIntelRegistry(),
                    owner: owner, stationPressure: new EnemyStationPressureTracker(),
                    scheduler: scheduler,
                    squadrons: new NoPatrolSquadronCommander(),
                    secondStation: new SecondStationLevelModel(),
                    fleetPlan: NoFleetPlan(),
                    incomeRate: new IncomeRateStub());

                UnitLimitKey capacityHolder = GetUnitId<ShipUnitRequest>("capacity-holder");
                // Fills the purchase capacity (fleet cap plus held reserve) up to room for one more Munificent.
                int heldCapacity = EnemyPurchaseMath.GetPurchaseCapacityLimit(MAX_UNIT_CAPACITY) -
                    unitLimitModel.CurrentUnitCapacity - existingShipData.UnitCapacity;
                if (capacityBlocked)
                {
                    Assert.That(factionModel.ShipFactionData[ShipType.Recusant].UnitCapacity,
                        Is.GreaterThan(existingShipData.UnitCapacity));
                    unitLimitModel.Adopt(capacityHolder, heldCapacity);
                }

                strategy.Start();
                strategy.Tick(0f);
                scheduler.Step(0f);

                if (expectedShip.HasValue)
                {
                    Assert.That(
                        purchaseProcessor.LastRequest,
                        Is.TypeOf<ShipUnitRequest>());
                    Assert.That(
                        ((ShipUnitRequest)purchaseProcessor.LastRequest).Key,
                        Is.EqualTo(expectedShip.Value));
                    // The larger priority ship does not fit; the smaller one that fits is bought, not waited out.
                    if (capacityBlocked)
                    {
                        return;
                    }

                    strategy.Tick(0f);
                    scheduler.Step(0f);
                    Assert.That(purchaseProcessor.RequestCount, Is.EqualTo(1));

                    unitLimitModel.Release(
                        GetUnitId<ShipUnitRequest>(ShipType.Munificent.ToString()),
                        existingShipData.UnitCapacity);
                    strategy.Tick(0f);
                    scheduler.Step(0f);

                    Assert.That(purchaseProcessor.RequestCount, Is.EqualTo(2));
                    Assert.That(
                        ((ShipUnitRequest)purchaseProcessor.LastRequest).Key,
                        Is.EqualTo(ShipType.Munificent));
                }
                else
                {
                    Assert.That(purchaseProcessor.LastRequest, Is.Null);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // User rule 2026-12-06: the AI saves for a ship it cannot pay unless something precious (here a held zone) is
        // attacked; then it buys what it can pay now. Fleet size no longer decides (was: only a fleet of 10+ saves).
        [TestCase(true, 4, true)]
        [TestCase(false, 4, false)]
        // Tier span: two levels below the station, the paid-for Munificent is no longer bought.
        [TestCase(true, 3, false)]
        public void UnaffordablePreferredShip_IsSavedForUnlessAHeldZoneIsAttacked(bool zoneUnderAttack,
            int cheapShipLevel, bool buysNow)
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition =
                CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            SetBackingField(definition.Ships[ShipType.Munificent], nameof(FactionData.BuildTime), 20);
            SetBackingField(definition.Ships[ShipType.Recusant], nameof(FactionData.BuildTime), 30);
            SetBackingField(definition.Ships[ShipType.Munificent], nameof(FactionData.Price), 3000);
            SetBackingField(definition.Ships[ShipType.Recusant], nameof(FactionData.Price), 4000);
            SetBackingField(definition.Ships[ShipType.Munificent], nameof(FactionData.AvailableLevel), cheapShipLevel);
            SetBackingField(definition.Ships[ShipType.Recusant], nameof(FactionData.AvailableLevel), 5);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 5;
                // Room for the whole fleet, so only money decides.
                SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), 1000);
                var limits = new EnemyUnitLimitModel();
                ReserveEconomicFloor(factionModel, limits, factionModel.MiningFactions.First().Value.MaxCount);
                ReserveDefensePlatform(factionModel, limits);
                ReserveCaptureWings(factionModel, limits);
                // A small fleet: its size no longer decides, only what is attacked.
                FactionData munificent = factionModel.ShipFactionData[ShipType.Munificent];
                limits.Adopt(GetUnitId<ShipUnitRequest>(ShipType.Munificent.ToString()), munificent.UnitCapacity);

                var purchases = new RecordingPurchaseProcessor();
                var entities = new EntityLocator();
                var scheduler = new EnemyAiScheduler(new ReplayNotifier<BattleState>(BattleState.Running));
                scheduler.Initialize();
                var strategy = new EnemyProductionStrategy(
                    factionModel: factionModel,
                    research: CreateCompletedResearch(definition),
                    purchaseProcessor: purchases,
                    requestFactory: new UnitRequestFactory(),
                    // The Recusant (preferred: fewer copies) is out of reach; the Munificent is paid for.
                    economyModel: new EconomyModelStub(3500f),
                    stateProvider: new StateProviderStub { HoldsZoneUnderAttack = zoneUnderAttack },
                    decisionModel: new EnemyProductionDecisionModel(),
                    unitLimitModel: limits,
                    reinforcementData: reinforcementData,
                    enemyStructurePlacementService: new StructurePlacementServiceStub(),
                    productionAccess: new OperationalProductionAccess(),
                    forceBuilder: new ForceCompositionBuilder(entities,
                        new UnitCombatProfileCatalog(null, null, null, null), new AiWorldSnapshot(entities)),
                    profileCatalog: UniformValueCatalog(definition),
                    counterModel: new EnemyCounterProductionModel(new NeutralShipClassMatchups()),
                    intelRegistry: new TeamIntelRegistry(),
                    owner: TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard).Get(TestPlayers.Enemy),
                    stationPressure: new EnemyStationPressureTracker(),
                    scheduler: scheduler,
                    squadrons: new NoPatrolSquadronCommander(),
                    secondStation: new SecondStationLevelModel(),
                    fleetPlan: NoFleetPlan(),
                    incomeRate: new IncomeRateStub());

                strategy.Start();
                strategy.Tick(0f);
                scheduler.Step(0f);

                if (buysNow)
                {
                    Assert.That(purchases.LastRequest, Is.TypeOf<ShipUnitRequest>());
                    Assert.That(((ShipUnitRequest)purchases.LastRequest).Key, Is.EqualTo(ShipType.Munificent));
                }
                else
                {
                    Assert.That(purchases.Purchases.OfType<ShipUnitRequest>(), Is.Empty);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // W46: the preferred ship does not fit the free capacity; money for it and a fitting ship buys the fitting ship
        // now (saving continues), less money keeps saving.
        [TestCase(true)]
        [TestCase(false)]
        public void ChoiceThatDoesNotFit_BuysTheFittingShipOnlyWhenMoneyCoversBoth(bool moneyForBoth)
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition =
                CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            FactionData small = definition.Ships[ShipType.Munificent];
            FactionData big = definition.Ships[ShipType.Recusant];
            SetBackingField(small, nameof(FactionData.BuildTime), 20);
            SetBackingField(big, nameof(FactionData.BuildTime), 30);
            SetBackingField(small, nameof(FactionData.Price), 3000);
            SetBackingField(big, nameof(FactionData.Price), 4000);
            SetBackingField(small, nameof(FactionData.UnitCapacity), 2);
            SetBackingField(big, nameof(FactionData.UnitCapacity), 6);
            // Not a scarce flagship type, so only the balance and the fit decide.
            SetBackingField(big, nameof(FactionData.MaxCount), 5);
            SetBackingField(small, nameof(FactionData.AvailableLevel), 5);
            SetBackingField(big, nameof(FactionData.AvailableLevel), 5);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 5;
                var limits = new EnemyUnitLimitModel();
                ReserveEconomicFloor(factionModel, limits, factionModel.MiningFactions.First().Value.MaxCount);
                ReserveDefensePlatform(factionModel, limits);
                ReserveCaptureWings(factionModel, limits);
                // A fleet of 10 that beats what it knows may save; the big ship (fewer copies) is the choice.
                for (int i = 0; i < 10; i++)
                {
                    limits.Adopt(GetUnitId<ShipUnitRequest>(ShipType.Munificent.ToString()), small.UnitCapacity);
                }
                // Room for the small ship only, in the fleet and in the held reserve beyond it.
                int maxUnitCapacity = limits.CurrentUnitCapacity + small.UnitCapacity;
                SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), maxUnitCapacity);
                limits.Adopt(GetUnitId<ShipUnitRequest>("reserve-holder"),
                    EnemyPurchaseMath.GetPurchaseCapacityLimit(maxUnitCapacity) - maxUnitCapacity);
                float money = moneyForBoth ? big.Price + small.Price : big.Price + small.Price - 1f;
                var purchases = new RecordingPurchaseProcessor();

                RunOneEvaluation(definition, factionModel, limits, reinforcementData, money, purchases,
                    new StructurePlacementServiceStub(), new OperationalProductionAccess(),
                    UniformValueCatalog(definition));

                Assert.That(purchases.Purchases.OfType<ShipUnitRequest>().Any(ship => ship.Key == ShipType.Recusant),
                    Is.False, "The ship that does not fit is never queued.");
                if (moneyForBoth)
                {
                    Assert.That(purchases.Purchases.OfType<ShipUnitRequest>().FirstOrDefault()?.Key,
                        Is.EqualTo(ShipType.Munificent));
                }
                else
                {
                    Assert.That(purchases.Purchases.OfType<ShipUnitRequest>(), Is.Empty,
                        "Money for the fitting ship alone keeps saving for the big one.");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // D8 (user 2026-12-01): a wiped AI buys the Poor template, old ships included: plan picks skip the tier floor.
        // A stationless AI still buys no assault capital (W56), so the cruiser fills the template.
        [Test]
        public void WipedStationlessFleet_FillsThePoorTemplateBelowTheTierFloor()
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition =
                CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            FactionData cruiser = definition.Ships[ShipType.Munificent];
            FactionData capital = definition.Ships[ShipType.Recusant];
            SetBackingField(cruiser, nameof(FactionData.AvailableLevel), 2);
            SetBackingField(capital, nameof(FactionData.AvailableLevel), 5);
            SetBackingField(cruiser, nameof(FactionData.Price), 3000);
            SetBackingField(capital, nameof(FactionData.Price), 8000);
            SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), 1000);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 5;
                var limits = new EnemyUnitLimitModel();
                ReserveEconomicFloor(factionModel, limits, factionModel.MiningFactions.First().Value.MaxCount);
                ReserveDefensePlatform(factionModel, limits);
                ReserveCaptureWings(factionModel, limits);
                var purchases = new RecordingPurchaseProcessor();
                var jobs = new TestFleetJobs()
                    .Add(FleetJob.Anchor, FleetJobGrade.Quality, UnitTypeId.Ship(ShipType.Recusant))
                    .Add(FleetJob.Line, FleetJobGrade.Cheap, UnitTypeId.Ship(ShipType.Munificent))
                    .Count(FleetBudgetTier.Poor, FleetJob.Anchor, 1)
                    .Count(FleetBudgetTier.Poor, FleetJob.Line, 2);

                RunOneEvaluation(definition, factionModel, limits, reinforcementData, 50000f, purchases,
                    new StructurePlacementServiceStub(), new OperationalProductionAccess { HasHostBaseOverride = false },
                    RoleCatalog(definition, UnitRole.None), new StateProviderStub { ActiveShipCount = 0 },
                    new EnemyFleetPlanModel(jobs));

                ShipUnitRequest[] ships = purchases.Purchases.OfType<ShipUnitRequest>().ToArray();
                Assert.That(ships.Any(ship => ship.Key == ShipType.Recusant), Is.False,
                    "A stationless capital never lands.");
                Assert.That(ships.Any(ship => ship.Key == ShipType.Munificent), Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // Phase 4.5: bombers come from the BomberStrike job, with no hostile mine known.
        [Test]
        public void FleetPlan_BuysBomberWingsWithoutAKnownHostileMine()
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.Munificent);
            SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), 1000);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 5;
                var limits = new EnemyUnitLimitModel();
                ReserveEconomicFloor(factionModel, limits, factionModel.MiningFactions.First().Value.MaxCount);
                ReserveDefensePlatform(factionModel, limits);
                ReserveCaptureWings(factionModel, limits);
                FactionData cruiser = definition.Ships[ShipType.Munificent];
                for (int i = 0; i < 3; i++)
                {
                    limits.Adopt(UnitLimitKey.For<ShipUnitRequest>(ShipType.Munificent.ToString()), cruiser.UnitCapacity);
                }

                UnitCombatProfileCatalog catalog = UniformValueCatalog(definition);
                // The plan reads its job list, not the wing class: any wing other than the capture wing stands in.
                SquadronType captureWing = factionModel.SquadronFactionData.First().Key;
                SquadronType bomber = definition.Squadrons.Keys.First(key =>
                    key != captureWing && !definition.Squadrons[key].IsHero);
                var jobs = new TestFleetJobs()
                    .Add(FleetJob.Line, FleetJobGrade.Cheap, UnitTypeId.Ship(ShipType.Munificent))
                    .Add(FleetJob.BomberStrike, FleetJobGrade.Quality, UnitTypeId.Squadron(bomber))
                    .Count(FleetBudgetTier.Poor, FleetJob.Line, 1)
                    .Count(FleetBudgetTier.Poor, FleetJob.BomberStrike, 5);
                var purchases = new RecordingPurchaseProcessor();

                RunOneEvaluation(definition, factionModel, limits, reinforcementData, 50000f, purchases,
                    new StructurePlacementServiceStub(), new OperationalProductionAccess(), catalog,
                    fleetPlan: new EnemyFleetPlanModel(jobs));

                Assert.That(purchases.Purchases.OfType<SquadronUnitRequest>().Any(wing => wing.Key == bomber), Is.True);
                Assert.That(purchases.Purchases.OfType<ShipUnitRequest>(), Is.Empty,
                    "Line is full; the bomber job is short.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // D4 (user 2026-12-08): a pick outside the fleet plan (a fleet emergency here, nothing arrives in time for the
        // counter pick) skips a ship whose job holds 1.5 × its target and buys the next candidate; under the limit the
        // old choice stands. Every job at the limit: FallbackPick_EveryJobAtItsLimit_BuysNoShip_UntilAShipIsLost. The
        // balance pick prefers the Munificent (Line): the Recusant (Anchor) is worth a hundredth per credit.
        [TestCase(2, 0, ShipType.Munificent, TestName = "FallbackPick_JobBelowItsLimit_KeepsTheBalanceChoice")]
        [TestCase(3, 0, ShipType.Recusant, TestName = "FallbackPick_JobAtItsLimit_BuysTheNextCandidate")]
        public void FallbackPick_RespectsTheFleetPlanJobLimit(int lineOwned, int anchorOwned, ShipType expected)
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                var limits = new EnemyUnitLimitModel();
                EnemyFleetPlanModel fleetPlan = JobLimitFleetPlan(definition, factionModel, limits, reinforcementData,
                    lineOwned, anchorOwned);
                var purchases = new RecordingPurchaseProcessor { IsUpgradingStation = true };

                RunOneEvaluation(definition, factionModel, limits, reinforcementData, 50000f, purchases,
                    new StructurePlacementServiceStub(), new OperationalProductionAccess(), JobLimitCatalog(definition),
                    new StateProviderStub { FleetEmergency = true }, fleetPlan);

                Assert.That(purchases.Purchases.OfType<ShipUnitRequest>().Select(ship => ship.Key).FirstOrDefault(),
                    Is.EqualTo(expected), PurchaseIds(purchases));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // D4 (user 2026-12-08, battle 20261208_141800): with every ship job at 1.5 × its target the fallback buys no
        // ship and keeps the money (the old exemption bought the full job anyway); one lost ship opens its job again.
        [Test]
        public void FallbackPick_EveryJobAtItsLimit_BuysNoShip_UntilAShipIsLost()
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                var limits = new EnemyUnitLimitModel();
                EnemyFleetPlanModel fleetPlan = JobLimitFleetPlan(definition, factionModel, limits, reinforcementData,
                    3, 2);
                var held = new RecordingPurchaseProcessor { IsUpgradingStation = true };

                RunOneEvaluation(definition, factionModel, limits, reinforcementData, 50000f, held,
                    new StructurePlacementServiceStub(), new OperationalProductionAccess(), JobLimitCatalog(definition),
                    new StateProviderStub { FleetEmergency = true }, fleetPlan);

                Assert.That(held.Purchases.OfType<ShipUnitRequest>(), Is.Empty, PurchaseIds(held));

                FactionData line = definition.Ships[ShipType.Munificent];
                limits.Release(UnitLimitKey.For<ShipUnitRequest>(ShipType.Munificent.ToString()), line.UnitCapacity);
                var resumed = new RecordingPurchaseProcessor { IsUpgradingStation = true };

                RunOneEvaluation(definition, factionModel, limits, reinforcementData, 50000f, resumed,
                    new StructurePlacementServiceStub(), new OperationalProductionAccess(), JobLimitCatalog(definition),
                    new StateProviderStub { FleetEmergency = true }, fleetPlan);

                Assert.That(resumed.Purchases.OfType<ShipUnitRequest>().Select(ship => ship.Key).FirstOrDefault(),
                    Is.EqualTo(ShipType.Munificent), PurchaseIds(resumed));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // Support job (plan Step 2): a ship with Support and Line is over the limit only when both are full, so a full
        // Support job does not block a Line purchase; a Support-only ship (Interdictor) at the Poor count 0 is never
        // bought outside the plan either.
        [TestCase(2, FleetJob.Anchor, 1, ShipType.Munificent, TestName = "FallbackPick_FullSupport_StillBuysTheShipForItsOpenLineJob")]
        [TestCase(3, FleetJob.Support, 0, null, TestName = "FallbackPick_SupportOnlyShip_AtPoorCountZero_IsNotBought")]
        public void FallbackPick_SupportJobLimit(int lineOwned, FleetJob recusantJob, int munificentSupport,
            ShipType? expected)
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                var limits = new EnemyUnitLimitModel();
                EnemyFleetPlanModel fleetPlan = JobLimitFleetPlan(definition, factionModel, limits, reinforcementData,
                    lineOwned, 0, recusantJob, munificentSupport);
                var purchases = new RecordingPurchaseProcessor { IsUpgradingStation = true };

                RunOneEvaluation(definition, factionModel, limits, reinforcementData, 50000f, purchases,
                    new StructurePlacementServiceStub(), new OperationalProductionAccess(), JobLimitCatalog(definition),
                    new StateProviderStub { FleetEmergency = true }, fleetPlan);

                ShipType[] bought = purchases.Purchases.OfType<ShipUnitRequest>().Select(ship => ship.Key).ToArray();
                if (expected.HasValue)
                {
                    Assert.That(fleetPlan.GetFilled(FleetJob.Support), Is.GreaterThanOrEqualTo(
                        fleetPlan.GetTarget(FleetJob.Support)), "Support is full.");
                    Assert.That(bought.FirstOrDefault(), Is.EqualTo(expected.Value), PurchaseIds(purchases));
                }
                else
                {
                    Assert.That(fleetPlan.GetTarget(FleetJob.Support), Is.Zero);
                    Assert.That(bought, Is.Empty, PurchaseIds(purchases));
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // D4: a station about to fall buys the defender that arrives in time, whatever its job holds.
        [Test]
        public void FallbackPick_CriticalStation_IgnoresTheJobLimit()
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                var limits = new EnemyUnitLimitModel();
                EnemyFleetPlanModel fleetPlan = JobLimitFleetPlan(definition, factionModel, limits, reinforcementData,
                    3, 0);
                // No defender arrives before the loss (the station stays critical); the quicker Munificent goes as the
                // late defender although Line is full.
                SetBackingField(definition.Ships[ShipType.Munificent], nameof(FactionData.BuildTime), 500);
                SetBackingField(definition.Ships[ShipType.Recusant], nameof(FactionData.BuildTime), 1000);
                var pressure = new EnemyStationPressureTracker();
                pressure.Update(1, 1000f, 1000f, 0f);
                pressure.Update(1, 499f, 1000f, 1f);
                pressure.Update(1, 490f, 1000f, 4f);
                Assume.That(pressure.IsStationCritical, Is.True);
                var purchases = new RecordingPurchaseProcessor { IsUpgradingStation = true };
                UnitCombatProfileCatalog catalog = JobLimitCatalog(definition);
                var entities = new EntityLocator();
                var scheduler = new EnemyAiScheduler(new ReplayNotifier<BattleState>(BattleState.Running));
                scheduler.Initialize();
                var strategy = new EnemyProductionStrategy(
                    factionModel: factionModel,
                    research: CreateCompletedResearch(definition),
                    purchaseProcessor: purchases,
                    requestFactory: new UnitRequestFactory(),
                    economyModel: new EconomyModelStub(50000f),
                    stateProvider: new StateProviderStub(),
                    decisionModel: new EnemyProductionDecisionModel(),
                    unitLimitModel: limits,
                    reinforcementData: reinforcementData,
                    enemyStructurePlacementService: new StructurePlacementServiceStub(),
                    productionAccess: new OperationalProductionAccess(),
                    forceBuilder: new ForceCompositionBuilder(entities,
                        new UnitCombatProfileCatalog(null, null, null, null), new AiWorldSnapshot(entities)),
                    profileCatalog: catalog,
                    counterModel: new EnemyCounterProductionModel(new NeutralShipClassMatchups()),
                    intelRegistry: new TeamIntelRegistry(),
                    owner: TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard).Get(TestPlayers.Enemy),
                    stationPressure: pressure,
                    scheduler: scheduler,
                    squadrons: new NoPatrolSquadronCommander(),
                    secondStation: new SecondStationLevelModel(),
                    fleetPlan: fleetPlan,
                    incomeRate: new IncomeRateStub());

                strategy.Start();
                strategy.Tick(0f);
                scheduler.Step(0f);

                Assert.That(pressure.IsStationCritical, Is.True);
                Assert.That(purchases.Purchases.OfType<ShipUnitRequest>().Select(ship => ship.Key).FirstOrDefault(),
                    Is.EqualTo(ShipType.Munificent), PurchaseIds(purchases));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // Plan Step 3 (battle 20261208_162443): a Standard ship within the grade reach but above the bank is waited for:
        // no Cheap ship of its job is bought on this tick or the next, in a quiet phase, under station pressure (not
        // critical) and when urgent (the fleet defends its base). Out of reach (low income) the Cheap ship is bought.
        [TestCase(false, false, true, TestName = "PlanPick_StandardInReach_Quiet_IsWaitedFor")]
        [TestCase(true, false, true, TestName = "PlanPick_StandardInReach_StationPressure_IsWaitedFor")]
        [TestCase(false, true, true, TestName = "PlanPick_StandardInReach_Urgent_IsWaitedFor")]
        [TestCase(false, false, false, TestName = "PlanPick_StandardOutOfReach_Quiet_BuysTheCheapShip")]
        [TestCase(true, false, false, TestName = "PlanPick_StandardOutOfReach_StationPressure_BuysTheCheapShip")]
        public void PlanPick_CheapShipWaitsForAStandardShipInReach(bool stationPressure, bool urgent, bool inReach)
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                var limits = new EnemyUnitLimitModel();
                EnemyFleetPlanModel fleetPlan = GradeReachFleetPlan(definition, factionModel, limits, reinforcementData,
                    out TestFleetJobs jobs);
                FactionData cheap = definition.Ships[ShipType.Munificent];
                FactionData standard = definition.Ships[ShipType.Recusant];
                float money = 1.5f * cheap.Price;
                // Urgent saves money + 30 s of income: the Standard ship lies beyond that, inside the late wait.
                float incomeToReach = (standard.Price - money) / jobs.StandardWaitSecondsLate;
                var income = new IncomeRateStub { IncomePerSecond = inReach ? 1.5f * incomeToReach : 0.5f * incomeToReach };
                Assume.That(money + income.IncomePerSecond * 30f, Is.LessThan(standard.Price));
                var pressure = new EnemyStationPressureTracker();
                if (stationPressure)
                {
                    pressure.Update(1, 1000f, 1000f, 0f, visibleThreatId: 7);
                }

                var purchases = new RecordingPurchaseProcessor { IsUpgradingStation = true };
                EnemyAiScheduler scheduler = StartStrategy(definition, factionModel, limits, reinforcementData, money,
                    purchases, new StructurePlacementServiceStub(), UniformValueCatalog(definition), out _,
                    new StateProviderStub
                    {
                        CurrentState = urgent ? EnemyStrategicState.DefendBase : EnemyStrategicState.RebuildFleet
                    },
                    fleetPlan: fleetPlan, incomeRate: income, stationPressure: pressure);

                scheduler.Step(TICK_SECONDS);
                scheduler.Step(TICK_SECONDS);

                Assert.That(pressure.HasPressure, Is.EqualTo(stationPressure));
                Assert.That(pressure.IsStationCritical, Is.False);
                ShipType[] ships = purchases.Purchases.OfType<ShipUnitRequest>().Select(ship => ship.Key).ToArray();
                if (inReach)
                {
                    Assert.That(ships, Has.No.Member(ShipType.Munificent), PurchaseIds(purchases));
                }
                else
                {
                    Assert.That(ships.FirstOrDefault(), Is.EqualTo(ShipType.Munificent), PurchaseIds(purchases));
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // Plan Step 3 outside the plan: a fleet emergency (plan off) buys no Cheap ship while a Standard ship of its job
        // is within the grade reach; out of reach it does. A critical station keeps its exemption: the Cheap ship
        // defends it. The balance pick prefers the Munificent (the Recusant is worth a hundredth per credit).
        [TestCase(false, true, false, TestName = "FallbackPick_FleetEmergency_StandardInReach_BuysNoCheapShip")]
        [TestCase(false, false, true, TestName = "FallbackPick_FleetEmergency_StandardOutOfReach_BuysTheCheapShip")]
        [TestCase(true, true, true, TestName = "FallbackPick_CriticalStation_BuysTheCheapShipAlthoughAStandardOneIsInReach")]
        public void FallbackPick_CheapShipWaitsForAStandardShipInReach(bool critical, bool inReach, bool expectCheap)
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                var limits = new EnemyUnitLimitModel();
                EnemyFleetPlanModel fleetPlan = GradeReachFleetPlan(definition, factionModel, limits, reinforcementData,
                    out TestFleetJobs jobs);
                FactionData cheap = definition.Ships[ShipType.Munificent];
                FactionData standard = definition.Ships[ShipType.Recusant];
                float money = 1.5f * cheap.Price;
                float incomeToReach = (standard.Price - money) / jobs.StandardWaitSecondsLate;
                var income = new IncomeRateStub { IncomePerSecond = inReach ? 1.5f * incomeToReach : 0.5f * incomeToReach };
                var pressure = new EnemyStationPressureTracker();
                if (critical)
                {
                    // Nothing arrives before the loss: the quicker Munificent goes as the late defender.
                    SetBackingField(cheap, nameof(FactionData.BuildTime), 500);
                    SetBackingField(standard, nameof(FactionData.BuildTime), 1000);
                    pressure.Update(1, 1000f, 1000f, 0f);
                    pressure.Update(1, 499f, 1000f, 1f);
                    pressure.Update(1, 490f, 1000f, 4f);
                }

                var purchases = new RecordingPurchaseProcessor { IsUpgradingStation = true };
                EnemyAiScheduler scheduler = StartStrategy(definition, factionModel, limits, reinforcementData, money,
                    purchases, new StructurePlacementServiceStub(), JobLimitCatalog(definition), out _,
                    new StateProviderStub { FleetEmergency = !critical },
                    fleetPlan: fleetPlan, incomeRate: income, stationPressure: pressure);

                scheduler.Step(TICK_SECONDS);

                Assert.That(pressure.IsStationCritical, Is.EqualTo(critical));
                Assert.That(fleetPlan.IsCheapGradeWaiting(UnitTypeId.Ship(ShipType.Munificent),
                        fleetPlan.GetGradeReach(money, income.IncomePerSecond, factionModel.CurrentLevel), 1000, true,
                        out _, out UnitTypeId better), Is.EqualTo(inReach));
                ShipType[] ships = purchases.Purchases.OfType<ShipUnitRequest>().Select(ship => ship.Key).ToArray();
                if (expectCheap)
                {
                    Assert.That(ships.FirstOrDefault(), Is.EqualTo(ShipType.Munificent), PurchaseIds(purchases));
                }
                else
                {
                    Assert.That(better, Is.EqualTo(UnitTypeId.Ship(ShipType.Recusant)));
                    Assert.That(ships, Has.No.Member(ShipType.Munificent), PurchaseIds(purchases));
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // Run H (D3, user 2026-12-09): the Recusant (Standard, in reach and paid) cannot be queued right now: a paid build
        // of it waits behind the one in production (waitingBuild), or its queue is full or every pipeline is busy
        // (queue: CanQueue false, one answer of EnemyBuildQueue.CanAdd for both). The plan passes the Line job over: no
        // Munificent, and nothing is kept (no saved-money floor for a unit that cannot be queued). Under station
        // pressure the Munificent is bought. Outside the plan (fleet emergency) the fallback holds it the same way.
        [TestCase("waitingBuild", false, false, TestName = "PlanPick_BetterShipWaitingBuild_BuysNoCheapShip")]
        [TestCase("queue", false, false, TestName = "PlanPick_BetterShipQueueFull_BuysNoCheapShip")]
        [TestCase("queue", true, false, TestName = "PlanPick_BetterShipBusy_StationPressure_BuysTheCheapShip")]
        [TestCase("queue", false, true, TestName = "FallbackPick_BetterShipBusy_FleetEmergency_BuysNoCheapShip")]
        public void BusyBetterShip_HoldsTheCheapShipOfItsJob(string busy, bool stationPressure, bool fleetEmergency)
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                var limits = new EnemyUnitLimitModel();
                EnemyFleetPlanModel fleetPlan = GradeReachFleetPlan(definition, factionModel, limits, reinforcementData,
                    out _);
                FactionData standard = definition.Ships[ShipType.Recusant];
                float money = 2f * standard.Price;
                var pressure = new EnemyStationPressureTracker();
                if (stationPressure)
                {
                    pressure.Update(1, 1000f, 1000f, 0f, visibleThreatId: 7);
                }

                var purchases = new RecordingPurchaseProcessor { IsUpgradingStation = true };
                string recusant = ShipType.Recusant.ToString();
                if (busy == "waitingBuild")
                {
                    purchases.WaitingBuilds.Add(recusant);
                }
                else
                {
                    purchases.RunningBuilds.Add(recusant);
                }

                EnemyAiScheduler scheduler = StartStrategy(definition, factionModel, limits, reinforcementData, money,
                    purchases, new StructurePlacementServiceStub(), UniformValueCatalog(definition), out _,
                    new StateProviderStub { FleetEmergency = fleetEmergency },
                    fleetPlan: fleetPlan, incomeRate: new IncomeRateStub(), stationPressure: pressure);

                scheduler.Step(TICK_SECONDS);
                scheduler.Step(TICK_SECONDS);

                Assert.That(pressure.HasPressure, Is.EqualTo(stationPressure));
                Assert.That(pressure.IsStationCritical, Is.False);
                ShipType[] ships = purchases.Purchases.OfType<ShipUnitRequest>().Select(ship => ship.Key).ToArray();
                if (stationPressure)
                {
                    Assert.That(ships.FirstOrDefault(), Is.EqualTo(ShipType.Munificent), PurchaseIds(purchases));
                }
                else
                {
                    Assert.That(ships, Is.Empty, PurchaseIds(purchases));
                    Assert.That(factionModel.SavedShipPrice, Is.Zero, "Nothing is saved for a unit that cannot be queued.");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // Run H (user 2026-12-09): a queued Munificent (Line Cheap) below half built is cancelled and the Recusant (Line
        // Standard) bought in its place on the same tick: the Recusant can be queued and the money pays it only with the
        // Munificent's refund.
        [Test]
        public void OrderUpgrade_CheapOrderBelowHalfBuilt_IsCancelledForTheBetterShip()
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                var limits = new EnemyUnitLimitModel();
                EnemyFleetPlanModel fleetPlan = OrderUpgradeFleetPlan(definition, factionModel, limits,
                    reinforcementData, 3);
                var purchases = new RecordingPurchaseProcessor { IsUpgradingStation = true };
                ShipUnitRequest cheapOrder = QueueCheapOrder(purchases, definition, 0.4f);
                QueueCheapOrder(purchases, definition, 0.45f);
                new BattleClock(null).Restore(0f);
                EnemyAiScheduler scheduler = StartStrategy(definition, factionModel, limits, reinforcementData,
                    ORDER_UPGRADE_MONEY, purchases, new StructurePlacementServiceStub(),
                    UniformValueCatalog(definition), out _, fleetPlan: fleetPlan, incomeRate: new IncomeRateStub());

                scheduler.Step(TICK_SECONDS);

                Assert.That(purchases.Cancelled, Is.EqualTo(new[] { cheapOrder }), "The lowest progress goes first.");
                Assert.That(purchases.Purchases.OfType<ShipUnitRequest>().Select(ship => ship.Key),
                    Is.EqualTo(new[] { ShipType.Recusant }), PurchaseIds(purchases));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // Each guard holds the cancel: half built or more, a critical station, a fleet below its minimum. Not wanted at
        // all: the better ship cannot be queued, or the money with the refund does not pay it.
        [TestCase("progress", TestName = "OrderUpgrade_HalfBuiltOrder_IsNeverCancelled")]
        [TestCase("critical", TestName = "OrderUpgrade_CriticalStation_HoldsTheCancel")]
        [TestCase("minFleet", TestName = "OrderUpgrade_FleetBelowItsMinimum_HoldsTheCancel")]
        [TestCase("betterBusy", TestName = "OrderUpgrade_BetterShipCannotBeQueued_NoCancel")]
        [TestCase("unpaid", TestName = "OrderUpgrade_RefundDoesNotPayTheBetterShip_NoCancel")]
        public void OrderUpgrade_GuardHoldsTheCancel(string guard)
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                var limits = new EnemyUnitLimitModel();
                EnemyFleetPlanModel fleetPlan = OrderUpgradeFleetPlan(definition, factionModel, limits,
                    reinforcementData, guard == "minFleet" ? 0 : 3);
                var purchases = new RecordingPurchaseProcessor { IsUpgradingStation = true };
                QueueCheapOrder(purchases, definition, guard == "progress" ? EnemyOrderUpgradePurchase.CANCEL_MAX_PROGRESS : 0.2f);
                if (guard == "betterBusy")
                {
                    purchases.RunningBuilds.Add(ShipType.Recusant.ToString());
                }

                var pressure = new EnemyStationPressureTracker();
                if (guard == "critical")
                {
                    pressure.Update(1, 1000f, 1000f, 0f);
                    pressure.Update(1, 499f, 1000f, 1f);
                    pressure.Update(1, 490f, 1000f, 4f);
                    Assume.That(pressure.IsStationCritical, Is.True);
                }

                float money = guard == "unpaid" ? ORDER_UPGRADE_MONEY - 1000f : ORDER_UPGRADE_MONEY;
                new BattleClock(null).Restore(0f);
                EnemyAiScheduler scheduler = StartStrategy(definition, factionModel, limits, reinforcementData, money,
                    purchases, new StructurePlacementServiceStub(), UniformValueCatalog(definition), out _,
                    fleetPlan: fleetPlan, incomeRate: new IncomeRateStub(), stationPressure: pressure);

                scheduler.Step(TICK_SECONDS);

                Assert.That(purchases.Cancelled, Is.Empty, PurchaseIds(purchases));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // One cancel per CANCEL_HOLD_SECONDS: a second outdated order waits out the hold, then goes.
        [Test]
        public void OrderUpgrade_SecondCancel_WaitsForTheHold()
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                var limits = new EnemyUnitLimitModel();
                EnemyFleetPlanModel fleetPlan = OrderUpgradeFleetPlan(definition, factionModel, limits,
                    reinforcementData, 3);
                var purchases = new RecordingPurchaseProcessor { IsUpgradingStation = true };
                QueueCheapOrder(purchases, definition, 0.1f);
                QueueCheapOrder(purchases, definition, 0.2f);
                var clock = new BattleClock(null);
                clock.Restore(0f);
                EnemyAiScheduler scheduler = StartStrategy(definition, factionModel, limits, reinforcementData,
                    ORDER_UPGRADE_MONEY, purchases, new StructurePlacementServiceStub(),
                    UniformValueCatalog(definition), out _, fleetPlan: fleetPlan, incomeRate: new IncomeRateStub());

                scheduler.Step(TICK_SECONDS);
                Assert.That(purchases.Cancelled, Has.Count.EqualTo(1));

                clock.Restore(EnemyOrderUpgradePurchase.CANCEL_HOLD_SECONDS - 1f);
                scheduler.Step(TICK_SECONDS);
                Assert.That(purchases.Cancelled, Has.Count.EqualTo(1), "Within the hold.");

                clock.Restore(EnemyOrderUpgradePurchase.CANCEL_HOLD_SECONDS);
                scheduler.Step(TICK_SECONDS);
                Assert.That(purchases.Cancelled, Has.Count.EqualTo(2), "After the hold.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // The cancelled type is not bought again by any path for CANCELLED_UNIT_REBUY_SECONDS: under station pressure (no
        // waiting for a better grade) with the Recusant busy, the plan would take the Munificent at once.
        [Test]
        public void OrderUpgrade_CancelledType_IsNotReboughtWithinTheRebuyTime()
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                var limits = new EnemyUnitLimitModel();
                EnemyFleetPlanModel fleetPlan = OrderUpgradeFleetPlan(definition, factionModel, limits,
                    reinforcementData, 3);
                var purchases = new RecordingPurchaseProcessor { IsUpgradingStation = true };
                QueueCheapOrder(purchases, definition, 0.2f);
                var pressure = new EnemyStationPressureTracker();
                pressure.Update(1, 1000f, 1000f, 0f, visibleThreatId: 7);
                var clock = new BattleClock(null);
                clock.Restore(0f);
                EnemyAiScheduler scheduler = StartStrategy(definition, factionModel, limits, reinforcementData,
                    ORDER_UPGRADE_MONEY, purchases, new StructurePlacementServiceStub(),
                    UniformValueCatalog(definition), out _, fleetPlan: fleetPlan, incomeRate: new IncomeRateStub(),
                    stationPressure: pressure);

                scheduler.Step(TICK_SECONDS);
                Assume.That(purchases.Cancelled, Has.Count.EqualTo(1));
                purchases.RunningBuilds.Add(ShipType.Recusant.ToString());

                for (float now = TICK_SECONDS; now < EnemyPurchaseRules.CANCELLED_UNIT_REBUY_SECONDS; now += TICK_SECONDS)
                {
                    clock.Restore(now);
                    scheduler.Step(TICK_SECONDS);
                }

                Assert.That(CountShips(purchases, ShipType.Munificent), Is.Zero, PurchaseIds(purchases));
                clock.Restore(EnemyPurchaseRules.CANCELLED_UNIT_REBUY_SECONDS);
                scheduler.Step(TICK_SECONDS);
                Assert.That(CountShips(purchases, ShipType.Munificent), Is.Positive,
                    "Bought again once the rebuy time passed. " + PurchaseIds(purchases));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // The cancel cannot loop: for 10 battle minutes a fresh Munificent order appears whenever none is queued (worst
        // case: something re-orders it at once) while the Recusant is busy 30 s and free 30 s by turns. Cancels stay at
        // most 600 / CANCEL_HOLD_SECONDS and at least CANCEL_HOLD_SECONDS apart.
        [Test]
        public void OrderUpgrade_TenMinutesOfAlternatingAvailability_CancelsStayBounded()
        {
            const float BATTLE_SECONDS = 600f;
            const float AVAILABILITY_PERIOD = 60f;
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                var limits = new EnemyUnitLimitModel();
                EnemyFleetPlanModel fleetPlan = OrderUpgradeFleetPlan(definition, factionModel, limits,
                    reinforcementData, 3);
                var purchases = new RecordingPurchaseProcessor { IsUpgradingStation = true };
                var clock = new BattleClock(null);
                clock.Restore(0f);
                EnemyAiScheduler scheduler = StartStrategy(definition, factionModel, limits, reinforcementData,
                    ORDER_UPGRADE_MONEY, purchases, new StructurePlacementServiceStub(),
                    UniformValueCatalog(definition), out _, fleetPlan: fleetPlan, incomeRate: new IncomeRateStub());
                string recusant = ShipType.Recusant.ToString();
                var cancelTimes = new List<float>();
                for (float now = 0f; now < BATTLE_SECONDS; now += TICK_SECONDS)
                {
                    clock.Restore(now);
                    if (now % AVAILABILITY_PERIOD < AVAILABILITY_PERIOD / 2f)
                    {
                        purchases.RunningBuilds.Add(recusant);
                    }
                    else
                    {
                        purchases.RunningBuilds.Remove(recusant);
                    }

                    if (purchases.Queue.Count == 0)
                    {
                        QueueCheapOrder(purchases, definition, 0f);
                    }

                    int before = purchases.Cancelled.Count;
                    scheduler.Step(TICK_SECONDS);
                    if (purchases.Cancelled.Count > before)
                    {
                        cancelTimes.Add(now);
                    }
                }

                Assert.That(cancelTimes, Is.Not.Empty, "The free windows let the cancel happen.");
                Assert.That(cancelTimes.Count,
                    Is.LessThanOrEqualTo(BATTLE_SECONDS / EnemyOrderUpgradePurchase.CANCEL_HOLD_SECONDS));
                for (int i = 1; i < cancelTimes.Count; i++)
                {
                    Assert.That(cancelTimes[i] - cancelTimes[i - 1],
                        Is.GreaterThanOrEqualTo(EnemyOrderUpgradePurchase.CANCEL_HOLD_SECONDS));
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // The better ship is the kept plan pick being saved for: the swap buys it (the floor does not hold the kept pick
        // itself), and its purchase ends the saving (EnemyFleetPlanPicker.NoteBought).
        [Test]
        public void OrderUpgrade_BetterShipIsTheKeptPick_IsBoughtThroughTheSwap()
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                var limits = new EnemyUnitLimitModel();
                EnemyFleetPlanModel fleetPlan = OrderUpgradeFleetPlan(definition, factionModel, limits,
                    reinforcementData, 3);
                var purchases = new RecordingPurchaseProcessor { IsUpgradingStation = true };
                var economy = new EconomyModelStub(ORDER_UPGRADE_MONEY - 1500f);
                // Income brings the Recusant into the grade reach: the plan keeps it and saves.
                var income = new IncomeRateStub { IncomePerSecond = 100f };
                new BattleClock(null).Restore(0f);
                EnemyAiScheduler scheduler = StartStrategy(definition, factionModel, limits, reinforcementData, 0f,
                    purchases, new StructurePlacementServiceStub(), UniformValueCatalog(definition), out _,
                    fleetPlan: fleetPlan, incomeRate: income, economyModel: economy);

                scheduler.Step(TICK_SECONDS);
                Assume.That(factionModel.SavedShipPrice,
                    Is.EqualTo((float)definition.Ships[ShipType.Recusant].Price), "The plan keeps the Recusant.");
                Assume.That(purchases.RequestCount, Is.Zero, PurchaseIds(purchases));

                economy.Money = ORDER_UPGRADE_MONEY;
                ShipUnitRequest cheapOrder = QueueCheapOrder(purchases, definition, 0.2f);
                scheduler.Step(TICK_SECONDS);

                Assert.That(purchases.Cancelled, Is.EqualTo(new[] { cheapOrder }));
                Assert.That(purchases.Purchases.OfType<ShipUnitRequest>().Select(ship => ship.Key),
                    Is.EqualTo(new[] { ShipType.Recusant }), PurchaseIds(purchases));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // The Recusant costs 8,000: this pays it only together with a Munificent's 2,000 refund.
        private const float ORDER_UPGRADE_MONEY = 6500f;
        private const int ORDER_BUILD_SECONDS = 100;

        private static int CountShips(RecordingPurchaseProcessor purchases, ShipType ship) =>
            purchases.Purchases.OfType<ShipUnitRequest>().Count(request => request.Key == ship);

        private static ShipUnitRequest QueueCheapOrder(RecordingPurchaseProcessor purchases,
            FactionDefinition definition, float progress)
        {
            var order = new ShipUnitRequest(definition.Ships[ShipType.Munificent], ShipType.Munificent);
            purchases.Queue.Add(new EnemyPendingBuild(order, (1f - progress) * ORDER_BUILD_SECONDS));
            return order;
        }

        /// <summary>
        /// Level 5, one Line job with room (count 10): Recusant Standard 8,000, Munificent Cheap 2,000 with a
        /// <see cref="ORDER_BUILD_SECONDS"/> build. Owns the economic floor, capture wings and
        /// <paramref name="ownShips"/> Munificents.
        /// </summary>
        private static EnemyFleetPlanModel OrderUpgradeFleetPlan(FactionDefinition definition,
            EnemyFactionModel factionModel, EnemyUnitLimitModel limits, ReinforcementData reinforcementData,
            int ownShips)
        {
            FactionData cheap = definition.Ships[ShipType.Munificent];
            FactionData standard = definition.Ships[ShipType.Recusant];
            foreach (FactionData ship in new[] { cheap, standard })
            {
                SetBackingField(ship, nameof(FactionData.AvailableLevel), 5);
                SetBackingField(ship, nameof(FactionData.BuildTime), 1);
                SetBackingField(ship, nameof(FactionData.UnitCapacity), cheap.UnitCapacity);
                SetBackingField(ship, nameof(FactionData.MaxCount), 20);
            }

            SetBackingField(cheap, nameof(FactionData.BuildTime), ORDER_BUILD_SECONDS);
            SetBackingField(cheap, nameof(FactionData.Price), 2000);
            SetBackingField(standard, nameof(FactionData.Price), 8000);
            SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), 1000);
            factionModel.CurrentLevel = 5;
            ReserveEconomicFloor(factionModel, limits, factionModel.MiningFactions.First().Value.MaxCount);
            ReserveDefensePlatform(factionModel, limits);
            ReserveCaptureWings(factionModel, limits);
            AdoptShips(limits, ShipType.Munificent, cheap, ownShips);
            var jobs = new TestFleetJobs { StandardWaitSeconds = 30f, StandardWaitSecondsLate = 90f, LateStationLevel = 4 }
                .Add(FleetJob.Line, FleetJobGrade.Standard, UnitTypeId.Ship(ShipType.Recusant))
                .Add(FleetJob.Line, FleetJobGrade.Cheap, UnitTypeId.Ship(ShipType.Munificent))
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 10);
            return new EnemyFleetPlanModel(jobs);
        }

        /// <summary>
        /// Level 5, one Line job: Recusant Standard at 4 × the Munificent's price, Munificent Cheap; both level 5, same
        /// build time and capacity. Waits 30 s, 90 s from level 4 (this test's own numbers). Owns the economic floor and
        /// capture wings, no ship.
        /// </summary>
        private static EnemyFleetPlanModel GradeReachFleetPlan(FactionDefinition definition,
            EnemyFactionModel factionModel, EnemyUnitLimitModel limits, ReinforcementData reinforcementData,
            out TestFleetJobs jobs)
        {
            FactionData cheap = definition.Ships[ShipType.Munificent];
            FactionData standard = definition.Ships[ShipType.Recusant];
            foreach (FactionData ship in new[] { cheap, standard })
            {
                SetBackingField(ship, nameof(FactionData.AvailableLevel), 5);
                SetBackingField(ship, nameof(FactionData.BuildTime), 1);
                SetBackingField(ship, nameof(FactionData.UnitCapacity), cheap.UnitCapacity);
                SetBackingField(ship, nameof(FactionData.MaxCount), 20);
            }

            SetBackingField(cheap, nameof(FactionData.Price), 2000);
            SetBackingField(standard, nameof(FactionData.Price), 8000);
            SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), 1000);
            factionModel.CurrentLevel = 5;
            ReserveEconomicFloor(factionModel, limits, factionModel.MiningFactions.First().Value.MaxCount);
            ReserveDefensePlatform(factionModel, limits);
            ReserveCaptureWings(factionModel, limits);
            jobs = new TestFleetJobs { StandardWaitSeconds = 30f, StandardWaitSecondsLate = 90f, LateStationLevel = 4 }
                .Add(FleetJob.Line, FleetJobGrade.Standard, UnitTypeId.Ship(ShipType.Recusant))
                .Add(FleetJob.Line, FleetJobGrade.Cheap, UnitTypeId.Ship(ShipType.Munificent))
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 2);
            return new EnemyFleetPlanModel(jobs);
        }

        // groupRoster rows label each ship by its first own fleet job and grade from the faction's job list.
        [TestCase(FactionType.Empire)]
        [TestCase(FactionType.Rebellion)]
        public void FleetJobLabel_IsTheFirstOwnJobOfTheFactionJobList(FactionType faction)
        {
            FactionDefinition definition = UnityEngine.Object.Instantiate(LoadSharedData<FactionCatalog>().Get(faction));
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                IReadOnlyList<FleetJobEntry> entries = definition.FleetJobs.Entries;
                int labelled = 0;
                foreach (ShipType ship in definition.Ships.Keys)
                {
                    FleetJobEntry[] own = entries.Where(entry => entry.Unit.Equals(UnitTypeId.Ship(ship)) &&
                        entry.Grade != FleetJobGrade.LastResort).ToArray();
                    string label = factionModel.GetFleetJobLabel(ship);
                    if (own.Length > 0)
                    {
                        labelled++;
                        Assert.That(label, Is.EqualTo($"{own[0].Job}:{own[0].Grade.ToString()[0]}"), ship.ToString());
                    }
                    else if (entries.All(entry => !entry.Unit.Equals(UnitTypeId.Ship(ship))))
                    {
                        Assert.That(label, Is.EqualTo("unlisted"), ship.ToString());
                    }
                }

                Assert.That(labelled, Is.GreaterThan(0), "The job list names the faction's ships.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        /// <summary>
        /// Level 5. Munificent (Line, count 2) and Recusant (Anchor, count 1), both level 5, same price, build time and
        /// capacity; a bomber job of one wing holds the wave at 1. Owns the economic floor, capture wings and the given
        /// ships. The template counts are this test's own data. <paramref name="recusantJob"/> moves the Recusant to
        /// another job (Support: count 0); <paramref name="munificentSupport"/> above 0 also gives the Munificent a
        /// Support entry with that flat count.
        /// </summary>
        private static EnemyFleetPlanModel JobLimitFleetPlan(FactionDefinition definition, EnemyFactionModel factionModel,
            EnemyUnitLimitModel limits, ReinforcementData reinforcementData, int lineOwned, int anchorOwned,
            FleetJob recusantJob = FleetJob.Anchor, int munificentSupport = 0)
        {
            FactionData line = definition.Ships[ShipType.Munificent];
            FactionData anchor = definition.Ships[ShipType.Recusant];
            foreach (FactionData ship in new[] { line, anchor })
            {
                SetBackingField(ship, nameof(FactionData.AvailableLevel), 5);
                SetBackingField(ship, nameof(FactionData.Price), 3000);
                SetBackingField(ship, nameof(FactionData.BuildTime), 1);
                SetBackingField(ship, nameof(FactionData.UnitCapacity), line.UnitCapacity);
                SetBackingField(ship, nameof(FactionData.MaxCount), 20);
            }

            SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), 1000);
            factionModel.CurrentLevel = 5;
            ReserveEconomicFloor(factionModel, limits, factionModel.MiningFactions.First().Value.MaxCount);
            ReserveDefensePlatform(factionModel, limits);
            ReserveCaptureWings(factionModel, limits);
            AdoptShips(limits, ShipType.Munificent, line, lineOwned);
            AdoptShips(limits, ShipType.Recusant, anchor, anchorOwned);
            SquadronType captureWing = factionModel.SquadronFactionData.First().Key;
            SquadronType bomber = definition.Squadrons.Keys.First(key => key != captureWing &&
                !definition.Squadrons[key].IsHero && definition.Squadrons[key].AvailableLevel <= 1);
            var jobs = new TestFleetJobs();
            if (munificentSupport > 0)
            {
                // Listed before its Line row: the limit must not judge the Munificent by its first job alone.
                jobs.Add(FleetJob.Support, FleetJobGrade.Quality, UnitTypeId.Ship(ShipType.Munificent))
                    .Count(FleetBudgetTier.Poor, FleetJob.Support, munificentSupport);
            }

            return new EnemyFleetPlanModel(jobs
                .Add(recusantJob, FleetJobGrade.Quality, UnitTypeId.Ship(ShipType.Recusant))
                .Add(FleetJob.Line, FleetJobGrade.Cheap, UnitTypeId.Ship(ShipType.Munificent))
                .Add(FleetJob.BomberStrike, FleetJobGrade.Quality, UnitTypeId.Squadron(bomber))
                .Count(FleetBudgetTier.Poor, FleetJob.Anchor, 1)
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 2)
                .Count(FleetBudgetTier.Poor, FleetJob.BomberStrike, 1));
        }

        /// <summary><see cref="UniformValueCatalog"/> with the Recusant worth a hundredth of its price.</summary>
        private static UnitCombatProfileCatalog JobLimitCatalog(FactionDefinition definition)
        {
            UnitCombatProfileCatalog catalog = UniformValueCatalog(definition);
            var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                .GetField("_profiles", PRIVATE_INSTANCE).GetValue(catalog);
            float value = definition.Ships[ShipType.Recusant].Price / 100f;
            float[] rates = new float[ForceComposition.ClassSlots];
            foreach (ShipClass target in new[] { ShipClass.Corvette, ShipClass.Frigate, ShipClass.Cruiser,
                         ShipClass.HeavyCruiser, ShipClass.Capital, ShipClass.BattleCruiser, ShipClass.Dreadnought })
            {
                rates[(int)target] = value;
            }

            profiles[UnitTypeId.Ship(ShipType.Recusant)] = new UnitCombatProfile(ShipClass.Frigate, value, 0f, rates,
                new float[ForceComposition.ClassSlots], new float[ForceComposition.ClassSlots],
                Array.Empty<UnitCombatProfile>());
            return catalog;
        }

        // Hero first (user 2026-12-09): the fleet plan buys a hero ship once the minimum fleet stands, before its job's
        // other entries; below the minimum fleet the hero is not offered.
        [TestCase(true)]
        [TestCase(false)]
        public void HeroShip_IsBoughtOnceTheMinimumFleetStands(bool hasMinimumFleet)
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Empire, ShipType.VictoryI, ShipType.Devastator);
            SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), 1000);
            try
            {
                Assume.That(definition.Ships[ShipType.Devastator].IsHero, "Devastator is an Empire hero ship.");
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 5;
                var limits = new EnemyUnitLimitModel();
                ReserveEconomicFloor(factionModel, limits, factionModel.MiningFactions.First().Value.MaxCount);
                ReserveDefensePlatform(factionModel, limits);
                ReserveCaptureWings(factionModel, limits);
                FactionData victory = definition.Ships[ShipType.VictoryI];
                AdoptShips(limits, ShipType.VictoryI, victory, hasMinimumFleet ? 3 : 0);
                // The hero's job has no count in the tier and Line stands at its target: hero first still buys it.
                var fleetPlan = new EnemyFleetPlanModel(new TestFleetJobs()
                    .Add(FleetJob.CapitalCarrier, FleetJobGrade.Quality, UnitTypeId.Ship(ShipType.Devastator))
                    .Add(FleetJob.Line, FleetJobGrade.Cheap, UnitTypeId.Ship(ShipType.VictoryI))
                    .Count(FleetBudgetTier.Poor, FleetJob.Line, 3));
                var purchases = new RecordingPurchaseProcessor { IsUpgradingStation = true };

                RunOneEvaluation(definition, factionModel, limits, reinforcementData, 1000000f, purchases,
                    new StructurePlacementServiceStub(), new OperationalProductionAccess(),
                    UniformValueCatalog(definition), fleetPlan: fleetPlan);

                Assert.That(purchases.Purchases.OfType<ShipUnitRequest>().Any(ship => ship.Key == ShipType.Devastator),
                    Is.EqualTo(hasMinimumFleet), PurchaseIds(purchases));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // 2026-11-29 F5: without an own station no assault capital is bought, even beside an escort body: the body may
        // be gone when the long build ends (65 failed landings and 3 refunds).
        [Test]
        public void StationlessAi_BuysNoAssaultCapitalEvenWithAnEscortBody()
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.Recusant);
            FactionData capital = definition.Ships[ShipType.Recusant];
            SetBackingField(capital, nameof(FactionData.AvailableLevel), 5);
            SetBackingField(capital, nameof(FactionData.Price), 8000);
            SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), 1000);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 5;
                var limits = new EnemyUnitLimitModel();
                ReserveEconomicFloor(factionModel, limits, factionModel.MiningFactions.First().Value.MaxCount);
                ReserveDefensePlatform(factionModel, limits);
                ReserveCaptureWings(factionModel, limits);
                var purchases = new RecordingPurchaseProcessor();

                RunOneEvaluation(definition, factionModel, limits, reinforcementData, 50000f, purchases,
                    new StructurePlacementServiceStub(), new OperationalProductionAccess { HasHostBaseOverride = false },
                    RoleCatalog(definition, UnitRole.None),
                    new StateProviderStub { ActiveShipCount = EnemyForwardSpawnAnchors.CAPITAL_ESCORT_SHIPS });

                Assert.That(purchases.Purchases.OfType<ShipUnitRequest>().Any(ship => ship.Key == ShipType.Recusant),
                    Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        /// <summary>Munificent: a cruiser with the given roles; every other ship an assault capital. Equal value per credit.</summary>
        private static UnitCombatProfileCatalog RoleCatalog(FactionDefinition definition, UnitRole cruiserRoles)
        {
            UnitCombatProfileCatalog catalog = new UnitCombatProfileCatalog(null, null, null, null);
            var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                .GetField("_profiles", PRIVATE_INSTANCE).GetValue(catalog);
            foreach (KeyValuePair<ShipType, FactionData> ship in definition.Ships)
            {
                float[] rates = new float[ForceComposition.ClassSlots];
                foreach (ShipClass target in new[] { ShipClass.Corvette, ShipClass.Frigate, ShipClass.Cruiser,
                             ShipClass.HeavyCruiser, ShipClass.Capital, ShipClass.BattleCruiser, ShipClass.Dreadnought })
                {
                    rates[(int)target] = ship.Value.Price;
                }

                bool isCruiser = ship.Key == ShipType.Munificent;
                profiles.Add(UnitTypeId.Ship(ship.Key), new UnitCombatProfile(
                    isCruiser ? ShipClass.Cruiser : ShipClass.Capital, ship.Value.Price, 0f, rates,
                    new float[ForceComposition.ClassSlots], new float[ForceComposition.ClassSlots],
                    Array.Empty<UnitCombatProfile>(), roles: isCruiser ? cruiserRoles : UnitRole.None));
            }

            return AddSquadronProfiles(catalog, definition);
        }

        // W50: one platform queued or under construction at a time.
        [TestCase(false)]
        [TestCase(true)]
        public void PlatformInProgress_BlocksTheNextPlatform(bool inProgress)
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition =
                CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 5;
                SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), 1000);
                var limits = new EnemyUnitLimitModel();
                ReserveEconomicFloor(factionModel, limits, factionModel.MiningFactions.First().Value.MaxCount);
                ReserveDefensePlatform(factionModel, limits);
                ReserveCaptureWings(factionModel, limits);
                FactionData munificent = factionModel.ShipFactionData[ShipType.Munificent];
                for (int i = 0; i < 10; i++)
                {
                    limits.Adopt(GetUnitId<ShipUnitRequest>(ShipType.Munificent.ToString()), munificent.UnitCapacity);
                }

                var purchases = new RecordingPurchaseProcessor { HasPlatformInProgress = inProgress };

                RunOneEvaluation(definition, factionModel, limits, reinforcementData, 1e7f, purchases,
                    new OpenDefensePlacement(), new OperationalProductionAccess(), UniformValueCatalog(definition));

                Assert.That(purchases.Purchases.OfType<DefendPlatformUnitRequest>().Any(), Is.EqualTo(!inProgress));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }


        // User 2026-12-07: at the unit cap nothing else can be built, so a platform in progress blocks no other.
        [Test]
        public void PlatformInProgress_AtTheUnitCap_DoesNotBlockTheNextPlatform()
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition =
                CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 5;
                var limits = new EnemyUnitLimitModel();
                ReserveEconomicFloor(factionModel, limits, factionModel.MiningFactions.First().Value.MaxCount);
                ReserveDefensePlatform(factionModel, limits);
                ReserveCaptureWings(factionModel, limits);
                FactionData munificent = factionModel.ShipFactionData[ShipType.Munificent];
                for (int i = 0; i < 10; i++)
                {
                    limits.Adopt(GetUnitId<ShipUnitRequest>(ShipType.Munificent.ToString()), munificent.UnitCapacity);
                }

                // The reserve fleets are full too: the used capacity is exactly the purchase limit
                // (MaxUnitCapacity × the main and reserve fleets), so no ship or wing fits.
                const int FLEETS = 1 + EnemyPurchaseMath.RESERVE_FLEETS;
                if (limits.CurrentUnitCapacity % FLEETS != 0)
                {
                    int gap = FLEETS - limits.CurrentUnitCapacity % FLEETS;
                    KeyValuePair<SquadronType, FactionData> padding = factionModel.SquadronFactionData
                        .FirstOrDefault(wing => wing.Value.UnitCapacity % FLEETS == gap % FLEETS);
                    Assert.That(padding.Value, Is.Not.Null, "A wing whose capacity closes the gap to the limit.");
                    limits.Adopt(UnitLimitKey.For<SquadronUnitRequest>(padding.Key.ToString()), padding.Value.UnitCapacity);
                }
                Assert.That(limits.CurrentUnitCapacity % FLEETS, Is.Zero);
                SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity),
                    limits.CurrentUnitCapacity / FLEETS);
                var purchases = new RecordingPurchaseProcessor { HasPlatformInProgress = true };

                RunOneEvaluation(definition, factionModel, limits, reinforcementData, 1e7f, purchases,
                    new OpenDefensePlacement(), new OperationalProductionAccess(), UniformValueCatalog(definition));

                Assert.That(purchases.Purchases.OfType<DefendPlatformUnitRequest>().Any(), Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // 2026-11-29 F2 (D1): platforms past the first ones while ships still fit, unless the money cannot pay both.
        [TestCase(true)]
        [TestCase(false)]
        public void PlatformsBeyondTheFirst_OnlyWhenMoneyPaysShipAndPlatform(bool rich)
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition =
                CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 5;
                SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), 1000);
                var limits = new EnemyUnitLimitModel();
                ReserveEconomicFloor(factionModel, limits, factionModel.MiningFactions.First().Value.MaxCount);
                ReserveDefensePlatform(factionModel, limits);
                ReserveCaptureWings(factionModel, limits);
                FactionData munificent = factionModel.ShipFactionData[ShipType.Munificent];
                for (int i = 0; i < 10; i++)
                {
                    limits.Adopt(GetUnitId<ShipUnitRequest>(ShipType.Munificent.ToString()), munificent.UnitCapacity);
                }

                float platformPrice = factionModel.DefendPlatforms.Values.Max(platform => platform.Price);
                var placement = new OpenDefensePlacement();

                RunOneEvaluation(definition, factionModel, limits, reinforcementData,
                    rich ? 1e7f : platformPrice + 1f, new RecordingPurchaseProcessor(), placement,
                    new OperationalProductionAccess(), UniformValueCatalog(definition));

                Assert.That(placement.DefenseSearches, Is.GreaterThan(0));
                Assert.That(placement.LastFirstOnly, Is.EqualTo(!rich));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // W56: with no living own station and too few own ships for an escorted landing, no assault capital is bought.
        [TestCase(true)]
        [TestCase(false)]
        public void AssaultCapital_IsBoughtOnlyWithAnOwnStationOrABodyToLandBeside(bool ownStation)
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.Recusant);
            SetBackingField(definition.Ships[ShipType.Recusant], nameof(FactionData.AvailableLevel), 4);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 5;
                SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), 1000);
                var limits = new EnemyUnitLimitModel();
                ReserveEconomicFloor(factionModel, limits, factionModel.MiningFactions.First().Value.MaxCount);
                ReserveDefensePlatform(factionModel, limits);
                ReserveCaptureWings(factionModel, limits);
                var purchases = new RecordingPurchaseProcessor();
                Assert.That(new StateProviderStub().ActiveShipCount,
                    Is.LessThan(EnemyForwardSpawnAnchors.CAPITAL_ESCORT_SHIPS), "Too few ships to escort a landing.");

                RunOneEvaluation(definition, factionModel, limits, reinforcementData,
                    definition.Ships[ShipType.Recusant].Price * 4f, purchases, new StructurePlacementServiceStub(),
                    // An allied base still produces when the own station is gone.
                    new OperationalProductionAccess { HasHostBaseOverride = ownStation },
                    UniformValueCatalog(definition, ShipClass.Capital));

                Assert.That(purchases.Purchases.OfType<ShipUnitRequest>().Any(ship => ship.Key == ShipType.Recusant),
                    Is.EqualTo(ownStation));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        private static void RunOneEvaluation(FactionDefinition definition, EnemyFactionModel factionModel,
            EnemyUnitLimitModel limits, ReinforcementData reinforcementData, float money,
            RecordingPurchaseProcessor purchases, IEnemyStructurePlacementService placement,
            OperationalProductionAccess access, UnitCombatProfileCatalog catalog,
            StateProviderStub stateProvider = null, EnemyFleetPlanModel fleetPlan = null)
        {
            var entities = new EntityLocator();
            var scheduler = new EnemyAiScheduler(new ReplayNotifier<BattleState>(BattleState.Running));
            scheduler.Initialize();
            var strategy = new EnemyProductionStrategy(
                factionModel: factionModel,
                research: CreateCompletedResearch(definition),
                purchaseProcessor: purchases,
                requestFactory: new UnitRequestFactory(),
                economyModel: new EconomyModelStub(money),
                stateProvider: stateProvider ?? new StateProviderStub(),
                decisionModel: new EnemyProductionDecisionModel(),
                unitLimitModel: limits,
                reinforcementData: reinforcementData,
                enemyStructurePlacementService: placement,
                productionAccess: access,
                // No hostile is known, so the fleet wins its matchup.
                forceBuilder: new ForceCompositionBuilder(entities,
                    new UnitCombatProfileCatalog(null, null, null, null), new AiWorldSnapshot(entities)),
                profileCatalog: catalog,
                counterModel: new EnemyCounterProductionModel(new NeutralShipClassMatchups()),
                intelRegistry: new TeamIntelRegistry(),
                owner: TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard).Get(TestPlayers.Enemy),
                stationPressure: new EnemyStationPressureTracker(),
                scheduler: scheduler,
                squadrons: new NoPatrolSquadronCommander(),
                secondStation: new SecondStationLevelModel(),
                fleetPlan: fleetPlan ?? NoFleetPlan(),
                incomeRate: new IncomeRateStub());

            strategy.Start();
            strategy.Tick(0f);
            scheduler.Step(0f);
        }

        /// <summary>No job list: production keeps its counter and balance paths (the fallback without open jobs).</summary>
        private static EnemyFleetPlanModel NoFleetPlan() => new EnemyFleetPlanModel(new TestFleetJobs());

        private sealed class IncomeRateStub : IIncomeRate
        {
            public float IncomePerSecond { get; set; }
        }

        [TestCase(EnemyProductionStrategy.MAX_ACTIVE_COMBAT_RESEARCH - 1, true)]
        [TestCase(EnemyProductionStrategy.MAX_ACTIVE_COMBAT_RESEARCH, false)]
        public void CombatResearch_WaitsWhileTheActiveLimitIsReached(int running, bool expectsResearch)
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Empire);

            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 5;
                FactionResearchModel research = new FactionResearchModel(CreateRoster(definition));
                foreach (ResearchType income in new[] { ResearchType.IncreasedProduction, ResearchType.IncreasedStationIncome })
                {
                    while (research.TryGetNextTier(income, out _))
                    {
                        research.Complete(income);
                    }
                }

                SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), MAX_UNIT_CAPACITY);
                EnemyUnitLimitModel unitLimitModel = new EnemyUnitLimitModel();
                ReserveEconomicFloor(factionModel, unitLimitModel, factionModel.MiningFactions.First().Value.MaxCount);
                ReserveDefensePlatform(factionModel, unitLimitModel);
                // With its capture wings out and no ships listed, the AI has no fleet to rebuild first.
                ReserveCaptureWings(factionModel, unitLimitModel);

                // The cheapest combat tiers are the ones running, so the next pick is another line.
                ResearchType[] combatLines = research.ResearchTypes
                    .Where(type => type is not (ResearchType.IncreasedProduction or ResearchType.IncreasedStationIncome))
                    .OrderBy(type => research.TryGetNextTier(type, out ResearchTierData tier) ? tier.FactionData.Price : 0)
                    .ToArray();
                var purchaseProcessor = new RecordingPurchaseProcessor();
                foreach (ResearchType line in combatLines.Take(running))
                {
                    purchaseProcessor.RunningBuilds.Add(line.ToString());
                }

                research.TryGetNextTier(combatLines[running], out ResearchTierData nextTier);

                // The money pays for the next tier only and stops short of a second station.
                var entities = new EntityLocator();
                var scheduler = new EnemyAiScheduler(new ReplayNotifier<BattleState>(BattleState.Running));
                scheduler.Initialize();
                var strategy = new EnemyProductionStrategy(
                    factionModel: factionModel,
                    research: research,
                    purchaseProcessor: purchaseProcessor,
                    requestFactory: new UnitRequestFactory(),
                    economyModel: new EconomyModelStub(nextTier.FactionData.Price),
                    stateProvider: new StateProviderStub(),
                    decisionModel: new EnemyProductionDecisionModel(),
                    unitLimitModel: unitLimitModel,
                    reinforcementData: reinforcementData,
                    enemyStructurePlacementService: new StructurePlacementServiceStub(),
                    productionAccess: new OperationalProductionAccess(),
                    forceBuilder: new ForceCompositionBuilder(entities,
                        new UnitCombatProfileCatalog(null, null, null, null), new AiWorldSnapshot(entities)),
                    profileCatalog: AddSquadronProfiles(new UnitCombatProfileCatalog(null, null, null, null), definition),
                    counterModel: new EnemyCounterProductionModel(new NeutralShipClassMatchups()),
                    intelRegistry: new TeamIntelRegistry(),
                    owner: TestPlayers.CreateDuel(EnemyAiDifficulty.Medium).Get(TestPlayers.Enemy),
                    stationPressure: new EnemyStationPressureTracker(),
                    scheduler: scheduler,
                    squadrons: new NoPatrolSquadronCommander(),
                    secondStation: new SecondStationLevelModel(),
                    fleetPlan: NoFleetPlan(),
                    incomeRate: new IncomeRateStub());

                strategy.Start();
                strategy.Tick(0f);
                scheduler.Step(0f);

                ResearchUnitRequest[] bought = purchaseProcessor.Purchases.OfType<ResearchUnitRequest>().ToArray();
                Assert.That(bought.Length, Is.EqualTo(expectsResearch ? 1 : 0),
                    string.Join(", ", purchaseProcessor.Purchases.Select(purchase => purchase.Id)));
                if (expectsResearch)
                {
                    Assert.That(bought[0].Key, Is.EqualTo(combatLines[running]));
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        [Test]
        public void StationIncomeResearch_WinsOverAvailableMiningResearch_AndQueuesOnce()
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Empire);

            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 5;
                FactionResearchModel research = new FactionResearchModel(CreateRoster(definition));
                SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), MAX_UNIT_CAPACITY);
                PlayerSlot owner = TestPlayers.CreateDuel(EnemyAiDifficulty.Medium).Get(TestPlayers.Enemy);
                EnemyUnitLimitModel unitLimitModel = new EnemyUnitLimitModel();
                ReserveEconomicFloor(factionModel, unitLimitModel, factionModel.MiningFactions.First().Value.MaxCount);
                ReserveDefensePlatform(factionModel, unitLimitModel);
                Assert.That(research.TryGetNextTier(ResearchType.IncreasedStationIncome, out ResearchTierData tier),
                    Is.True);

                // No ships are listed, so the minimum-fleet rule cannot claim the purchase.
                RecordingPurchaseProcessor purchaseProcessor = new RecordingPurchaseProcessor();
                var entities = new EntityLocator();
                var scheduler = new EnemyAiScheduler(new ReplayNotifier<BattleState>(BattleState.Running));
                scheduler.Initialize();
                EnemyProductionStrategy strategy = new EnemyProductionStrategy(
                    factionModel: factionModel,
                    research: research,
                    purchaseProcessor: purchaseProcessor,
                    requestFactory: new UnitRequestFactory(),
                    economyModel: new EconomyModelStub(tier.FactionData.Price),
                    stateProvider: new StateProviderStub(),
                    decisionModel: new EnemyProductionDecisionModel(),
                    unitLimitModel: unitLimitModel,
                    reinforcementData: reinforcementData,
                    enemyStructurePlacementService: new StructurePlacementServiceStub(),
                    productionAccess: new OperationalProductionAccess(),
                    forceBuilder: new ForceCompositionBuilder(entities,
                        new UnitCombatProfileCatalog(null, null, null, null), new AiWorldSnapshot(entities)),
                    profileCatalog: AddSquadronProfiles(new UnitCombatProfileCatalog(null, null, null, null), definition),
                    counterModel: new EnemyCounterProductionModel(new NeutralShipClassMatchups()),
                    intelRegistry: new TeamIntelRegistry(),
                    owner: owner, stationPressure: new EnemyStationPressureTracker(),
                    scheduler: scheduler,
                    squadrons: new NoPatrolSquadronCommander(),
                    secondStation: new SecondStationLevelModel(),
                    fleetPlan: NoFleetPlan(),
                    incomeRate: new IncomeRateStub());

                strategy.Start();
                strategy.Tick(0f);
                scheduler.Step(0f);

                Assert.That(purchaseProcessor.LastRequest, Is.TypeOf<ResearchUnitRequest>());
                ResearchUnitRequest request = (ResearchUnitRequest)purchaseProcessor.LastRequest;
                Assert.That(request.Key, Is.EqualTo(ResearchType.IncreasedStationIncome));
                Assert.That(request.Tier, Is.EqualTo(1));

                // While the tier is in progress its reservation keeps the AI from buying the line again.
                Assert.That(unitLimitModel.TryReserve(UnitLimitKey.From(request),
                    request.FactionData.MaxCount, request.FactionData.UnitCapacity, MAX_UNIT_CAPACITY), Is.True);
                strategy.Tick(10f);
                scheduler.Step(10f);

                Assert.That(purchaseProcessor.Purchases.OfType<ResearchUnitRequest>().Count(bought => bought.Key == request.Key),
                    Is.EqualTo(1));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        [TestCase(false, true)]
        [TestCase(true, true)]
        [TestCase(true, false)]
        public void CriticalStation_BuysTimelySquadronElseALateShip(bool hasUnlockedShip, bool timely)
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Republic,
                hasUnlockedShip ? new[] { ShipType.Arquitens } : Array.Empty<ShipType>());
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 5;
                SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), MAX_UNIT_CAPACITY);
                var catalog = new UnitCombatProfileCatalog(null, null, null, null);
                var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                    .GetField("_profiles", PRIVATE_INSTANCE).GetValue(catalog);
                float[] rates = new float[ForceComposition.ClassSlots];
                rates[(int)ShipClass.Capital] = 100f;
                var profile = new UnitCombatProfile(ShipClass.Bomber, 100f, 0f, rates,
                    new float[ForceComposition.ClassSlots], new float[ForceComposition.ClassSlots],
                    Array.Empty<UnitCombatProfile>());
                foreach (var ship in factionModel.ShipFactionData)
                {
                    SetBackingField(ship.Value, nameof(FactionData.BuildTime), 1000);
                    profiles.Add(UnitTypeId.Ship(ship.Key), profile);
                }
                foreach (var squadron in factionModel.SquadronFactionData)
                {
                    SetBackingField(squadron.Value, nameof(FactionData.BuildTime), timely ? 2 : 5);
                    profiles.Add(UnitTypeId.Squadron(squadron.Key), profile);
                }
                Assert.That(factionModel.SquadronFactionData.Count, Is.GreaterThan(0));
                var pressure = new EnemyStationPressureTracker();
                pressure.Update(1, 1000f, 1000f, 0f);
                pressure.Update(1, 499f, 1000f, 1f);
                pressure.Update(1, 490f, 1000f, 4f);
                Assert.That(pressure.IsStationCritical, Is.True);
                var limits = new EnemyUnitLimitModel();
                ReserveEconomicFloor(factionModel, limits, factionModel.MiningFactions.First().Value.MaxCount);
                var purchases = new RecordingPurchaseProcessor();
                var entities = new EntityLocator();
                var scheduler = new EnemyAiScheduler(new ReplayNotifier<BattleState>(BattleState.Running));
                scheduler.Initialize();
                var strategy = new EnemyProductionStrategy(
                    factionModel: factionModel,
                    research: CreateCompletedResearch(definition),
                    purchaseProcessor: purchases,
                    requestFactory: new UnitRequestFactory(),
                    economyModel: new EconomyModelStub(10000f),
                    stateProvider: new StateProviderStub(),
                    decisionModel: new EnemyProductionDecisionModel(),
                    unitLimitModel: limits,
                    reinforcementData: reinforcementData,
                    enemyStructurePlacementService: new StructurePlacementServiceStub(),
                    productionAccess: new OperationalProductionAccess(),
                    forceBuilder: new ForceCompositionBuilder(entities, catalog, new AiWorldSnapshot(entities)),
                    profileCatalog: catalog,
                    counterModel: new EnemyCounterProductionModel(new NeutralShipClassMatchups()),
                    intelRegistry: new TeamIntelRegistry(),
                    owner: TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard).Get(TestPlayers.Enemy),
                    stationPressure: pressure,
                    scheduler: scheduler,
                    squadrons: new NoPatrolSquadronCommander(),
                    secondStation: new SecondStationLevelModel(),
                    fleetPlan: NoFleetPlan(),
                    incomeRate: new IncomeRateStub());

                strategy.Start();
                strategy.Tick(0f);
                scheduler.Step(0f);

                if (timely)
                {
                    Assert.That(purchases.LastRequest, Is.TypeOf<SquadronUnitRequest>());
                }
                else
                {
                    // 2026-11-29 F4: nothing arrives in time → the quickest paid ship still defends the station.
                    Assert.That(purchases.LastRequest, Is.TypeOf<ShipUnitRequest>());
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        [Test]
        public void StationlessRecovery_DoesNotOrderAReplacementStation()
        {
            var reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Republic, Array.Empty<ShipType>());
            try
            {
                var purchases = new RecordingPurchaseProcessor();
                var scheduler = new EnemyAiScheduler(new ReplayNotifier<BattleState>(BattleState.Running));
                scheduler.Initialize();
                var strategy = new EnemyProductionStrategy(
                    factionModel: CreateFactionModel(definition), research: null,
                    purchaseProcessor: purchases, requestFactory: new UnitRequestFactory(),
                    economyModel: new EconomyModelStub(10000f), stateProvider: new StateProviderStub(),
                    decisionModel: new EnemyProductionDecisionModel(), unitLimitModel: new EnemyUnitLimitModel(),
                    reinforcementData: reinforcementData, enemyStructurePlacementService: new StructurePlacementServiceStub(),
                    productionAccess: new OperationalProductionAccess { CanProduce = false },
                    forceBuilder: null, profileCatalog: null, counterModel: null, intelRegistry: new TeamIntelRegistry(),
                    owner: TestPlayers.CreateDuel().Get(TestPlayers.Enemy), stationPressure: new EnemyStationPressureTracker(),
                    scheduler: scheduler,
                    squadrons: new NoPatrolSquadronCommander(),
                    secondStation: new SecondStationLevelModel(),
                    fleetPlan: NoFleetPlan(),
                    incomeRate: new IncomeRateStub());

                strategy.Start();
                strategy.Tick(0f);
                scheduler.Step(0f);

                Assert.That(purchases.RequestCount, Is.Zero);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        [TestCase(2, 0, false)]
        [TestCase(2, 2, false)]
        [TestCase(3, 0, false)]
        [TestCase(3, 0, true)]
        public void Level1Corvette_IsNeverBoughtFromLevelTwo(
            int level, int reservedCorvettes, bool stationCritical)
        {
            var reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.C9979, ShipType.Munificent);
            try
            {
                SetBackingField(definition.Ships[ShipType.C9979], nameof(FactionData.AvailableLevel), 1);
                SetBackingField(definition.Ships[ShipType.C9979], nameof(FactionData.Price), 1200);
                SetBackingField(definition.Ships[ShipType.Munificent], nameof(FactionData.AvailableLevel), 2);
                SetBackingField(definition.Ships[ShipType.Munificent], nameof(FactionData.Price), 3000);
                SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), MAX_UNIT_CAPACITY);

                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = level;
                var limits = new EnemyUnitLimitModel();
                ReserveEconomicFloor(factionModel, limits, factionModel.MiningFactions.First().Value.MaxCount);
                ReserveDefensePlatform(factionModel, limits);
                ReserveCaptureWings(factionModel, limits);
                FactionData c9979 = factionModel.ShipFactionData[ShipType.C9979];
                for (int i = 0; i < reservedCorvettes; i++)
                {
                    limits.Adopt(GetUnitId<ShipUnitRequest>(ShipType.C9979.ToString()), c9979.UnitCapacity);
                }

                var catalog = new UnitCombatProfileCatalog(null, null, null, null);
                var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                    .GetField("_profiles", PRIVATE_INSTANCE).GetValue(catalog);
                float[] rates = new float[ForceComposition.ClassSlots];
                rates[(int)ShipClass.Frigate] = 10f;
                profiles[UnitTypeId.Ship(ShipType.C9979)] = new UnitCombatProfile(
                    ShipClass.Corvette, 100f, 0f, rates, new float[ForceComposition.ClassSlots],
                    new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>());
                profiles[UnitTypeId.Ship(ShipType.Munificent)] = new UnitCombatProfile(
                    ShipClass.Frigate, 300f, 0f, rates, new float[ForceComposition.ClassSlots],
                    new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>());
                AddSquadronProfiles(catalog, definition);

                var purchases = new RecordingPurchaseProcessor();
                var entities = new EntityLocator();
                var scheduler = new EnemyAiScheduler(new ReplayNotifier<BattleState>(BattleState.Running));
                scheduler.Initialize();
                var pressure = new EnemyStationPressureTracker();
                if (stationCritical)
                {
                    pressure.Update(1, 1000f, 1000f, 0f);
                    pressure.Update(1, 499f, 1000f, 1f);
                    pressure.Update(1, 490f, 1000f, 4f);
                }
                // Enough for C-9979 (1200), not enough for Munificent (3000): must save rather than buy C-9979.
                var strategy = new EnemyProductionStrategy(
                    factionModel: factionModel,
                    research: CreateCompletedResearch(definition),
                    purchaseProcessor: purchases,
                    requestFactory: new UnitRequestFactory(),
                    economyModel: new EconomyModelStub(1500f),
                    stateProvider: new StateProviderStub(),
                    decisionModel: new EnemyProductionDecisionModel(),
                    unitLimitModel: limits,
                    reinforcementData: reinforcementData,
                    enemyStructurePlacementService: new StructurePlacementServiceStub(),
                    productionAccess: new OperationalProductionAccess(),
                    forceBuilder: new ForceCompositionBuilder(entities, catalog, new AiWorldSnapshot(entities)),
                    profileCatalog: catalog,
                    counterModel: new EnemyCounterProductionModel(new NeutralShipClassMatchups()),
                    intelRegistry: new TeamIntelRegistry(),
                    owner: TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard).Get(TestPlayers.Enemy),
                    stationPressure: pressure,
                    scheduler: scheduler,
                    squadrons: new NoPatrolSquadronCommander(),
                    secondStation: new SecondStationLevelModel(),
                    fleetPlan: NoFleetPlan(),
                    incomeRate: new IncomeRateStub());

                strategy.Start();
                strategy.Tick(0f);
                scheduler.Step(0f);

                Assert.That(pressure.IsStationCritical, Is.EqualTo(stationCritical));
                Assert.That(purchases.Purchases.OfType<ShipUnitRequest>().Any(ship => ship.Key == ShipType.C9979),
                    Is.False, "A level-1 corvette is never bought from level 2, a station emergency included.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        private static void ReserveEconomicFloor(
            EnemyFactionModel factionModel,
            EnemyUnitLimitModel unitLimitModel,
            int minimumMiningFacilities)
        {
            KeyValuePair<MiningFacilityType, FactionData> mining = factionModel.MiningFactions.First();
            FactionData miningData = mining.Value;
            for (int i = 0; i < minimumMiningFacilities; i++)
            {
                Assert.That(
                    unitLimitModel.TryReserve(
                        GetUnitId<MiningFacilityUnitRequest>(
                            mining.Key.ToString()),
                        miningData.MaxCount,
                        miningData.UnitCapacity,
                        MAX_UNIT_CAPACITY),
                    Is.True);
            }
        }

        private static void ReserveCaptureWings(EnemyFactionModel model, EnemyUnitLimitModel limits)
        {
            var wing = model.SquadronFactionData.First();
            for (int i = 0; i < 3; i++)
            {
                limits.Adopt(UnitLimitKey.For<SquadronUnitRequest>(wing.Key.ToString()), wing.Value.UnitCapacity);
            }
        }

        private static void ReserveDefensePlatform(
            EnemyFactionModel factionModel,
            EnemyUnitLimitModel unitLimitModel)
        {
            foreach (KeyValuePair<DefendPlatformType, FactionData> option
                     in factionModel.DefendPlatforms)
            {
                Assert.That(
                    unitLimitModel.TryReserve(
                        GetUnitId<DefendPlatformUnitRequest>(option.Key.ToString()),
                        option.Value.MaxCount,
                        option.Value.UnitCapacity,
                        MAX_UNIT_CAPACITY),
                    Is.True);
                return;
            }

            Assert.Fail("Expected at least one defense platform option.");
        }

        private static UnitLimitKey GetUnitId<TRequest>(string requestId)
        {
            return UnitLimitKey.For<TRequest>(requestId);
        }

        /// <summary>
        /// Copies the faction so tests may edit its data, keeping only the given ships so new
        /// units or rebalanced stats in the live catalog do not change which ship wins.
        /// </summary>
        // W6: capture wings are the cheapest fighter; an interceptor builds beside them only when money left after
        // the mandatory bill pays for it.
        [TestCase(true)]
        [TestCase(false)]
        public void CaptureWings_AreTheCheapestFighter_PlusAnInterceptorOnlyWithSpareMoney(bool spareMoney)
        {
            var reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.PatrolFrigate, ShipType.C9979);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                // The two cheapest level-1 wings: the cheaper one is the fighter, the dearer one the interceptor.
                List<KeyValuePair<SquadronType, FactionData>> wings = factionModel.SquadronFactionData
                    .Where(wing => wing.Value.AvailableLevel <= 1).OrderBy(wing => wing.Value.Price).Take(2).ToList();
                Assume.That(wings.Count, Is.EqualTo(2));
                Assume.That(wings[1].Value.Price, Is.GreaterThan(wings[0].Value.Price));
                UnitCombatProfileCatalog catalog = UniformValueCatalog(definition, ShipClass.Corvette);
                var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                    .GetField("_profiles", PRIVATE_INSTANCE).GetValue(catalog);
                foreach (SquadronType squadron in definition.Squadrons.Keys)
                {
                    ShipClass wingClass = squadron == wings[0].Key ? ShipClass.Fighter
                        : squadron == wings[1].Key ? ShipClass.Interceptor : ShipClass.Bomber;
                    profiles[UnitTypeId.Squadron(squadron)] = new UnitCombatProfile(wingClass, 100f, 0f,
                        new float[ForceComposition.ClassSlots], new float[ForceComposition.ClassSlots],
                        new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>());
                }
                var unitLimits = new EnemyUnitLimitModel();
                foreach (KeyValuePair<MiningFacilityType, FactionData> mining in factionModel.MiningFactions)
                {
                    for (int i = 0; i < mining.Value.MaxCount; i++)
                    {
                        unitLimits.Adopt(UnitLimitKey.For<MiningFacilityUnitRequest>(mining.Key.ToString()),
                            mining.Value.UnitCapacity);
                    }
                }

                SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), MAX_UNIT_CAPACITY);
                // The station upgrade is already building, so wings are the only purchase left.
                var purchases = new RecordingPurchaseProcessor { IsUpgradingStation = true };
                float money = spareMoney ? 100f * wings[1].Value.Price : wings[1].Value.Price - 1f;
                var entities = new EntityLocator();
                var scheduler = new EnemyAiScheduler(new ReplayNotifier<BattleState>(BattleState.Running));
                scheduler.Initialize();
                var strategy = new EnemyProductionStrategy(
                    factionModel: factionModel,
                    research: CreateCompletedResearch(definition),
                    purchaseProcessor: purchases,
                    requestFactory: new UnitRequestFactory(),
                    economyModel: new EconomyModelStub(money),
                    stateProvider: new StateProviderStub(),
                    decisionModel: new EnemyProductionDecisionModel(),
                    unitLimitModel: unitLimits,
                    reinforcementData: reinforcementData,
                    enemyStructurePlacementService: new StructurePlacementServiceStub(),
                    productionAccess: new OperationalProductionAccess(),
                    forceBuilder: new ForceCompositionBuilder(entities, catalog, new AiWorldSnapshot(entities)),
                    profileCatalog: catalog,
                    counterModel: null,
                    intelRegistry: new TeamIntelRegistry(),
                    owner: TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard).Get(TestPlayers.Enemy),
                    stationPressure: new EnemyStationPressureTracker(),
                    scheduler: scheduler,
                    squadrons: new NoPatrolSquadronCommander(),
                    secondStation: new SecondStationLevelModel(),
                    fleetPlan: NoFleetPlan(),
                    incomeRate: new IncomeRateStub());

                strategy.Start();
                scheduler.Step(10f);

                List<SquadronType> bought = purchases.Purchases.OfType<SquadronUnitRequest>()
                    .Select(request => request.Key).ToList();
                Assert.That(bought.FirstOrDefault(), Is.EqualTo(wings[0].Key), "The capture wing is the cheapest fighter.");
                Assert.That(bought.Contains(wings[1].Key), Is.EqualTo(spareMoney));
                Assert.That(bought.Count(key => key != wings[0].Key && key != wings[1].Key), Is.Zero);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // G8 (2026-11-30): a rich AI with its minimum fleet buys an available hero wing outside the wing cap; below the
        // minimum fleet it buys ships first.
        [TestCase(true)]
        [TestCase(false)]
        public void HeroWing_IsBoughtOnceTheMinimumFleetStands(bool hasMinimumFleet)
        {
            var reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Empire, ShipType.Tartan);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 5;
                SquadronType hero = definition.Squadrons.Keys.FirstOrDefault(key =>
                    key == SquadronType.DarthVaderTIEAdvanced || key == SquadronType.BobaFettSlaveI);
                Assume.That(definition.Squadrons.ContainsKey(hero), "The Empire fields a hero wing.");
                UnitCombatProfileCatalog catalog = UniformValueCatalog(definition);
                var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                    .GetField("_profiles", PRIVATE_INSTANCE).GetValue(catalog);
                profiles[UnitTypeId.Squadron(hero)] = new UnitCombatProfile(ShipClass.HeroStrikecraft, 100f, 0f,
                    new float[ForceComposition.ClassSlots], new float[ForceComposition.ClassSlots],
                    new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>());
                var unitLimits = new EnemyUnitLimitModel();
                FactionData tartan = definition.Ships[ShipType.Tartan];
                if (hasMinimumFleet)
                {
                    for (int i = 0; i < 3; i++)
                    {
                        unitLimits.Adopt(UnitLimitKey.For<ShipUnitRequest>(ShipType.Tartan.ToString()), tartan.UnitCapacity);
                    }
                }

                SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), MAX_UNIT_CAPACITY);
                var purchases = new RecordingPurchaseProcessor { IsUpgradingStation = true };
                var entities = new EntityLocator();
                var scheduler = new EnemyAiScheduler(new ReplayNotifier<BattleState>(BattleState.Running));
                scheduler.Initialize();
                var strategy = new EnemyProductionStrategy(
                    factionModel: factionModel,
                    research: CreateCompletedResearch(definition),
                    purchaseProcessor: purchases,
                    requestFactory: new UnitRequestFactory(),
                    economyModel: new EconomyModelStub(1000000f),
                    stateProvider: new StateProviderStub(),
                    decisionModel: new EnemyProductionDecisionModel(),
                    unitLimitModel: unitLimits,
                    reinforcementData: reinforcementData,
                    enemyStructurePlacementService: new StructurePlacementServiceStub(),
                    productionAccess: new OperationalProductionAccess(),
                    forceBuilder: new ForceCompositionBuilder(entities, catalog, new AiWorldSnapshot(entities)),
                    profileCatalog: catalog,
                    counterModel: null,
                    intelRegistry: new TeamIntelRegistry(),
                    owner: TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard).Get(TestPlayers.Enemy),
                    stationPressure: new EnemyStationPressureTracker(),
                    scheduler: scheduler,
                    squadrons: new NoPatrolSquadronCommander(),
                    secondStation: new SecondStationLevelModel(),
                    fleetPlan: NoFleetPlan(),
                    incomeRate: new IncomeRateStub());

                strategy.Start();
                scheduler.Step(10f);

                bool firstIsHero = purchases.Purchases.FirstOrDefault() is SquadronUnitRequest first && first.Key == hero;
                Assert.That(firstIsHero, Is.EqualTo(hasMinimumFleet));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // P5 (user 2026-12-09): hero wings never capture, so they count neither as capture wings nor toward the wing
        // cap: an AI with two fighter wings and its hero wings still buys the capture wing its target asks for.
        [Test]
        public void HeroWings_DoNotCountAsCaptureWings()
        {
            var reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Empire, ShipType.Tartan);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 5;
                SquadronType[] heroes = definition.Squadrons.Keys.Where(key =>
                    key == SquadronType.DarthVaderTIEAdvanced || key == SquadronType.BobaFettSlaveI).ToArray();
                Assume.That(heroes, Is.Not.Empty, "The Empire fields a hero wing.");
                SquadronType fighter = definition.Squadrons.Keys.First(key => Array.IndexOf(heroes, key) < 0);
                UnitCombatProfileCatalog catalog = UniformValueCatalog(definition);
                var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                    .GetField("_profiles", PRIVATE_INSTANCE).GetValue(catalog);
                var unitLimits = new EnemyUnitLimitModel();
                foreach (SquadronType hero in heroes)
                {
                    profiles[UnitTypeId.Squadron(hero)] = new UnitCombatProfile(ShipClass.HeroStrikecraft, 100f, 0f,
                        new float[ForceComposition.ClassSlots], new float[ForceComposition.ClassSlots],
                        new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>());
                    unitLimits.Adopt(UnitLimitKey.For<SquadronUnitRequest>(hero.ToString()),
                        definition.Squadrons[hero].UnitCapacity);
                }

                // Two capture wings, one short of the capture wing target (3 on a map without expansion zones); with
                // the hero wings the old count reached it.
                for (int i = 0; i < 2; i++)
                {
                    unitLimits.Adopt(UnitLimitKey.For<SquadronUnitRequest>(fighter.ToString()),
                        definition.Squadrons[fighter].UnitCapacity);
                }

                FactionData tartan = definition.Ships[ShipType.Tartan];
                for (int i = 0; i < 3; i++)
                {
                    unitLimits.Adopt(UnitLimitKey.For<ShipUnitRequest>(ShipType.Tartan.ToString()), tartan.UnitCapacity);
                }

                // Every mine stands: a missing mine would take the tick before any wing.
                foreach (KeyValuePair<MiningFacilityType, FactionData> mining in factionModel.MiningFactions)
                {
                    for (int i = 0; i < mining.Value.MaxCount; i++)
                    {
                        unitLimits.Adopt(UnitLimitKey.For<MiningFacilityUnitRequest>(mining.Key.ToString()),
                            mining.Value.UnitCapacity);
                    }
                }

                SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), MAX_UNIT_CAPACITY);
                var purchases = new RecordingPurchaseProcessor { IsUpgradingStation = true };
                var entities = new EntityLocator();
                var scheduler = new EnemyAiScheduler(new ReplayNotifier<BattleState>(BattleState.Running));
                scheduler.Initialize();
                var strategy = new EnemyProductionStrategy(
                    factionModel: factionModel,
                    research: CreateCompletedResearch(definition),
                    purchaseProcessor: purchases,
                    requestFactory: new UnitRequestFactory(),
                    economyModel: new EconomyModelStub(1000000f),
                    stateProvider: new StateProviderStub(),
                    decisionModel: new EnemyProductionDecisionModel(),
                    unitLimitModel: unitLimits,
                    reinforcementData: reinforcementData,
                    enemyStructurePlacementService: new StructurePlacementServiceStub(),
                    productionAccess: new OperationalProductionAccess(),
                    forceBuilder: new ForceCompositionBuilder(entities, catalog, new AiWorldSnapshot(entities)),
                    profileCatalog: catalog,
                    counterModel: null,
                    intelRegistry: new TeamIntelRegistry(),
                    owner: TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard).Get(TestPlayers.Enemy),
                    stationPressure: new EnemyStationPressureTracker(),
                    scheduler: scheduler,
                    squadrons: new NoPatrolSquadronCommander(),
                    secondStation: new SecondStationLevelModel(),
                    fleetPlan: NoFleetPlan(),
                    incomeRate: new IncomeRateStub());

                strategy.Start();
                scheduler.Step(10f);

                Assert.That(purchases.Purchases.OfType<SquadronUnitRequest>()
                    .Any(request => Array.IndexOf(heroes, request.Key) < 0), Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }


        // P6 (user 2026-12-09): the Republic buys its one cloaked scout once the minimum fleet stands, never a second
        // while one is alive or queued, and waits the rebuy hold (rule 8) after losing it.
        [Test]
        public void StealthScout_IsBoughtOnce_AndRebuiltOnlyAfterTheHold()
        {
            using var scene = new StealthScoutScene(hasData: true);
            scene.AdoptMinimumFleet();
            new BattleClock(null).Restore(0f);

            scene.Step();
            Assert.That(scene.ScoutPurchases, Is.EqualTo(1));

            scene.SetScoutReserved(true);
            scene.Step();
            Assert.That(scene.ScoutPurchases, Is.EqualTo(1), "One scout alive or queued: no second.");

            scene.SetScoutReserved(false);
            new BattleClock(null).Restore(10f);
            scene.Step();
            Assert.That(scene.ScoutPurchases, Is.EqualTo(1), "The rebuy waits after the loss.");

            new BattleClock(null).Restore(10f + EnemyStealthScoutPurchase.REBUY_HOLD_SECONDS + 1f);
            scene.Step();
            Assert.That(scene.ScoutPurchases, Is.EqualTo(2));
        }

        // P6: no scout without the faction's data, below the minimum fleet or while the station is critical.
        [TestCase("noData")]
        [TestCase("minimumFleet")]
        [TestCase("critical")]
        public void StealthScout_IsNotBought(string blocker)
        {
            using var scene = new StealthScoutScene(hasData: blocker != "noData");
            if (blocker != "minimumFleet")
            {
                scene.AdoptMinimumFleet();
            }

            if (blocker == "critical")
            {
                scene.Pressure.Update(1, 1000f, 1000f, 0f);
                scene.Pressure.Update(1, 499f, 1000f, 1f);
                scene.Pressure.Update(1, 490f, 1000f, 4f);
                Assume.That(scene.Pressure.IsStationCritical, Is.True);
            }

            new BattleClock(null).Restore(0f);
            scene.Step();

            Assert.That(scene.ScoutPurchases, Is.EqualTo(0));
        }

        /// <summary>
        /// A rich level-5 Republic AI with the stealth corvette and Venators only (no wings, so no hero wing buys first).
        /// Without data the faction's fleet jobs asset is swapped for an empty one.
        /// </summary>
        private sealed class StealthScoutScene : IDisposable
        {
            public const ShipType SCOUT = ShipType.StealthCorvette;

            private readonly ReinforcementData _reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            private readonly FactionDefinition _definition;
            private readonly FleetJobsData _emptyJobs;
            private readonly EnemyAiScheduler _scheduler;
            private readonly EnemyProductionStrategy _strategy;
            private readonly RecordingPurchaseProcessor _purchases = new RecordingPurchaseProcessor { IsUpgradingStation = true };

            public EnemyUnitLimitModel Limits { get; } = new EnemyUnitLimitModel();
            public EnemyStationPressureTracker Pressure { get; } = new EnemyStationPressureTracker();
            public int ScoutPurchases => _purchases.Purchases.Count(request =>
                request is ShipUnitRequest ship && ship.Key == SCOUT);

            public StealthScoutScene(bool hasData)
            {
                _definition = CopyDefinition(FactionType.Republic, SCOUT, ShipType.Venator);
                foreach (SquadronType squadron in new List<SquadronType>(_definition.Squadrons.Keys))
                {
                    _definition.Squadrons.Remove(squadron);
                }

                if (!hasData)
                {
                    _emptyJobs = ScriptableObject.CreateInstance<FleetJobsData>();
                    typeof(FactionDefinition).GetField("fleetJobs", PRIVATE_INSTANCE).SetValue(_definition, _emptyJobs);
                }

                EnemyFactionModel factionModel = CreateFactionModel(_definition);
                factionModel.CurrentLevel = 5;
                SetBackingField(_reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), MAX_UNIT_CAPACITY);
                UnitCombatProfileCatalog catalog = UniformValueCatalog(_definition);
                var entities = new EntityLocator();
                _scheduler = new EnemyAiScheduler(new ReplayNotifier<BattleState>(BattleState.Running));
                _scheduler.Initialize();
                _strategy = new EnemyProductionStrategy(
                    factionModel: factionModel,
                    research: CreateCompletedResearch(_definition),
                    purchaseProcessor: _purchases,
                    requestFactory: new UnitRequestFactory(),
                    economyModel: new EconomyModelStub(1000000f),
                    stateProvider: new StateProviderStub(),
                    decisionModel: new EnemyProductionDecisionModel(),
                    unitLimitModel: Limits,
                    reinforcementData: _reinforcementData,
                    enemyStructurePlacementService: new StructurePlacementServiceStub(),
                    productionAccess: new OperationalProductionAccess(),
                    forceBuilder: new ForceCompositionBuilder(entities, catalog, new AiWorldSnapshot(entities)),
                    profileCatalog: catalog,
                    // The critical path's counter pick reads the matchups.
                    counterModel: new EnemyCounterProductionModel(new NeutralShipClassMatchups()),
                    intelRegistry: new TeamIntelRegistry(),
                    owner: TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard).Get(TestPlayers.Enemy),
                    stationPressure: Pressure,
                    scheduler: _scheduler,
                    squadrons: new NoPatrolSquadronCommander(),
                    secondStation: new SecondStationLevelModel(),
                    fleetPlan: NoFleetPlan(),
                    incomeRate: new IncomeRateStub());
                _strategy.Start();
            }

            public int ScoutCapacity => _definition.Ships[SCOUT].UnitCapacity;

            public void AdoptMinimumFleet()
            {
                for (int i = 0; i < 3; i++)
                {
                    Limits.Adopt(UnitLimitKey.For<ShipUnitRequest>(ShipType.Venator.ToString()),
                        _definition.Ships[ShipType.Venator].UnitCapacity);
                }
            }

            /// <summary>The scout is alive or queued (true), or gone (false).</summary>
            public void SetScoutReserved(bool reserved)
            {
                UnitLimitKey key = UnitLimitKey.For<ShipUnitRequest>(SCOUT.ToString());
                if (reserved)
                {
                    Limits.Adopt(key, ScoutCapacity);
                }
                else
                {
                    Limits.Release(key, ScoutCapacity);
                }
            }

            public void Step() => _scheduler.Step(10f);

            public void Dispose()
            {
                _scheduler.LateDispose();
                UnityEngine.Object.DestroyImmediate(_reinforcementData);
                UnityEngine.Object.DestroyImmediate(_definition);
                if (_emptyJobs != null)
                {
                    UnityEngine.Object.DestroyImmediate(_emptyJobs);
                }
            }
        }

        // W1: a standing second station below the main station's level gets its next upgrade; at the main level it gets none.
        [TestCase(1, true)]
        [TestCase(3, false)]
        public void SecondStationBelowTheMainLevel_IsUpgraded(int secondLevel, bool expectUpgrade)
        {
            var reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.PatrolFrigate, ShipType.C9979);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 3;
                factionModel.AdditionalStationsBuilt = 1;
                var secondStation = new SecondStationLevelModel { IsBuilt = true, CurrentLevel = secondLevel };
                var unitLimits = new EnemyUnitLimitModel();
                foreach (KeyValuePair<MiningFacilityType, FactionData> mining in factionModel.MiningFactions)
                {
                    for (int i = 0; i < mining.Value.MaxCount; i++)
                    {
                        unitLimits.Adopt(UnitLimitKey.For<MiningFacilityUnitRequest>(mining.Key.ToString()),
                            mining.Value.UnitCapacity);
                    }
                }

                SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), MAX_UNIT_CAPACITY);
                var purchases = new RecordingPurchaseProcessor { IsUpgradingStation = true };
                UnitCombatProfileCatalog catalog = UniformValueCatalog(definition);
                var entities = new EntityLocator();
                var scheduler = new EnemyAiScheduler(new ReplayNotifier<BattleState>(BattleState.Running));
                scheduler.Initialize();
                var strategy = new EnemyProductionStrategy(
                    factionModel: factionModel,
                    research: CreateCompletedResearch(definition),
                    purchaseProcessor: purchases,
                    requestFactory: new UnitRequestFactory(),
                    economyModel: new EconomyModelStub(1000000f),
                    stateProvider: new StateProviderStub(),
                    decisionModel: new EnemyProductionDecisionModel(),
                    unitLimitModel: unitLimits,
                    reinforcementData: reinforcementData,
                    enemyStructurePlacementService: new StructurePlacementServiceStub(),
                    productionAccess: new OperationalProductionAccess(),
                    forceBuilder: new ForceCompositionBuilder(entities, catalog, new AiWorldSnapshot(entities)),
                    profileCatalog: catalog,
                    counterModel: new EnemyCounterProductionModel(new NeutralShipClassMatchups()),
                    intelRegistry: new TeamIntelRegistry(),
                    owner: TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard).Get(TestPlayers.Enemy),
                    stationPressure: new EnemyStationPressureTracker(),
                    scheduler: scheduler,
                    squadrons: new NoPatrolSquadronCommander(),
                    secondStation: secondStation,
                    fleetPlan: NoFleetPlan(),
                    incomeRate: new IncomeRateStub());

                strategy.Start();
                scheduler.Step(10f);

                List<SecondStationLevelUnitRequest> upgrades =
                    purchases.Purchases.OfType<SecondStationLevelUnitRequest>().ToList();
                Assert.That(upgrades.Count, Is.EqualTo(expectUpgrade ? 1 : 0));
                if (expectUpgrade)
                {
                    Assert.That(upgrades[0].Level, Is.EqualTo(secondLevel), "The next level is bought.");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // Tick order, early returns and memory between ticks of one production evaluation (Enemy AI layers, step 7).

        // A due patrol wing takes the tick (it runs before the heroes); the hero wing is bought on the next tick while
        // the patrol wing waits for its retry.
        [Test]
        public void TickOrder_PatrolWingTakesTheTick_TheHeroWingFollowsOnTheNextTick()
        {
            var reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Empire, ShipType.Tartan);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 5;
                SquadronType hero = definition.Squadrons.Keys.FirstOrDefault(key =>
                    key == SquadronType.DarthVaderTIEAdvanced || key == SquadronType.BobaFettSlaveI);
                Assume.That(definition.Squadrons.ContainsKey(hero), "The Empire fields a hero wing.");
                UnitCombatProfileCatalog catalog = UniformValueCatalog(definition);
                var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                    .GetField("_profiles", PRIVATE_INSTANCE).GetValue(catalog);
                profiles[UnitTypeId.Squadron(hero)] = new UnitCombatProfile(ShipClass.HeroStrikecraft, 100f, 0f,
                    new float[ForceComposition.ClassSlots], new float[ForceComposition.ClassSlots],
                    new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>());
                var limits = new EnemyUnitLimitModel();
                AdoptShips(limits, ShipType.Tartan, definition.Ships[ShipType.Tartan], 3);
                SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), MAX_UNIT_CAPACITY);
                var purchases = new RecordingPurchaseProcessor { IsUpgradingStation = true };
                EnemyAiScheduler scheduler = StartStrategy(definition, factionModel, limits, reinforcementData,
                    1000000f, purchases, new StructurePlacementServiceStub(), catalog, out _,
                    squadrons: new PatrolWingCommander { NeedsPatrolWing = true });

                scheduler.Step(TICK_SECONDS);
                Assert.That(purchases.RequestCount, Is.EqualTo(1), PurchaseIds(purchases));
                Assert.That(purchases.LastRequest, Is.TypeOf<SquadronUnitRequest>());
                Assert.That(((SquadronUnitRequest)purchases.LastRequest).Key, Is.Not.EqualTo(hero),
                    "The patrol wing, not the hero wing.");

                scheduler.Step(TICK_SECONDS);
                Assert.That(purchases.RequestCount, Is.EqualTo(2), PurchaseIds(purchases));
                Assert.That(((SquadronUnitRequest)purchases.LastRequest).Key, Is.EqualTo(hero));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // One owner (user 2026-12-09): hero ships left EnemyHeroPurchase; a tick that does not use the fleet plan buys no
        // hero ship, whatever the money.
        [TestCase(true)]
        [TestCase(false)]
        public void HeroShip_IsNeverBoughtOutsideTheFleetPlan(bool fleetEmergency)
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Empire, ShipType.VictoryI, ShipType.Devastator);
            SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), 1000);
            try
            {
                Assume.That(definition.Ships[ShipType.Devastator].IsHero, "Devastator is an Empire hero ship.");
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 5;
                var limits = new EnemyUnitLimitModel();
                ReserveEconomicFloor(factionModel, limits, factionModel.MiningFactions.First().Value.MaxCount);
                ReserveDefensePlatform(factionModel, limits);
                ReserveCaptureWings(factionModel, limits);
                AdoptShips(limits, ShipType.VictoryI, definition.Ships[ShipType.VictoryI], 3);
                // No job list (plan off: noJobs), or a job list with the hero beside a fleet emergency (plan off:
                // emergency): the fallback and counter paths buy, and they refuse heroes.
                EnemyFleetPlanModel fleetPlan = fleetEmergency
                    ? new EnemyFleetPlanModel(new TestFleetJobs()
                        .Add(FleetJob.CapitalCarrier, FleetJobGrade.Quality, UnitTypeId.Ship(ShipType.Devastator))
                        .Add(FleetJob.Line, FleetJobGrade.Cheap, UnitTypeId.Ship(ShipType.VictoryI))
                        .Count(FleetBudgetTier.Poor, FleetJob.Line, 6))
                    : null;
                var purchases = new RecordingPurchaseProcessor { IsUpgradingStation = true };

                RunOneEvaluation(definition, factionModel, limits, reinforcementData, 1000000f, purchases,
                    new StructurePlacementServiceStub(), new OperationalProductionAccess(),
                    UniformValueCatalog(definition), new StateProviderStub { FleetEmergency = fleetEmergency },
                    fleetPlan);

                Assert.That(purchases.Purchases.OfType<ShipUnitRequest>().Any(ship => ship.Key == ShipType.Devastator),
                    Is.False, PurchaseIds(purchases));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // The defense selection reads last tick's cap flag: after a tick at the unit cap the next tick skips the tier
        // interval its own platform started and buys the same platform type again.
        [Test]
        public void CapFlag_TheTickAfterTheUnitCapSelectsTheSamePlatformTierAgain()
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition =
                CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 5;
                var limits = new EnemyUnitLimitModel();
                ReserveEconomicFloor(factionModel, limits, factionModel.MiningFactions.First().Value.MaxCount);
                ReserveDefensePlatform(factionModel, limits);
                ReserveCaptureWings(factionModel, limits);
                FillToTheUnitCap(factionModel, limits, reinforcementData);
                var purchases = new RecordingPurchaseProcessor();
                EnemyAiScheduler scheduler = StartStrategy(definition, factionModel, limits, reinforcementData, 1e7f,
                    purchases, new OpenDefensePlacement(), UniformValueCatalog(definition), out _);

                scheduler.Step(TICK_SECONDS);
                DefendPlatformUnitRequest[] first = purchases.Purchases.OfType<DefendPlatformUnitRequest>().ToArray();
                Assert.That(first.Length, Is.EqualTo(1), PurchaseIds(purchases));
                Assert.That(factionModel.IsAtUnitCap, Is.True);

                scheduler.Step(TICK_SECONDS);
                DefendPlatformUnitRequest[] both = purchases.Purchases.OfType<DefendPlatformUnitRequest>().ToArray();
                Assert.That(both.Length, Is.EqualTo(2), PurchaseIds(purchases));
                Assert.That(both[1].Key, Is.EqualTo(first[0].Key));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // The ally-siege gate reads last tick's cap flag: with a platform in progress it stays shut on the first tick at
        // the unit cap (the main path still buys a platform) and opens on the next tick.
        [Test]
        public void CapFlag_TheAllySiegeGateOpensOnTheTickAfterTheUnitCap()
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition =
                CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 5;
                var limits = new EnemyUnitLimitModel();
                ReserveEconomicFloor(factionModel, limits, factionModel.MiningFactions.First().Value.MaxCount);
                ReserveDefensePlatform(factionModel, limits);
                ReserveCaptureWings(factionModel, limits);
                FillToTheUnitCap(factionModel, limits, reinforcementData);
                var purchases = new RecordingPurchaseProcessor { HasPlatformInProgress = true };
                var placement = new CountingPlacement { HasAllySiegePosition = true };
                EnemyAiScheduler scheduler = StartStrategy(definition, factionModel, limits, reinforcementData, 1e7f,
                    purchases, placement, UniformValueCatalog(definition), out _);

                scheduler.Step(TICK_SECONDS);
                Assert.That(placement.AllySiegeSearches, Is.Zero);
                Assert.That(factionModel.IsAtUnitCap, Is.True);
                Assert.That(purchases.Purchases.OfType<DefendPlatformUnitRequest>().Count(), Is.EqualTo(1),
                    PurchaseIds(purchases));

                scheduler.Step(TICK_SECONDS);
                Assert.That(placement.AllySiegeSearches, Is.GreaterThan(0));
                Assert.That(purchases.Purchases.OfType<DefendPlatformUnitRequest>().Count(), Is.EqualTo(2),
                    PurchaseIds(purchases));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // An early return (here the patrol wing) skips the faction outputs and the defense reserve: they keep last
        // tick's values.
        [Test]
        public void EarlyReturn_KeepsLastTicksFactionOutputsAndDefenseReserve()
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition =
                CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 5;
                SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), 1000);
                var limits = new EnemyUnitLimitModel();
                ReserveEconomicFloor(factionModel, limits, factionModel.MiningFactions.First().Value.MaxCount);
                ReserveDefensePlatform(factionModel, limits);
                ReserveCaptureWings(factionModel, limits);
                AdoptShips(limits, ShipType.Munificent, factionModel.ShipFactionData[ShipType.Munificent], 10);
                var purchases = new RecordingPurchaseProcessor();
                var squadrons = new PatrolWingCommander();
                EnemyAiScheduler scheduler = StartStrategy(definition, factionModel, limits, reinforcementData, 1e7f,
                    purchases, new OpenDefensePlacement(), UniformValueCatalog(definition),
                    out EnemyProductionStrategy strategy, squadrons: squadrons);

                scheduler.Step(TICK_SECONDS);
                Assert.That(purchases.RequestCount, Is.GreaterThan(0));
                float reserve = strategy.DefenseReserve;
                Assert.That(reserve, Is.GreaterThan(0f), "A full tick sets the reserve to its purchase.");
                // Values no full tick of this setup writes.
                bool atCap = !factionModel.IsAtUnitCap;
                bool surplus = !factionModel.HasAssaultSurplus;
                factionModel.IsAtUnitCap = atCap;
                factionModel.HasAssaultSurplus = surplus;
                factionModel.SavedShipRoomNeeded = 7;
                factionModel.SavedShipCapacity = 9;
                factionModel.SavedShipMoneyNeeded = 11f;
                factionModel.SavedShipPrice = 13f;
                int before = purchases.RequestCount;
                squadrons.NeedsPatrolWing = true;

                scheduler.Step(TICK_SECONDS);

                Assert.That(purchases.RequestCount, Is.EqualTo(before + 1), PurchaseIds(purchases));
                Assert.That(purchases.LastRequest, Is.TypeOf<SquadronUnitRequest>());
                Assert.That(factionModel.IsAtUnitCap, Is.EqualTo(atCap));
                Assert.That(factionModel.HasAssaultSurplus, Is.EqualTo(surplus));
                Assert.That(factionModel.SavedShipRoomNeeded, Is.EqualTo(7));
                Assert.That(factionModel.SavedShipCapacity, Is.EqualTo(9));
                Assert.That(factionModel.SavedShipMoneyNeeded, Is.EqualTo(11f));
                Assert.That(factionModel.SavedShipPrice, Is.EqualTo(13f));
                Assert.That(strategy.DefenseReserve, Is.EqualTo(reserve));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // A paid second station with a free point is the tick's only purchase: it returns before any ship.
        [Test]
        public void SecondStation_IsBoughtBeforeAShipAndEndsTheTick()
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition =
                CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 5;
                Assume.That(factionModel.HasSecondStationLevel, "Level 5 unlocks the second station.");
                SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), 1000);
                var limits = new EnemyUnitLimitModel();
                ReserveEconomicFloor(factionModel, limits, factionModel.MiningFactions.First().Value.MaxCount);
                ReserveDefensePlatform(factionModel, limits);
                ReserveCaptureWings(factionModel, limits);
                AdoptShips(limits, ShipType.Munificent, factionModel.ShipFactionData[ShipType.Munificent], 3);
                var purchases = new RecordingPurchaseProcessor();
                var placement = new CountingPlacement { HasDefensePosition = false, HasSecondStationPosition = true };
                EnemyAiScheduler scheduler = StartStrategy(definition, factionModel, limits, reinforcementData, 1e7f,
                    purchases, placement, UniformValueCatalog(definition), out _);

                scheduler.Step(TICK_SECONDS);

                Assert.That(purchases.RequestCount, Is.EqualTo(1), PurchaseIds(purchases));
                Assert.That(purchases.LastRequest, Is.TypeOf<SecondStationUnitRequest>());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // A due second-station upgrade is the tick's only purchase: it returns before the ship a small fleet needs.
        [Test]
        public void SecondStationLevel_IsBoughtBeforeAShipAndEndsTheTick()
        {
            var reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.PatrolFrigate, ShipType.C9979);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 3;
                factionModel.AdditionalStationsBuilt = 1;
                var unitLimits = new EnemyUnitLimitModel();
                foreach (KeyValuePair<MiningFacilityType, FactionData> mining in factionModel.MiningFactions)
                {
                    for (int i = 0; i < mining.Value.MaxCount; i++)
                    {
                        unitLimits.Adopt(UnitLimitKey.For<MiningFacilityUnitRequest>(mining.Key.ToString()),
                            mining.Value.UnitCapacity);
                    }
                }

                SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), MAX_UNIT_CAPACITY);
                var purchases = new RecordingPurchaseProcessor { IsUpgradingStation = true };
                EnemyAiScheduler scheduler = StartStrategy(definition, factionModel, unitLimits, reinforcementData,
                    1000000f, purchases, new StructurePlacementServiceStub(), UniformValueCatalog(definition), out _,
                    secondStation: new SecondStationLevelModel { IsBuilt = true, CurrentLevel = 1 });

                scheduler.Step(TICK_SECONDS);

                Assert.That(purchases.RequestCount, Is.EqualTo(1), PurchaseIds(purchases));
                Assert.That(purchases.LastRequest, Is.TypeOf<SecondStationLevelUnitRequest>());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // The second station's price is held before a ship the money pays: the tick reserves it and buys nothing.
        [Test]
        public void SecondStationReserve_IsHeldBeforeAPayableShip()
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.Munificent);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 5;
                Assume.That(factionModel.HasSecondStationLevel, "Level 5 unlocks the second station.");
                int stationPrice = factionModel.SecondStationData.Price;
                Assume.That(stationPrice, Is.GreaterThanOrEqualTo(8));
                FactionData munificent = factionModel.ShipFactionData[ShipType.Munificent];
                SetBackingField(munificent, nameof(FactionData.Price), stationPrice / 4);
                SetBackingField(munificent, nameof(FactionData.AvailableLevel), 5);
                SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), 1000);
                var limits = new EnemyUnitLimitModel();
                ReserveEconomicFloor(factionModel, limits, factionModel.MiningFactions.First().Value.MaxCount);
                ReserveDefensePlatform(factionModel, limits);
                ReserveCaptureWings(factionModel, limits);
                AdoptShips(limits, ShipType.Munificent, munificent, 3);
                var purchases = new RecordingPurchaseProcessor();
                EnemyAiScheduler scheduler = StartStrategy(definition, factionModel, limits, reinforcementData,
                    stationPrice - 1f, purchases, new StructurePlacementServiceStub(), UniformValueCatalog(definition),
                    out EnemyProductionStrategy strategy);

                scheduler.Step(TICK_SECONDS);

                Assert.That(purchases.Purchases, Is.Empty, PurchaseIds(purchases));
                Assert.That(strategy.DefenseReserve, Is.EqualTo((float)stationPrice));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // One build at a time while a satellite or mine waits: active production holds the platform the ladder chose.
        [TestCase(false)]
        [TestCase(true)]
        public void Throttle_ActiveProductionHoldsAPlatformWhileASatelliteWaits(bool activeProduction)
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition =
                CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 5;
                SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), 1000);
                var limits = new EnemyUnitLimitModel();
                ReserveEconomicFloor(factionModel, limits, factionModel.MiningFactions.First().Value.MaxCount);
                ReserveDefensePlatform(factionModel, limits);
                ReserveCaptureWings(factionModel, limits);
                AdoptShips(limits, ShipType.Munificent, factionModel.ShipFactionData[ShipType.Munificent], 10);
                var purchases = new RecordingPurchaseProcessor
                {
                    PriorityConstructionPending = true,
                    HasActiveProduction = activeProduction
                };
                EnemyAiScheduler scheduler = StartStrategy(definition, factionModel, limits, reinforcementData, 1e7f,
                    purchases, new OpenDefensePlacement(), UniformValueCatalog(definition), out _);

                scheduler.Step(TICK_SECONDS);

                Assert.That(purchases.Purchases.OfType<DefendPlatformUnitRequest>().Any(), Is.EqualTo(!activeProduction),
                    PurchaseIds(purchases));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // From level 4 a ship buy outside the fleet plan becomes an assault capital only while the main force's state
        // prefers assault capitals (Consolidate here; RebuildFleet does not).
        [TestCase(EnemyStrategicState.Consolidate, true)]
        [TestCase(EnemyStrategicState.RebuildFleet, false)]
        public void LevelFourCapitalOverride_OnlyWhileTheStatePrefersAssaultCapitals(EnemyStrategicState state,
            bool buysCapital)
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition =
                CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            FactionData cruiser = definition.Ships[ShipType.Munificent];
            FactionData capital = definition.Ships[ShipType.Recusant];
            SetBackingField(cruiser, nameof(FactionData.AvailableLevel), 4);
            SetBackingField(capital, nameof(FactionData.AvailableLevel), 5);
            SetBackingField(cruiser, nameof(FactionData.BuildTime), 20);
            SetBackingField(capital, nameof(FactionData.BuildTime), 30);
            SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), 1000);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 5;
                var limits = new EnemyUnitLimitModel();
                ReserveEconomicFloor(factionModel, limits, factionModel.MiningFactions.First().Value.MaxCount);
                ReserveDefensePlatform(factionModel, limits);
                ReserveCaptureWings(factionModel, limits);
                // Three capitals already stand, so the balance choice is the cruiser.
                AdoptShips(limits, ShipType.Recusant, capital, 3);
                var purchases = new RecordingPurchaseProcessor();
                EnemyAiScheduler scheduler = StartStrategy(definition, factionModel, limits, reinforcementData, 1e6f,
                    purchases, new StructurePlacementServiceStub(), RoleCatalog(definition, UnitRole.None), out _,
                    stateProvider: new StateProviderStub { CurrentState = state });

                scheduler.Step(TICK_SECONDS);

                ShipUnitRequest[] ships = purchases.Purchases.OfType<ShipUnitRequest>().ToArray();
                if (buysCapital)
                {
                    Assert.That(ships.FirstOrDefault()?.Key, Is.EqualTo(ShipType.Recusant), PurchaseIds(purchases));
                }
                else
                {
                    Assert.That(ships.Any(ship => ship.Key == ShipType.Recusant), Is.False, PurchaseIds(purchases));
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // Surplus money buys extra ships in the same tick; a purchase that spends nothing ends the loop (the money stub
        // never drops), so money of four prices buys one extra ship and money of one and a half buys none.
        [TestCase(4f, 2)]
        [TestCase(1.5f, 1)]
        public void SurplusShips_StopWhenAPurchaseSpendsNothing(float pricesOfMoney, int expectedShips)
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.Recusant);
            SetBackingField(definition.Ships[ShipType.Recusant], nameof(FactionData.AvailableLevel), 4);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 5;
                Assume.That(factionModel.HasSurplusShipLevel, "Level 5 buys surplus ships.");
                SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), 1000);
                var limits = new EnemyUnitLimitModel();
                ReserveEconomicFloor(factionModel, limits, factionModel.MiningFactions.First().Value.MaxCount);
                ReserveDefensePlatform(factionModel, limits);
                ReserveCaptureWings(factionModel, limits);
                var purchases = new RecordingPurchaseProcessor();
                EnemyAiScheduler scheduler = StartStrategy(definition, factionModel, limits, reinforcementData,
                    definition.Ships[ShipType.Recusant].Price * pricesOfMoney, purchases,
                    new StructurePlacementServiceStub(), UniformValueCatalog(definition, ShipClass.Capital), out _);

                scheduler.Step(TICK_SECONDS);

                Assert.That(purchases.Purchases.OfType<ShipUnitRequest>().Count(), Is.EqualTo(expectedShips),
                    PurchaseIds(purchases));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // The parallel interceptor pays only from the money left after the mandatory bill; a missing miner is part of it.
        [TestCase(true)]
        [TestCase(false)]
        public void ParallelInterceptor_LeavesTheMissingMinersPrice(bool moneyForBoth)
        {
            var reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.PatrolFrigate, ShipType.C9979);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                // The two cheapest level-1 wings: the cheaper one is the fighter, the dearer one the interceptor.
                List<KeyValuePair<SquadronType, FactionData>> wings = factionModel.SquadronFactionData
                    .Where(wing => wing.Value.AvailableLevel <= 1).OrderBy(wing => wing.Value.Price).Take(2).ToList();
                Assume.That(wings.Count, Is.EqualTo(2));
                Assume.That(wings[1].Value.Price, Is.GreaterThan(wings[0].Value.Price));
                UnitCombatProfileCatalog catalog = UniformValueCatalog(definition, ShipClass.Corvette);
                var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                    .GetField("_profiles", PRIVATE_INSTANCE).GetValue(catalog);
                foreach (SquadronType squadron in definition.Squadrons.Keys)
                {
                    ShipClass wingClass = squadron == wings[0].Key ? ShipClass.Fighter
                        : squadron == wings[1].Key ? ShipClass.Interceptor : ShipClass.Bomber;
                    profiles[UnitTypeId.Squadron(squadron)] = new UnitCombatProfile(wingClass, 100f, 0f,
                        new float[ForceComposition.ClassSlots], new float[ForceComposition.ClassSlots],
                        new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>());
                }

                // Every level-1 miner stands but one of the cheapest type.
                List<KeyValuePair<MiningFacilityType, FactionData>> available = factionModel.MiningFactions
                    .Where(mining => mining.Value.AvailableLevel <= factionModel.CurrentLevel).ToList();
                KeyValuePair<MiningFacilityType, FactionData> missing = available.OrderBy(mining => mining.Value.Price).First();
                var unitLimits = new EnemyUnitLimitModel();
                foreach (KeyValuePair<MiningFacilityType, FactionData> mining in available)
                {
                    int standing = mining.Key == missing.Key ? mining.Value.MaxCount - 1 : mining.Value.MaxCount;
                    for (int i = 0; i < standing; i++)
                    {
                        unitLimits.Adopt(UnitLimitKey.For<MiningFacilityUnitRequest>(mining.Key.ToString()),
                            mining.Value.UnitCapacity);
                    }
                }

                SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), MAX_UNIT_CAPACITY);
                // The station upgrade is already building, so the miner is the tick's purchase.
                var purchases = new RecordingPurchaseProcessor { IsUpgradingStation = true };
                float money = missing.Value.Price + wings[1].Value.Price - (moneyForBoth ? 0f : 1f);
                EnemyAiScheduler scheduler = StartStrategy(definition, factionModel, unitLimits, reinforcementData,
                    money, purchases, new StructurePlacementServiceStub(), catalog, out _);

                scheduler.Step(TICK_SECONDS);

                Assert.That(purchases.Purchases.OfType<MiningFacilityUnitRequest>().Any(), Is.True, PurchaseIds(purchases));
                Assert.That(purchases.Purchases.OfType<SquadronUnitRequest>().Any(wing => wing.Key == wings[1].Key),
                    Is.EqualTo(moneyForBoth), PurchaseIds(purchases));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        /// <summary>Plan Step 4 fixtures: the bank below the kept Recusant, above the Munificent.</summary>
        private const int SAVED_MONEY_BANK = 3000;
        private const int SAVED_MONEY_KEPT_PRICE = 8000;

        // Plan Step 4 (D4): money saved for the kept plan pick is a floor. Missing capture wings take the plan off while
        // the Recusant stays kept: a capture wing waits until the money left after it still pays the Recusant.
        [TestCase(false)]
        [TestCase(true)]
        public void SavedMoney_CaptureWingBesideTheKeptPick_WaitsBelowTheFloor(bool aboveFloor)
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                var limits = new EnemyUnitLimitModel();
                EnemyFleetPlanModel fleetPlan = SavedMoneyFleetPlan(definition, factionModel, limits, reinforcementData,
                    3, SAVED_MONEY_KEPT_PRICE, out IncomeRateStub income);
                var economy = new EconomyModelStub(SAVED_MONEY_BANK);
                var purchases = new RecordingPurchaseProcessor { IsUpgradingStation = true };
                EnemyAiScheduler scheduler = StartStrategy(definition, factionModel, limits, reinforcementData, 0f,
                    purchases, new StructurePlacementServiceStub(), JobLimitCatalog(definition), out _,
                    fleetPlan: fleetPlan, incomeRate: income, economyModel: economy);
                scheduler.Step(TICK_SECONDS);
                Assert.That(factionModel.SavedShipPrice, Is.EqualTo((float)SAVED_MONEY_KEPT_PRICE),
                    "The plan keeps the Recusant.");

                ReleaseCaptureWings(factionModel, limits);
                int dearestWing = factionModel.SquadronFactionData.Values.Max(wing => wing.Price);
                Assume.That(factionModel.SquadronFactionData.Values.Min(wing => wing.Price),
                    Is.LessThanOrEqualTo(SAVED_MONEY_BANK), "The bank pays a capture wing.");
                economy.Money = aboveFloor ? SAVED_MONEY_KEPT_PRICE + dearestWing : SAVED_MONEY_BANK;
                scheduler.Step(TICK_SECONDS);

                Assert.That(purchases.Purchases.OfType<SquadronUnitRequest>().Any(), Is.EqualTo(aboveFloor),
                    PurchaseIds(purchases));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // Plan Step 4b: a fleet emergency keeps the plan on while the kept Recusant is within 30 s of income: no fallback
        // Munificent, and the Recusant is bought once paid. Out of reach the emergency takes the plan off, releases the
        // kept pick and the fallback Munificent is bought from the bank, as before the saved-money floor.
        [TestCase(true, TestName = "SavedMoney_FleetEmergency_ReachableKeptPick_KeepsThePlanAndBuysItWhenPaid")]
        [TestCase(false, TestName = "SavedMoney_FleetEmergency_UnreachableKeptPick_FallbackBuysAsBefore")]
        public void SavedMoney_FleetEmergency_KeepsAReachableKeptPick(bool reachable)
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                var limits = new EnemyUnitLimitModel();
                EnemyFleetPlanModel fleetPlan = SavedMoneyFleetPlan(definition, factionModel, limits, reinforcementData,
                    3, SAVED_MONEY_KEPT_PRICE, out IncomeRateStub income);
                var stateProvider = new StateProviderStub();
                var economy = new EconomyModelStub(SAVED_MONEY_BANK);
                var purchases = new RecordingPurchaseProcessor { IsUpgradingStation = true };
                EnemyAiScheduler scheduler = StartStrategy(definition, factionModel, limits, reinforcementData, 0f,
                    purchases, new StructurePlacementServiceStub(), JobLimitCatalog(definition), out _,
                    stateProvider, fleetPlan: fleetPlan, incomeRate: income, economyModel: economy);
                scheduler.Step(TICK_SECONDS);
                Assert.That(factionModel.SavedShipPrice, Is.EqualTo((float)SAVED_MONEY_KEPT_PRICE),
                    "The plan keeps the Recusant.");

                // Reachable: the money reaches the Recusant within a few seconds of income; unreachable: no income.
                income.IncomePerSecond = reachable ? SAVED_MONEY_KEPT_PRICE / 5f : 0f;
                stateProvider.FleetEmergency = true;
                scheduler.Step(TICK_SECONDS);

                ShipType[] ships = purchases.Purchases.OfType<ShipUnitRequest>().Select(ship => ship.Key).ToArray();
                if (!reachable)
                {
                    Assert.That(ships, Has.Member(ShipType.Munificent), PurchaseIds(purchases));
                    return;
                }

                Assert.That(ships, Is.Empty, PurchaseIds(purchases));
                Assert.That(factionModel.SavedShipPrice, Is.EqualTo((float)SAVED_MONEY_KEPT_PRICE),
                    "The plan stays on and keeps the Recusant.");
                economy.Money = SAVED_MONEY_KEPT_PRICE;
                scheduler.Step(TICK_SECONDS);
                Assert.That(purchases.Purchases.OfType<ShipUnitRequest>().Select(ship => ship.Key).FirstOrDefault(),
                    Is.EqualTo(ShipType.Recusant), PurchaseIds(purchases));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // Plan Step 4 exceptions: a fleet below its minimum and a critical station buy beside the kept pick from any
        // money (here the bank, below the floor).
        [TestCase(false, TestName = "SavedMoney_BelowTheMinimumFleet_BuysTheCaptureWing")]
        [TestCase(true, TestName = "SavedMoney_CriticalStation_BuysTheDefender")]
        public void SavedMoney_Exceptions_BuyBesideTheKeptPick(bool critical)
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                var limits = new EnemyUnitLimitModel();
                EnemyFleetPlanModel fleetPlan = SavedMoneyFleetPlan(definition, factionModel, limits, reinforcementData,
                    critical ? 3 : 0, SAVED_MONEY_KEPT_PRICE, out IncomeRateStub income);
                var pressure = new EnemyStationPressureTracker();
                var purchases = new RecordingPurchaseProcessor { IsUpgradingStation = true };
                EnemyAiScheduler scheduler = StartStrategy(definition, factionModel, limits, reinforcementData,
                    SAVED_MONEY_BANK, purchases, new StructurePlacementServiceStub(), JobLimitCatalog(definition), out _,
                    fleetPlan: fleetPlan, incomeRate: income, stationPressure: pressure);
                scheduler.Step(TICK_SECONDS);
                Assert.That(factionModel.SavedShipPrice, Is.EqualTo((float)SAVED_MONEY_KEPT_PRICE),
                    "The plan keeps the Recusant.");

                if (critical)
                {
                    // Nothing arrives before the loss: the quicker Munificent goes as the late defender.
                    SetBackingField(definition.Ships[ShipType.Munificent], nameof(FactionData.BuildTime), 500);
                    SetBackingField(definition.Ships[ShipType.Recusant], nameof(FactionData.BuildTime), 1000);
                    pressure.Update(1, 1000f, 1000f, 0f);
                    pressure.Update(1, 499f, 1000f, 1f);
                    pressure.Update(1, 490f, 1000f, 4f);
                }
                else
                {
                    ReleaseCaptureWings(factionModel, limits);
                }

                scheduler.Step(TICK_SECONDS);

                Assert.That(pressure.IsStationCritical, Is.EqualTo(critical));
                if (critical)
                {
                    Assert.That(purchases.Purchases.OfType<ShipUnitRequest>().Select(ship => ship.Key),
                        Has.Member(ShipType.Munificent), PurchaseIds(purchases));
                }
                else
                {
                    Assert.That(purchases.Purchases.OfType<SquadronUnitRequest>().Any(), Is.True, PurchaseIds(purchases));
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // Plan Step 4: the floor never holds the kept pick itself; once the money pays it, the plan buys it.
        [Test]
        public void SavedMoney_TheKeptPickIsBoughtOnceTheMoneyPaysIt()
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                var limits = new EnemyUnitLimitModel();
                EnemyFleetPlanModel fleetPlan = SavedMoneyFleetPlan(definition, factionModel, limits, reinforcementData,
                    3, SAVED_MONEY_KEPT_PRICE, out IncomeRateStub income);
                var economy = new EconomyModelStub(SAVED_MONEY_BANK);
                var purchases = new RecordingPurchaseProcessor { IsUpgradingStation = true };
                EnemyAiScheduler scheduler = StartStrategy(definition, factionModel, limits, reinforcementData, 0f,
                    purchases, new StructurePlacementServiceStub(), JobLimitCatalog(definition), out _,
                    fleetPlan: fleetPlan, incomeRate: income, economyModel: economy);
                scheduler.Step(TICK_SECONDS);
                Assert.That(purchases.Purchases.OfType<ShipUnitRequest>(), Is.Empty, PurchaseIds(purchases));

                economy.Money = SAVED_MONEY_KEPT_PRICE;
                scheduler.Step(TICK_SECONDS);

                Assert.That(purchases.Purchases.OfType<ShipUnitRequest>().Select(ship => ship.Key).FirstOrDefault(),
                    Is.EqualTo(ShipType.Recusant), PurchaseIds(purchases));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // Plan Step 4: the second station waits while its price would leave less than the kept pick; with money for both
        // it is bought as before (the plan pick is then paid, so nothing is kept).
        [TestCase(false)]
        [TestCase(true)]
        public void SavedMoney_SecondStationBesideTheKeptPick_WaitsBelowTheFloor(bool aboveFloor)
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                int stationPrice = factionModel.SecondStationData.Price;
                int keptPrice = 2 * stationPrice;
                var limits = new EnemyUnitLimitModel();
                EnemyFleetPlanModel fleetPlan = SavedMoneyFleetPlan(definition, factionModel, limits, reinforcementData,
                    3, keptPrice, out IncomeRateStub income);
                factionModel.AdditionalStationsBuilt = 0;
                Assume.That(factionModel.HasSecondStationLevel, "Level 5 unlocks the second station.");
                var purchases = new RecordingPurchaseProcessor { IsUpgradingStation = true };
                var placement = new CountingPlacement { HasDefensePosition = false, HasSecondStationPosition = true };
                EnemyAiScheduler scheduler = StartStrategy(definition, factionModel, limits, reinforcementData,
                    aboveFloor ? stationPrice + keptPrice : stationPrice + 1f, purchases, placement,
                    JobLimitCatalog(definition), out _, fleetPlan: fleetPlan, incomeRate: income);

                scheduler.Step(TICK_SECONDS);
                scheduler.Step(TICK_SECONDS);

                Assert.That(purchases.Purchases.OfType<SecondStationUnitRequest>().Any(), Is.EqualTo(aboveFloor),
                    PurchaseIds(purchases));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // Plan Step 4, no starvation: a kept pick renewed on every tick never holds a missing miner, a due station level
        // or the first platform; each is bought from a bank below the kept pick's price, as before the floor.
        [TestCase("miner")]
        [TestCase("level")]
        [TestCase("firstPlatform")]
        public void SavedMoney_KeptPickRenewedEveryTick_StillBuysMinersLevelsAndFirstPlatforms(string purchase)
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                factionModel.CurrentLevel = 4;
                float bank = purchase switch
                {
                    "miner" => factionModel.MiningFactions.First().Value.Price,
                    "level" => factionModel.GetCurrentLevelFactionData().Price,
                    _ => factionModel.DefendPlatforms.Values.Max(platform => platform.Price)
                };
                int keptPrice = 2 * (int)bank + SAVED_MONEY_KEPT_PRICE;
                var limits = new EnemyUnitLimitModel();
                EnemyFleetPlanModel fleetPlan = SavedMoneyFleetPlan(definition, factionModel, limits, reinforcementData,
                    3, keptPrice, out IncomeRateStub income, missingMiners: purchase == "miner" ? 1 : 0,
                    ownsPlatform: purchase != "firstPlatform");
                if (purchase == "level")
                {
                    factionModel.CurrentLevel = 4;
                    for (int i = 0; i < factionModel.CurrentLevel; i++)
                    {
                        limits.RecordShipOrder();
                    }
                }

                var purchases = new RecordingPurchaseProcessor { IsUpgradingStation = purchase != "level" };
                var placement = new OpenDefensePlacement();
                EnemyAiScheduler scheduler = StartStrategy(definition, factionModel, limits, reinforcementData, bank,
                    purchases, placement, JobLimitCatalog(definition), out _, fleetPlan: fleetPlan, incomeRate: income);

                for (int tick = 0; tick < 3; tick++)
                {
                    scheduler.Step(TICK_SECONDS);
                }

                Assert.That(factionModel.SavedShipPrice, Is.EqualTo((float)keptPrice), "The Recusant stays kept.");
                bool bought = purchase switch
                {
                    "miner" => purchases.Purchases.OfType<MiningFacilityUnitRequest>().Any(),
                    "level" => purchases.Purchases.OfType<LevelUnitRequest>().Any(),
                    _ => purchases.Purchases.OfType<DefendPlatformUnitRequest>().Any() && placement.LastFirstOnly
                };
                Assert.That(bought, Is.True, PurchaseIds(purchases));
                Assert.That(purchases.Purchases.OfType<ShipUnitRequest>(), Is.Empty, PurchaseIds(purchases));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // Run G (user 2026-12-09): the floor holds from the moment the Recusant is kept until it is bought; becoming
        // payable does not end it. Battle 20261209_223547: on the payable tick the saving was cleared and the
        // second-station level and hero steps spent the money before the ship (11 levels, 3 heroes). "allySiege": a
        // waiting satellite stops the payable tick before the ship, so the next tick's early steps meet the still-kept
        // pick. The floored spender is bought on the tick after the Recusant: the floor ends at the buy. Hero wings are
        // exempt from the floor (user 2026-12-09, P3): HeroWing_IsBoughtWhileAFleetPlanPickIsKept.
        [TestCase("secondStationLevel")]
        [TestCase("allySiege")]
        public void SavedMoney_PayableKeptPick_IsBoughtBeforeAFlooredSpender_ThenTheFloorEnds(string spender)
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                UnitCombatProfileCatalog catalog = JobLimitCatalog(definition);
                float spenderPrice;
                int keptPrice = SAVED_MONEY_KEPT_PRICE;
                if (spender == "allySiege")
                {
                    // Money of the kept price is rich enough to fortify an ally (several platform prices).
                    spenderPrice = factionModel.DefendPlatforms.Values.Max(platform => platform.Price);
                    keptPrice = Math.Max(keptPrice, 5 * (int)spenderPrice);
                }
                else
                {
                    spenderPrice = factionModel.GetSecondStationLevelFactionData(1).Price;
                }

                var limits = new EnemyUnitLimitModel();
                EnemyFleetPlanModel fleetPlan = SavedMoneyFleetPlan(definition, factionModel, limits, reinforcementData,
                    3, keptPrice, out IncomeRateStub income);
                var economy = new EconomyModelStub(0f);
                var purchases = new RecordingPurchaseProcessor { IsUpgradingStation = true };
                var placement = new CountingPlacement
                {
                    HasDefensePosition = false, HasAllySiegePosition = spender == "allySiege"
                };
                EnemyAiScheduler scheduler = StartStrategy(definition, factionModel, limits, reinforcementData, 0f,
                    purchases, placement, catalog, out _, fleetPlan: fleetPlan, incomeRate: income,
                    economyModel: economy,
                    secondStation: spender == "secondStationLevel"
                        ? new SecondStationLevelModel { IsBuilt = true, CurrentLevel = 1 }
                        : null);
                scheduler.Step(TICK_SECONDS);
                Assert.That(factionModel.SavedShipPrice, Is.EqualTo((float)keptPrice), "The plan keeps the Recusant.");
                Assert.That(purchases.RequestCount, Is.Zero, PurchaseIds(purchases));

                // The money pays the Recusant and the spender alone, not both together. The ally platform is the
                // picker's choice, so its money is the kept price exactly.
                economy.Money = spender == "secondStationLevel" ? keptPrice + spenderPrice - 1f : keptPrice;
                Assume.That(economy.Money, Is.GreaterThanOrEqualTo(spenderPrice), "The money pays the spender alone.");
                if (spender != "secondStationLevel")
                {
                    purchases.PriorityConstructionPending = true;
                    scheduler.Step(TICK_SECONDS);
                    purchases.PriorityConstructionPending = false;
                    Assert.That(purchases.RequestCount, Is.Zero, "The waiting satellite stops the payable tick. " +
                        PurchaseIds(purchases));
                }

                scheduler.Step(TICK_SECONDS);
                Assert.That(purchases.Purchases.OfType<ShipUnitRequest>().Select(ship => ship.Key).FirstOrDefault(),
                    Is.EqualTo(ShipType.Recusant), PurchaseIds(purchases));
                Assert.That(CountSpenderPurchases(purchases, spender), Is.Zero, PurchaseIds(purchases));

                scheduler.Step(TICK_SECONDS);
                Assert.That(CountSpenderPurchases(purchases, spender), Is.EqualTo(1),
                    "The floor ended with the Recusant's purchase. " + PurchaseIds(purchases));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        // P3 (user 2026-12-09): a hero wing (one each, low price) is exempt from the saved-money floor: it is bought while
        // the plan keeps the Recusant and the money left would no longer pay it.
        [Test]
        public void HeroWing_IsBoughtWhileAFleetPlanPickIsKept()
        {
            ReinforcementData reinforcementData = ScriptableObject.CreateInstance<ReinforcementData>();
            FactionDefinition definition = CopyDefinition(FactionType.Separatist, ShipType.Munificent, ShipType.Recusant);
            try
            {
                EnemyFactionModel factionModel = CreateFactionModel(definition);
                UnitCombatProfileCatalog catalog = JobLimitCatalog(definition);
                KeyValuePair<SquadronType, FactionData> hero =
                    definition.Squadrons.FirstOrDefault(wing => wing.Value.IsHero);
                Assume.That(hero.Value, Is.Not.Null, "The Separatists field a hero wing.");
                SetBackingField(hero.Value, nameof(FactionData.Price), SAVED_MONEY_BANK);
                SetBackingField(hero.Value, nameof(FactionData.AvailableLevel), 1);
                var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                    .GetField("_profiles", PRIVATE_INSTANCE).GetValue(catalog);
                profiles[UnitTypeId.Squadron(hero.Key)] = new UnitCombatProfile(ShipClass.HeroStrikecraft, 100f,
                    0f, new float[ForceComposition.ClassSlots], new float[ForceComposition.ClassSlots],
                    new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>());
                var limits = new EnemyUnitLimitModel();
                EnemyFleetPlanModel fleetPlan = SavedMoneyFleetPlan(definition, factionModel, limits, reinforcementData,
                    3, SAVED_MONEY_KEPT_PRICE, out IncomeRateStub income);
                var economy = new EconomyModelStub(0f);
                var purchases = new RecordingPurchaseProcessor { IsUpgradingStation = true };
                EnemyAiScheduler scheduler = StartStrategy(definition, factionModel, limits, reinforcementData, 0f,
                    purchases, new CountingPlacement { HasDefensePosition = false }, catalog, out _,
                    fleetPlan: fleetPlan, incomeRate: income, economyModel: economy);
                scheduler.Step(TICK_SECONDS);
                Assert.That(factionModel.SavedShipPrice, Is.EqualTo((float)SAVED_MONEY_KEPT_PRICE),
                    "The plan keeps the Recusant.");

                // The bank pays the hero wing; what it leaves no longer pays the kept Recusant.
                economy.Money = SAVED_MONEY_BANK;
                Assume.That(economy.Money - hero.Value.Price, Is.LessThan(SAVED_MONEY_KEPT_PRICE));
                scheduler.Step(TICK_SECONDS);

                Assert.That(purchases.Purchases.OfType<SquadronUnitRequest>().Any(wing => wing.Key == hero.Key),
                    Is.True, PurchaseIds(purchases));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reinforcementData);
                UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        private static int CountSpenderPurchases(RecordingPurchaseProcessor purchases, string spender) => spender switch
        {
            "allySiege" => purchases.Purchases.OfType<DefendPlatformUnitRequest>().Count(),
            _ => purchases.Purchases.OfType<SecondStationLevelUnitRequest>().Count()
        };

        /// <summary>
        /// Plan Step 4 fixture, level 5: one Line job whose only entry is the Recusant (Standard) at
        /// <paramref name="keptPrice"/>; the Munificent (2,000) has no job, so it is the fallback ship. Both from level 4,
        /// same build time and capacity. Income lifts the wave budget by the Recusant's price, so a bank below it keeps
        /// the pick. Owns <paramref name="ownShips"/> Munificents, capture wings, a second station and, unless told, every
        /// miner and a platform.
        /// </summary>
        private static EnemyFleetPlanModel SavedMoneyFleetPlan(FactionDefinition definition,
            EnemyFactionModel factionModel, EnemyUnitLimitModel limits, ReinforcementData reinforcementData,
            int ownShips, int keptPrice, out IncomeRateStub income, int missingMiners = 0, bool ownsPlatform = true)
        {
            FactionData fallback = definition.Ships[ShipType.Munificent];
            FactionData kept = definition.Ships[ShipType.Recusant];
            foreach (FactionData ship in new[] { fallback, kept })
            {
                SetBackingField(ship, nameof(FactionData.AvailableLevel), 4);
                SetBackingField(ship, nameof(FactionData.BuildTime), 1);
                SetBackingField(ship, nameof(FactionData.UnitCapacity), fallback.UnitCapacity);
                SetBackingField(ship, nameof(FactionData.MaxCount), 20);
            }

            SetBackingField(fallback, nameof(FactionData.Price), 2000);
            SetBackingField(kept, nameof(FactionData.Price), keptPrice);
            SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity), 1000);
            factionModel.CurrentLevel = 5;
            factionModel.AdditionalStationsBuilt = 1;
            ReserveEconomicFloor(factionModel, limits,
                factionModel.MiningFactions.First().Value.MaxCount - missingMiners);
            if (ownsPlatform)
            {
                ReserveDefensePlatform(factionModel, limits);
            }

            ReserveCaptureWings(factionModel, limits);
            AdoptShips(limits, ShipType.Munificent, fallback, ownShips);
            var jobs = new TestFleetJobs { WaveSeconds = 100f }
                .Add(FleetJob.Line, FleetJobGrade.Standard, UnitTypeId.Ship(ShipType.Recusant))
                .Count(FleetBudgetTier.Poor, FleetJob.Line, 2);
            income = new IncomeRateStub { IncomePerSecond = keptPrice / jobs.WaveSeconds };
            return new EnemyFleetPlanModel(jobs);
        }

        private static void ReleaseCaptureWings(EnemyFactionModel model, EnemyUnitLimitModel limits)
        {
            var wing = model.SquadronFactionData.First();
            for (int i = 0; i < 3; i++)
            {
                limits.Release(UnitLimitKey.For<SquadronUnitRequest>(wing.Key.ToString()), wing.Value.UnitCapacity);
            }
        }

        /// <summary>Builds and starts a strategy; each <c>scheduler.Step(TICK_SECONDS)</c> runs one evaluation.</summary>
        private static EnemyAiScheduler StartStrategy(FactionDefinition definition, EnemyFactionModel factionModel,
            EnemyUnitLimitModel limits, ReinforcementData reinforcementData, float money,
            RecordingPurchaseProcessor purchases, IEnemyStructurePlacementService placement,
            UnitCombatProfileCatalog catalog, out EnemyProductionStrategy strategy,
            StateProviderStub stateProvider = null, IEnemySquadronCommander squadrons = null,
            EnemyFleetPlanModel fleetPlan = null, IncomeRateStub incomeRate = null,
            SecondStationLevelModel secondStation = null, EnemyStationPressureTracker stationPressure = null,
            EconomyModelStub economyModel = null)
        {
            var entities = new EntityLocator();
            var scheduler = new EnemyAiScheduler(new ReplayNotifier<BattleState>(BattleState.Running));
            scheduler.Initialize();
            strategy = new EnemyProductionStrategy(
                factionModel: factionModel,
                research: CreateCompletedResearch(definition),
                purchaseProcessor: purchases,
                requestFactory: new UnitRequestFactory(),
                economyModel: economyModel ?? new EconomyModelStub(money),
                stateProvider: stateProvider ?? new StateProviderStub(),
                decisionModel: new EnemyProductionDecisionModel(),
                unitLimitModel: limits,
                reinforcementData: reinforcementData,
                enemyStructurePlacementService: placement,
                productionAccess: new OperationalProductionAccess(),
                // No hostile is known, so the fleet wins its matchup.
                forceBuilder: new ForceCompositionBuilder(entities,
                    new UnitCombatProfileCatalog(null, null, null, null), new AiWorldSnapshot(entities)),
                profileCatalog: catalog,
                counterModel: new EnemyCounterProductionModel(new NeutralShipClassMatchups()),
                intelRegistry: new TeamIntelRegistry(),
                owner: TestPlayers.CreateDuel(EnemyAiDifficulty.UltraHard).Get(TestPlayers.Enemy),
                stationPressure: stationPressure ?? new EnemyStationPressureTracker(),
                scheduler: scheduler,
                squadrons: squadrons ?? new NoPatrolSquadronCommander(),
                secondStation: secondStation ?? new SecondStationLevelModel(),
                fleetPlan: fleetPlan ?? NoFleetPlan(),
                incomeRate: incomeRate ?? new IncomeRateStub());
            strategy.Start();
            return scheduler;
        }

        /// <summary>
        /// Ten Munificents, then a wing that closes the gap: the used capacity is exactly the purchase limit (the fleet
        /// cap × the main and reserve fleets), so no ship or wing fits.
        /// </summary>
        private static void FillToTheUnitCap(EnemyFactionModel factionModel, EnemyUnitLimitModel limits,
            ReinforcementData reinforcementData)
        {
            AdoptShips(limits, ShipType.Munificent, factionModel.ShipFactionData[ShipType.Munificent], 10);
            const int FLEETS = 1 + EnemyPurchaseMath.RESERVE_FLEETS;
            if (limits.CurrentUnitCapacity % FLEETS != 0)
            {
                int gap = FLEETS - limits.CurrentUnitCapacity % FLEETS;
                KeyValuePair<SquadronType, FactionData> padding = factionModel.SquadronFactionData
                    .FirstOrDefault(wing => wing.Value.UnitCapacity % FLEETS == gap % FLEETS);
                Assert.That(padding.Value, Is.Not.Null, "A wing whose capacity closes the gap to the limit.");
                limits.Adopt(UnitLimitKey.For<SquadronUnitRequest>(padding.Key.ToString()), padding.Value.UnitCapacity);
            }

            Assert.That(limits.CurrentUnitCapacity % FLEETS, Is.Zero);
            SetBackingField(reinforcementData, nameof(ReinforcementData.MaxUnitCapacity),
                limits.CurrentUnitCapacity / FLEETS);
        }

        private static void AdoptShips(EnemyUnitLimitModel limits, ShipType ship, FactionData data, int count)
        {
            for (int i = 0; i < count; i++)
            {
                limits.Adopt(UnitLimitKey.For<ShipUnitRequest>(ship.ToString()), data.UnitCapacity);
            }
        }

        private static string PurchaseIds(RecordingPurchaseProcessor purchases) =>
            string.Join(", ", purchases.Purchases.Select(purchase => purchase.Id));

        private static FactionDefinition CopyDefinition(FactionType factionType, params ShipType[] ships)
        {
            FactionDefinition definition =
                UnityEngine.Object.Instantiate(LoadSharedData<FactionCatalog>().Get(factionType));
            foreach (ShipType shipType in new List<ShipType>(definition.Ships.Keys))
            {
                if (Array.IndexOf(ships, shipType) < 0)
                {
                    definition.Ships.Remove(shipType);
                }
            }

            Assert.That(definition.Ships.Count, Is.EqualTo(ships.Length));
            return definition;
        }

        private static EnemyFactionModel CreateFactionModel(FactionDefinition definition)
        {
            return new EnemyFactionModel(LoadSharedData<StationLevelData>(), CreateRoster(definition));
        }

        private static FactionResearchModel CreateCompletedResearch(FactionDefinition definition)
        {
            FactionResearchModel research = new FactionResearchModel(CreateRoster(definition));
            foreach (ResearchType researchType in research.ResearchTypes)
            {
                while (research.TryGetNextTier(researchType, out _))
                {
                    research.Complete(researchType);
                }
            }

            return research;
        }

        private static FactionRoster CreateRoster(FactionDefinition definition)
        {
            return new FactionRoster(
                definition,
                LoadSharedData<MiningFacilityCatalog>(),
                LoadSharedData<DefendPlatformCatalog>(),
                LoadSharedData<SuperWeaponCatalog>());
        }

        private static T LoadSharedData<T>() where T : ScriptableObject
        {
            T data = AssetDatabase.LoadAssetAtPath<T>(SHARED_FACTION_DATA_PATH + typeof(T).Name + ".asset");
            Assert.That(data, Is.Not.Null, typeof(T).Name);
            return data;
        }

        /// <summary>A catalog where every ship of <paramref name="definition"/> is worth exactly its price.</summary>
        private static UnitCombatProfileCatalog UniformValueCatalog(FactionDefinition definition,
            ShipClass shipClass = ShipClass.Frigate)
        {
            UnitCombatProfileCatalog catalog = new UnitCombatProfileCatalog(null, null, null, null);
            var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                .GetField("_profiles", PRIVATE_INSTANCE).GetValue(catalog);
            foreach (KeyValuePair<ShipType, FactionData> ship in definition.Ships)
            {
                // Combat value is sqrt(durability x average warship damage): price x price gives value = price.
                float[] rates = new float[ForceComposition.ClassSlots];
                foreach (ShipClass target in new[] { ShipClass.Corvette, ShipClass.Frigate, ShipClass.Cruiser,
                             ShipClass.HeavyCruiser, ShipClass.Capital, ShipClass.BattleCruiser, ShipClass.Dreadnought })
                {
                    rates[(int)target] = ship.Value.Price;
                }

                profiles.Add(UnitTypeId.Ship(ship.Key), new UnitCombatProfile(shipClass, ship.Value.Price, 0f,
                    rates, new float[ForceComposition.ClassSlots], new float[ForceComposition.ClassSlots],
                    Array.Empty<UnitCombatProfile>()));
            }

            return AddSquadronProfiles(catalog, definition);
        }

        // Every wing a plain fighter: wing choice reads the class (bombers last, heroes never).
        private static UnitCombatProfileCatalog AddSquadronProfiles(UnitCombatProfileCatalog catalog,
            FactionDefinition definition)
        {
            var profiles = (Dictionary<UnitTypeId, UnitCombatProfile>)typeof(UnitCombatProfileCatalog)
                .GetField("_profiles", PRIVATE_INSTANCE).GetValue(catalog);
            foreach (SquadronType squadron in definition.Squadrons.Keys)
            {
                profiles[UnitTypeId.Squadron(squadron)] = new UnitCombatProfile(ShipClass.Fighter, 100f, 0f,
                    new float[ForceComposition.ClassSlots], new float[ForceComposition.ClassSlots],
                    new float[ForceComposition.ClassSlots], Array.Empty<UnitCombatProfile>());
            }

            return catalog;
        }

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

        private sealed class EconomyModelStub : IEconomyModelObserver
        {
            public event Action<float> OnMoneyChanged
            {
                add { }
                remove { }
            }

            public float Money { get; set; }

            public EconomyModelStub(float money)
            {
                Money = money;
            }
        }

        private sealed class StateProviderStub : IEnemyAiStateProvider
        {
            public int ActiveShipCount { get; set; } = 1;
            public bool HoldsZoneUnderAttack { get; set; }
            public EnemyStrategicState CurrentState { get; set; } = EnemyStrategicState.RebuildFleet;
            /// <summary>A group dies at once: production leaves the fleet plan and no unit arrives in time.</summary>
            public bool FleetEmergency { get; set; }

            public bool TryGetReinforcementRally(out Vector3 rally, out bool defendHome)
            {
                rally = default;
                defendHome = false;
                return false;
            }

            public bool TryGetFleetEmergency(out float timeToLossSeconds, out Vector3 point)
            {
                timeToLossSeconds = FleetEmergency ? 0f : float.PositiveInfinity;
                point = default;
                return FleetEmergency;
            }
        }

        private sealed class StructurePlacementServiceStub :
            IEnemyStructurePlacementService
        {
            public bool IsRecovering => false;

            public bool TryGetDefensePosition(bool allowExtra, out Vector3 position)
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
            }

            public bool TryGetPosition(out Vector3 position)
            {
                position = Vector3.zero;
                return true;
            }

            public bool TryGetScoutTarget(out Vector3 position)
            {
                position = default;
                return false;
            }
        }

        /// <summary>Every structure and platform search finds a point.</summary>
        private sealed class OpenDefensePlacement : IEnemyStructurePlacementService
        {
            public bool IsRecovering => false;
            public int DefenseSearches { get; private set; }
            public bool LastFirstOnly { get; private set; }

            public bool TryGetDefensePosition(bool allowExtra, bool firstOnly, bool bigPlatform, out Vector3 position)
            {
                DefenseSearches++;
                LastFirstOnly = firstOnly;
                position = Vector3.zero;
                return true;
            }

            public bool TryGetPosition(out Vector3 position)
            {
                position = Vector3.zero;
                return true;
            }

            public bool TryGetScoutTarget(out Vector3 position)
            {
                position = default;
                return false;
            }

            public void RecordPlacement(string request, Vector3 position) { }
            public void RecordDeferred(string request, float refund) { }
            public void RecordStationBuilt(Vector3 position) { }
            public void RecordDestroyedPosition(Vector3 position) { }
            public void Reset() { }
        }

        /// <summary>Every structure search finds a point; the test switches defense, ally-siege and second-station points.</summary>
        private sealed class CountingPlacement : IEnemyStructurePlacementService
        {
            public bool IsRecovering => false;
            public bool HasDefensePosition { get; set; } = true;
            public bool HasAllySiegePosition { get; set; }
            public bool HasSecondStationPosition { get; set; }
            public int AllySiegeSearches { get; private set; }

            public bool TryGetDefensePosition(bool allowExtra, bool firstOnly, bool bigPlatform, out Vector3 position)
            {
                position = Vector3.zero;
                return HasDefensePosition;
            }

            public bool TryGetAllySiegePlatformPosition(bool repair, out Vector3 position)
            {
                AllySiegeSearches++;
                position = Vector3.zero;
                return HasAllySiegePosition;
            }

            public bool TryGetSecondStationPosition(out Vector3 position)
            {
                position = Vector3.zero;
                return HasSecondStationPosition;
            }

            public bool TryGetPosition(out Vector3 position)
            {
                position = Vector3.zero;
                return true;
            }

            public bool TryGetScoutTarget(out Vector3 position)
            {
                position = default;
                return false;
            }

            public void RecordPlacement(string request, Vector3 position) { }
            public void RecordDeferred(string request, float refund) { }
            public void RecordStationBuilt(Vector3 position) { }
            public void RecordDestroyedPosition(Vector3 position) { }
            public void Reset() { }
        }

        /// <summary>Wing commander stand-in that asks for a patrol wing while <see cref="NeedsPatrolWing"/> is set.</summary>
        private sealed class PatrolWingCommander : IEnemySquadronCommander
        {
            public bool NeedsPatrolWing { get; set; }

            public void SetStationDefense(Vector3? position) { }

            public void SetZoneScoutTarget(Vector3? target) { }

            public void Command(ISquadronFacade squadron, SquadronType squadronType) { }

            public void SetOuterWingCount(int count) { }

            public void SetWingPatrol(bool enabled) { }

            public bool TryGetSpawnBeacon(out Vector3 position)
            {
                position = default;
                return false;
            }

            public bool SetPathfinderTask(Vector3? task) => false;

            public bool TryUsePathfinderShip(IShipEntity ship, out Vector3 staging)
            {
                staging = default;
                return false;
            }

            public void ReleasePathfinderShip(string reason) { }

            public bool TryGetPathfinder(out Vector3 position, out Vector3 task)
            {
                position = default;
                task = default;
                return false;
            }
        }

        private sealed class OperationalProductionAccess : IProductionAccess
        {
            public PlayerId ProductionHost => TestPlayers.Enemy;

            public bool CanProduce { get; set; } = true;
            /// <summary>False: the own station is gone while an allied base still produces.</summary>
            public bool? HasHostBaseOverride { get; set; }
            public bool HasHostBase => HasHostBaseOverride ?? CanProduce;

            // No station entity in these fixtures: the second station is never the production base here.
            public bool TryGetProductionBase(out IEntity station)
            {
                station = null;
                return false;
            }
        }

        private sealed class RecordingPurchaseProcessor : IEnemyPurchaseProcessor
        {
            public List<UnitRequest> Purchases { get; } = new List<UnitRequest>();
            public UnitRequest LastRequest => Purchases.LastOrDefault();
            public int RequestCount => Purchases.Count;
            public bool IsUpgradingStation { get; set; }
            public bool PriorityConstructionPending { get; set; }
            public bool HasPlatformInProgress { get; set; }
            public bool HasActiveProduction { get; set; }

            /// <summary>Request IDs reported as still in production.</summary>
            public HashSet<string> RunningBuilds { get; } = new HashSet<string>();

            /// <summary>Request IDs with a paid build waiting behind the one in production.</summary>
            public HashSet<string> WaitingBuilds { get; } = new HashSet<string>();

            /// <summary>Queued builds a test places by hand; purchases do not join it.</summary>
            public List<EnemyPendingBuild> Queue { get; } = new List<EnemyPendingBuild>();
            public List<ShipUnitRequest> Cancelled { get; } = new List<ShipUnitRequest>();

            public bool CanQueue(string requestId, int maxCount) => !RunningBuilds.Contains(requestId);
            public bool HasWaitingBuild(string requestId) => WaitingBuilds.Contains(requestId);
            public IReadOnlyList<EnemyPendingBuild> PendingBuilds => Queue;
            public bool CanQueueInPlaceOf(ShipUnitRequest order, string requestId, int maxCount) =>
                CanQueue(requestId, maxCount);

            public void CancelQueuedShip(ShipUnitRequest order)
            {
                Queue.RemoveAll(build => ReferenceEquals(build.Request, order));
                Cancelled.Add(order);
            }
            public float GetQueueRemainingTime(string requestId) => RunningBuilds.Contains(requestId) ? 1f : 0f;

            public void ReserveExternalPipeline(string requestId) { }
            public void ReleaseExternalPipeline(string requestId) { }

            public void Purchase(UnitRequest request) => Purchases.Add(request);
        }
    }
}
