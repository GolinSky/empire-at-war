using System;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Entities.Structures;
using System.Collections.Generic;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using Unity.Profiling;
using EmpireAtWar.Platform.Diagnostics;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    public sealed class EnemyProductionStrategy
    {
        private static readonly ProfilerMarker _evaluateMarker = new ProfilerMarker("EnemyAI.Production.Evaluate");

        private const float MINIMUM_PRODUCTION_INTERVAL = 1f;

        private const float COMBAT_RESEARCH_INTERVAL = 30f;
        /// <summary>Combat research in production at once; the other pipelines stay free for ships and platforms.</summary>
        public const int MAX_ACTIVE_COMBAT_RESEARCH = 2;
        /// <summary>Wings capture the opening; the first corvette may be bought from this battle time.</summary>
        public const float OPENING_NO_CORVETTE_SECONDS = 30f;
        private const float NON_COMPETING_RESEARCH_SHARE = 0.25f;
        /// <summary>Money, as a multiple of a capacity-blocked plan ship's price, from which any plan ship may refund room.</summary>
        private const float RICH_REFUND_PRICE_SCALE = 5f;
        /// <summary>An own ship lost this recently means the fleet is fighting: a replacement is kept paid (P6).</summary>
        public const float RECENT_SHIP_LOSS_SECONDS = 60f;
        private const float MINER_REBUY_INTERVAL = 10f;

        private readonly IEnemyPurchaseProcessor _purchaseProcessor;
        private readonly IUnitRequestFactory _requestFactory;
        private readonly IEconomyModelObserver _economyModel;
        private readonly IEnemyAiStateProvider _stateProvider;
        private readonly IEnemyStructurePlacementService _enemyStructurePlacementService;
        private readonly IProductionAccess _productionAccess;

        private readonly EnemyFactionModel _factionModel;
        private readonly PlayerSlot _owner;
        private readonly EnemyProductionDecisionModel _decisionModel;
        private readonly EnemyUnitLimitModel _unitLimitModel;
        private readonly BattleRules _battleRules;
        private readonly UnitCombatProfileCatalog _profileCatalog;
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly EnemyAiScheduler _scheduler;
        private readonly SecondStationLevelModel _secondStation;

        private readonly EnemyPurchaseRules _rules;
        private readonly EnemyShipPicker _ships;
        private readonly EnemyWingPicker _wings;
        private readonly EnemyStructurePicker _structures;
        private readonly EnemyResearchPicker _researchPicker;
        private readonly EnemyFleetPlanPicker _plan;
        private readonly EnemyPurchaseRecorder _recorder;
        /// <summary>Buys before the main choice, in this order; the first that buys ends the tick.</summary>
        private readonly IEnemyPurchaseStep[] _earlyPurchases;
        private readonly EnemyScoutPurchase _scout;
        private readonly EnemySecondStationPurchase _secondStationPurchase;
        private readonly EnemySurplusPurchase _surplus;
        private readonly EnemyParallelInterceptorPurchase _parallelInterceptor;

        private EnemyAiScheduler.WorkHandle _workHandle;

        private int _observedReleaseVersion;
        private float _nextCombatResearchTime;
        /// <summary>The last evaluation's ship choice was affordable but blocked by the unit cap (W34 b).</summary>
        private bool _capacityBlocked;
        private int _lastShipCount = -1;
        private float _lastShipLossAt = float.NegativeInfinity;
        private int _peakMiningCount;
        private float _nextMinerRebuyTime = float.NegativeInfinity;

        public float DefenseReserve { get; private set; }
        public bool PriorityConstructionPending
        {
            get => _purchaseProcessor.PriorityConstructionPending;
            set => _purchaseProcessor.PriorityConstructionPending = value;
        }

        public float OpeningLevelReserve => _factionModel.CurrentLevel == 1 && CanUpgradeStation
            ? _factionModel.GetCurrentLevelFactionData().Price : 0f;

        public bool OpeningMiningPending => _factionModel.CurrentLevel == 1 &&
                                            _rules.CountReservedMiningFacilities() < _structures.GetMiningFacilityTarget();

        private bool CanUpgradeStation => _productionAccess.ProductionHost == _owner.Id &&
                                          _productionAccess.HasHostBase &&
                                          !_purchaseProcessor.IsUpgradingStation;

        public EnemyProductionStrategy(
            IEnemyPurchaseProcessor purchaseProcessor,
            IUnitRequestFactory requestFactory,
            IEconomyModelObserver economyModel,
            IEnemyAiStateProvider stateProvider,
            IEnemyStructurePlacementService enemyStructurePlacementService,
            IProductionAccess productionAccess,
            EnemyFactionModel factionModel,
            IFactionResearchModelObserver research,
            EnemyProductionDecisionModel decisionModel,
            EnemyUnitLimitModel unitLimitModel,
            BattleRules battleRules,
            ForceCompositionBuilder forceBuilder,
            UnitCombatProfileCatalog profileCatalog,
            EnemyCounterProductionModel counterModel,
            TeamIntelRegistry intelRegistry,
            PlayerSlot owner,
            EnemyStationPressureTracker stationPressure,
            EnemyAiScheduler scheduler,
            IEnemySquadronCommander squadrons,
            SecondStationLevelModel secondStation,
            EnemyFleetPlanModel fleetPlan,
            IIncomeRate incomeRate,
            EnemyUnitUnlocks unlocks)
        {
            _secondStation = secondStation;
            _scheduler = scheduler;
            _owner = owner;
            _stationPressure = stationPressure;
            _profileCatalog = profileCatalog;
            HostileIntelModel intel = intelRegistry.Get(owner.Team);
            _factionModel = factionModel;
            _purchaseProcessor = purchaseProcessor;
            _requestFactory = requestFactory;
            _economyModel = economyModel;
            _stateProvider = stateProvider;
            _decisionModel = decisionModel;
            _unitLimitModel = unitLimitModel;
            _battleRules = battleRules;
            _enemyStructurePlacementService = enemyStructurePlacementService;
            _productionAccess = productionAccess;
            _rules = new EnemyPurchaseRules(purchaseProcessor, economyModel, productionAccess, factionModel, owner,
                unitLimitModel, battleRules, profileCatalog, unlocks);
            _recorder = new EnemyPurchaseRecorder(purchaseProcessor, economyModel, stateProvider, stationPressure, owner);
            _ships = new EnemyShipPicker(_rules, purchaseProcessor, economyModel, stateProvider,
                enemyStructurePlacementService, productionAccess, factionModel, owner, decisionModel, unitLimitModel,
                battleRules, forceBuilder, profileCatalog, counterModel, intel, stationPressure, fleetPlan,
                incomeRate, _recorder);
            _wings = new EnemyWingPicker(_rules, stateProvider, factionModel, owner, unitLimitModel, forceBuilder,
                profileCatalog, stationPressure, fleetPlan, _ships.LiveUnitCounts);
            _structures = new EnemyStructurePicker(_rules, purchaseProcessor, economyModel,
                enemyStructurePlacementService, productionAccess, factionModel, owner, unitLimitModel, secondStation);
            _researchPicker = new EnemyResearchPicker(_rules, purchaseProcessor, requestFactory, research);
            _plan = new EnemyFleetPlanPicker(_rules, _ships, economyModel, stateProvider, factionModel, owner,
                decisionModel, unitLimitModel, battleRules, forceBuilder, profileCatalog, counterModel, intel,
                stationPressure, fleetPlan, incomeRate, _recorder);
            _earlyPurchases = new IEnemyPurchaseStep[]
            {
                // Run H: an outdated queued order is swapped for a better ship of its job before anything else spends.
                new EnemyOrderUpgradePurchase(_rules, _plan, fleetPlan, decisionModel, stationPressure, unitLimitModel,
                    economyModel, requestFactory, purchaseProcessor, _recorder),
                new EnemyPatrolWingPurchase(_rules, _wings, _plan, squadrons, stationPressure, requestFactory,
                    purchaseProcessor, _recorder, owner),
                new EnemyHeroPurchase(_wings, decisionModel, economyModel, stationPressure, requestFactory,
                    purchaseProcessor, _recorder, owner),
                // P6: the faction's one cloaked scout ship (fleet jobs data).
                new EnemyStealthScoutPurchase(_rules, _plan, factionModel, decisionModel, stationPressure,
                    requestFactory, purchaseProcessor, _recorder, owner),
                new EnemyAllySiegePlatformPurchase(_structures, _plan, economyModel, stationPressure, requestFactory,
                    purchaseProcessor, _recorder, owner)
            };
            _scout = new EnemyScoutPurchase(_rules, _wings, _plan, enemyStructurePlacementService, economyModel,
                requestFactory, purchaseProcessor, _recorder, owner);
            _secondStationPurchase = new EnemySecondStationPurchase(_rules, _plan, factionModel, secondStation,
                productionAccess, enemyStructurePlacementService, economyModel, stateProvider, stationPressure,
                requestFactory, purchaseProcessor, owner);
            _surplus = new EnemySurplusPurchase(_rules, _ships, _wings, _plan, factionModel, economyModel, stationPressure,
                requestFactory, purchaseProcessor, _recorder, owner);
            _parallelInterceptor = new EnemyParallelInterceptorPurchase(_wings, _plan, economyModel, stationPressure,
                requestFactory, purchaseProcessor, _recorder, owner);
        }

        public void Start()
        {
            _observedReleaseVersion = _unitLimitModel.ReleaseVersion;
            if (_workHandle == null)
            {
                EnemyAiDifficultyProfile profile = EnemyAiDifficultyProfile.Get(_owner.Difficulty);
                float interval = Mathf.Max(MINIMUM_PRODUCTION_INTERVAL, profile.DecisionInterval * 2f);
                _workHandle = _scheduler.Register(_owner.Id, interval, 0f, RunScheduledProduction);
            }
            else
            {
                _scheduler.MarkDue(_workHandle);
            }
        }

        public void Dispose()
        {
            if (_workHandle == null)
            {
                return;
            }

            _scheduler.Unregister(_workHandle);
            _workHandle = null;
        }

        public void Tick(float deltaTime)
        {
            if (_workHandle == null || !_productionAccess.CanProduce)
            {
                return;
            }

            if (_observedReleaseVersion != _unitLimitModel.ReleaseVersion)
            {
                _observedReleaseVersion = _unitLimitModel.ReleaseVersion;
                _scheduler.MarkDue(_workHandle);
            }
        }


        private void RunScheduledProduction()
        {
            if (!_productionAccess.CanProduce)
            {
                return;
            }

            EvaluateProduction();
        }

        private void EvaluateProduction()
        {
            using var sample = _evaluateMarker.Auto();
            _plan.Evaluate();
            // A pure count: no early buy changes it before it returns.
            int shipCount = _rules.CountReservedShips();
            // Last tick's cap flag: it is rewritten after the main choice below.
            foreach (IEnemyPurchaseStep purchase in _earlyPurchases)
            {
                if (purchase.TryBuy(shipCount, _capacityBlocked))
                {
                    return;
                }
            }

            int miningFacilityCount = _rules.CountReservedMiningFacilities();
            int defensePlatformCount = _rules.CountReservedDefensePlatforms();
            bool canPlaceStructure = _enemyStructurePlacementService.TryGetPosition(out _);
            bool hasMiningSelection = _structures.TrySelectMiningFacility(
                out KeyValuePair<MiningFacilityType, FactionData> mining);
            // Lost miners come back one per MINER_REBUY_INTERVAL, and none while the base is threatened or after its loss.
            bool isMinerRebuy = miningFacilityCount < _peakMiningCount;
            bool minerAllowed = _enemyStructurePlacementService.CanPlaceMiner &&
                                (!isMinerRebuy || BattleClock.CurrentElapsed >= _nextMinerRebuyTime);
            _peakMiningCount = Math.Max(_peakMiningCount, miningFacilityCount);
            bool hasMiningOption = canPlaceStructure && hasMiningSelection && minerAllowed;
            bool canBuildMining = hasMiningOption && _rules.IsAffordable(mining.Value);
            _structures.TrackPlatformLosses();
            // A small fleet takes the cheapest platform: a big one would cost it the ships of its opening.
            bool hasDefenseSelection = _structures.TrySelectDefense(shipCount < EnemyShipPicker.SAVING_MIN_SHIPS,
                _capacityBlocked, out KeyValuePair<DefendPlatformType, FactionData> defense);

            KeyValuePair<SquadronType, FactionData> squadron = default;
            KeyValuePair<ShipType, FactionData> ship = default;
            _stationPressure.DefenderArrivalSeconds = _stationPressure.HasPressure
                ? _ships.GetQuickestDefenderArrival() : float.PositiveInfinity;
            bool critical = _stationPressure.IsStationCritical;
            bool canOrderShips = _ships.CanOrderAnyShip();
            // P1 (user 2026-11-23): a station about to fall buys the best defender it can pay for now and that arrives
            // in time; with none payable the counter path below buys what it can.
            bool hasDefenseShip = critical && canOrderShips &&
                                  _ships.TrySelectShip(shipCount, _capacityBlocked, out ship, requireAffordable: true);
            bool hasSquadronRoom = _wings.HasSquadronRoom(shipCount);
            bool needsCaptureWings = !critical && _wings.CountCaptureWings() < _wings.GetCaptureWingTarget();
            // A small or losing fleet buys what fights now; only a strong fleet may save for a unit it cannot pay.
            // User rule 2026-12-06: money buys cheap units now only when something precious is attacked (own or team
            // station, a held zone); otherwise the fleet plan saves for its Standard/Quality picks. The old rule (fewer
            // than 10 ships or weaker than every known hostile) kept a small Rebel fleet on Cheap picks for the whole
            // battle (341 Cheap picks, all buy-now).
            bool buyNow = _stationPressure.HasPressure || _stateProvider.HasTeamStationPressure ||
                          _stateProvider.HoldsZoneUnderAttack;
            // Normal buying fills the fleet plan's jobs; a critical station, missing capture wings, a dying fleet and the
            // level-1 opening keep their own paths. With open jobs and nothing payable the plan waits (no round-robin).
            string planOff = _plan.GetPlanOffReason(critical, needsCaptureWings);
            if (planOff == EnemyFleetPlanPicker.PLAN_OFF_EMERGENCY)
            {
                _plan.ReleaseKeptPick();
            }

            bool usePlan = planOff == EnemyFleetPlanPicker.PLAN_ON;
            UnitTypeId pickId = default;
            FactionData pickData = null;
            bool pickedByPlan = usePlan && _plan.TrySelectPlanUnit(shipCount, hasSquadronRoom, buyNow,
                out pickId, out pickData);
            bool hasPick = pickedByPlan || !usePlan && !hasDefenseShip && !needsCaptureWings && _ships.TrySelectCounterUnit(
                !hasSquadronRoom || !critical && canOrderShips && _decisionModel.NeedsMinimumFleet(shipCount),
                hasSquadronRoom, buyNow, true, out pickId, out pickData);
            bool hasSquadronFallback = !hasPick && !usePlan && (needsCaptureWings || !critical && !canOrderShips) &&
                                       _wings.TrySelectSquadron(shipCount, out squadron, needsCaptureWings) &&
                                       _rules.IsAffordable(squadron.Value);
            // Under station pressure money buys what can fight now; saving for a capital loses the station.
            bool balanceTried = !critical && !usePlan && !hasPick && !hasSquadronFallback && canOrderShips;
            bool hasShip = hasDefenseShip ||
                           balanceTried && _ships.TrySelectShip(shipCount, _capacityBlocked, out ship,
                               requireAffordable: buyNow, respectJobTargets: true);
            // D4: every ship job at its limit → no ship this tick; the money stays for the next wave's targets.
            _recorder.RecordShipBuyHeld(balanceTried && !hasShip && _ships.AllShipJobsFull);
            // F4: with nothing that arrives in time, the quickest paid ship still defends the falling station.
            if (critical && !hasPick && !hasShip && !hasSquadronFallback && canOrderShips &&
                _ships.TrySelectShip(shipCount, _capacityBlocked, out ship, requireAffordable: true,
                    allowLateDefender: true))
            {
                hasShip = true;
            }

            bool hasShipOption = hasPick || hasShip || hasSquadronFallback;
            FactionData shipChoice = hasPick ? pickData : hasShip ? ship.Value : squadron.Value;
            // W46: a choice that does not fit the free capacity keeps being saved for, but money for both it and an
            // affordable ship that fits buys the fitting ship now.
            KeyValuePair<ShipType, FactionData> fitting = default;
            // The fleet plan already prefers a fitting unit of a short job; at the cap its choice waits for the cap rules.
            bool buysFittingShip = !critical && !pickedByPlan && hasShipOption && canOrderShips &&
                !_rules.FitsRemainingCapacity(shipChoice) &&
                _ships.TrySelectShip(shipCount, _capacityBlocked, out fitting, requireAffordable: true,
                    respectJobTargets: true) &&
                _economyModel.Money >= shipChoice.Price + fitting.Value.Price;
            if (buysFittingShip)
            {
                UnitTypeId savedFor = hasPick ? pickId : hasShip
                    ? UnitTypeId.Ship(ship.Key) : UnitTypeId.Squadron(squadron.Key);
                _recorder.RecordFittingShip(fitting.Key, fitting.Value.Price, savedFor, shipChoice.Price);
                ship = fitting;
                hasShip = true;
                hasPick = false;
                hasSquadronFallback = false;
                shipChoice = fitting.Value;
            }
            NoteShipLosses(shipCount);
            DefenseReserve = _ships.GetShipReserve(hasShipOption, shipChoice, _lastShipLossAt);
            bool canBuildShip = hasShipOption && _rules.IsAffordable(shipChoice) && _rules.FitsRemainingCapacity(shipChoice);
            // A fleet at the unit limit cannot spend on ships, so held zones take further platforms.
            bool shipBlockedByCapacity = hasShipOption && _rules.IsAffordable(shipChoice) && !canBuildShip;
            UnitTypeId combatChoice = hasPick ? pickId : hasShip
                ? UnitTypeId.Ship(ship.Key) : UnitTypeId.Squadron(squadron.Key);
            // Plan Step 4: a combat unit beside the plan (counter, fitting, fallback ship or wing) leaves the money of a
            // kept plan pick. Held, it is not offered to the category choice this tick; no saving or capacity row.
            bool shipHeldBySaving = canBuildShip && !pickedByPlan && !_plan.LeavesSavedMoney(
                GetPurchasePath(EnemyProductionCategory.Ship, false, false, buysFittingShip, hasPick, critical),
                combatChoice.ToString(), shipChoice.Price);
            // A paid fleet-plan battlecruiser or dreadnought short only of room asks the controller to free it from the
            // waiting reserve (spectator 2026-12-06 00:28: Resurgent saved for 946 checks at 240/240 capacity with 1M
            // banked). Smaller picks never refund: at 00:43 every Victory pick swapped waiting ships for new ones.
            // Online battle 20261206_205101: a Rebel AI sat at 240/240 with 80–135k for 15 minutes. A rich fleet (money
            // ≥ RICH_REFUND_PRICE_SCALE × the ship) also refunds for smaller plan ships; refunds only take waiting ships
            // at most half the new ship's size, so like-for-like swaps cannot loop.
            // No ship option → no choice to price (shipChoice is null).
            bool richAtCap = hasShipOption && _economyModel.Money >= RICH_REFUND_PRICE_SCALE * shipChoice.Price;
            _factionModel.SavedShipRoomNeeded = pickedByPlan && !critical && shipBlockedByCapacity && pickId.IsShip &&
                (richAtCap || _profileCatalog.Get(pickId).ShipClass is ShipClass.BattleCruiser or ShipClass.Dreadnought)
                ? shipChoice.UnitCapacity - (_rules.PurchaseCapacityLimit - _unitLimitModel.CurrentUnitCapacity)
                : 0;
            _factionModel.SavedShipCapacity = _factionModel.SavedShipRoomNeeded > 0 ? shipChoice.UnitCapacity : 0;
            // User 2026-12-07: Acclamators queued before a level-up hold the money and the queue a better plan ship needs:
            // the controller cancels queued ships of at most half its price to pay for it.
            // Battle 20261207_152659: in DefendBase the other buy paths spent the refund in the same tick (Bothans and
            // MC30s), 243 refunds in a loop and no Viscount. No refund while the fleet defends or a team station is pressed.
            bool savesForPlanShip = pickedByPlan && !critical && pickId.IsShip && !_rules.IsAffordable(shipChoice) &&
                                    _plan.SavedPickPrice > 0f && !_stateProvider.IsFightingUnequal && !buyNow &&
                                    !_stateProvider.DefendsBase;
            _factionModel.SavedShipMoneyNeeded = savesForPlanShip ? shipChoice.Price - _economyModel.Money : 0f;
            _factionModel.SavedShipPrice = savesForPlanShip ? shipChoice.Price : 0f;
            // No platforms while a team station is under pressure and a ship can be bought.
            bool platformsBlockedByPressure = canBuildShip && _stateProvider.HasTeamStationPressure;
            // P5: ships that fit the free capacity come first while the fleet is below its minimum or the money cannot
            // pay both the ship and the platform: then only the first platform of the station ring or of a held zone
            // is placed. Otherwise platforms grow with the faction level (2026-11-29 F2, D1: ships first if poor).
            bool shipsCompeteForMoney = hasShipOption ? !shipBlockedByCapacity : canOrderShips && _ships.HasFittingShipType();
            bool fundsShipAndPlatform = hasShipOption && hasDefenseSelection &&
                                        _economyModel.Money >= shipChoice.Price + defense.Value.Price;
            bool firstPlatformsOnly = shipsCompeteForMoney &&
                                      (_decisionModel.NeedsMinimumFleet(shipCount) || !fundsShipAndPlatform);
            // Plan Step 4: platforms past the first ones leave the money of a kept plan pick. The first platforms keep
            // their own rule above (they are placed while the fleet saves); with the plan pick as the ship choice the
            // fundsShipAndPlatform rule already equals this floor.
            bool canBuildDefense = CanBuildDefense(hasDefenseSelection, defense, shipBlockedByCapacity,
                    platformsBlockedByPressure, firstPlatformsOnly) &&
                (firstPlatformsOnly || _plan.LeavesSavedMoney("platform", StructureKeys.Get(defense.Key), defense.Value.Price));
            if (_stationPressure.IsStationCritical && !hasShipOption)
            {
                _recorder.RecordCriticalWait();
            }
            if (shipBlockedByCapacity)
            {
                _recorder.RecordCapSpend(hasDefenseSelection, canBuildDefense);
            }

            _capacityBlocked = shipBlockedByCapacity;
            _factionModel.IsAtUnitCap = shipBlockedByCapacity;
            bool choiceFits = hasShipOption && _rules.FitsRemainingCapacity(shipChoice);
            // A big ship that does not fit yet may still be saved for: it is built for the fleet after the next losses.
            bool savingForShip = !critical && hasShipOption && !canBuildShip;
            if (savingForShip)
            {
                _recorder.TrackSaving(combatChoice.ToString());
            }

            float savingForSeconds = _recorder.GetSavingForSeconds();
            if (hasShipOption && !canBuildShip)
            {
                string waitReason = !_rules.IsAffordable(shipChoice) ? "saving" : "capacity";
                // Capacity rows name the best ship that fits and can be paid now ("none" when nothing fits).
                string bestFit = !choiceFits && canOrderShips &&
                    _ships.TrySelectShip(shipCount, _capacityBlocked, out KeyValuePair<ShipType, FactionData> bestFitShip,
                        requireAffordable: true)
                    ? UnitKeys.Get(bestFitShip.Key) : "none";
                _recorder.RecordShipWait(combatChoice, _unitLimitModel.CurrentUnitCapacity, _rules.PurchaseCapacityLimit,
                    _unitLimitModel.DeployedUnitCapacity, _battleRules.MaxUnitCapacity, shipChoice,
                    _ships.GetArrivalSeconds(combatChoice, shipChoice), savingForSeconds, choiceFits, bestFit, waitReason);
            }
            FactionData levelData = SelectLevelUpgrade();
            bool hasLevelUpOption = levelData != null;
            bool canLevelUp = levelData != null && levelData.Price <= _economyModel.Money;
            bool canResearchIncome = _researchPicker.TrySelectResearch(true, out ResearchType incomeResearch,
                                         out ResearchTierData incomeTier) &&
                                     _rules.IsAffordable(incomeTier.FactionData);
            bool canResearchPriorityIncome = canResearchIncome &&
                incomeResearch is ResearchType.IncreasedProduction or ResearchType.IncreasedStationIncome;
            // User 2026-12-06: orbital weapons come during a station assault, for the ion charge against its shields.
            bool assaulting = _stateProvider.AssaultsBase;
            bool canResearchCombat = _researchPicker.TrySelectResearch(false, out ResearchType combatResearch,
                                         out ResearchTierData combatTier, preferOrbital: assaulting) &&
                                     _rules.IsAffordable(combatTier.FactionData) &&
                                     BattleClock.CurrentElapsed >= _nextCombatResearchTime;
            bool orbitalForAssault = canResearchCombat && assaulting && combatResearch == ResearchType.OrbitalWeapons;
            // P6: at the unit cap the ship waits for a free slot, not for money: research is not held back.
            if (savingForShip && !shipBlockedByCapacity)
            {
                float nonCompetingCap = shipChoice.Price * NON_COMPETING_RESEARCH_SHARE;
                if (canResearchIncome && !canResearchPriorityIncome && incomeTier.FactionData.Price > nonCompetingCap)
                {
                    canResearchIncome = false;
                }

                if (canResearchCombat && !orbitalForAssault && combatTier.FactionData.Price > nonCompetingCap)
                {
                    canResearchCombat = false;
                }
            }
            // User 2026-12-06: combat research (shields, defenses, engines, weapons, structures) is good to have, not
            // mandatory: it only spends money left over after the next ship (battle 20261206_193905: shields,
            // defenses, a hero and station income research took the Victory II savings five times).
            // Only a ship holds it back: a fallback wing is not the next ship.
            bool nextIsShip = hasShip || hasPick && pickId.IsShip;
            if (canResearchCombat && !orbitalForAssault && nextIsShip && !shipBlockedByCapacity && !critical &&
                _economyModel.Money - combatTier.FactionData.Price < shipChoice.Price)
            {
                canResearchCombat = false;
            }

            // Plan Step 4: combat research also leaves the money of a kept plan pick, under the exemptions above
            // (orbital weapons for a station assault; P6 at the unit cap).
            if (canResearchCombat && !orbitalForAssault && !shipBlockedByCapacity &&
                !_plan.LeavesSavedMoney("combatResearch", combatResearch.ToString(), combatTier.FactionData.Price))
            {
                canResearchCombat = false;
            }

            int miningFacilityTarget = _structures.GetMiningFacilityTarget();
            UpdateAssaultSurplus(levelData, incomeTier);
            bool secondStationLevelDue = _structures.IsSecondStationLevelDue(critical, out FactionData secondLevelData);
            float secondStationReserve = GetSecondStationReserve(critical, secondStationLevelDue, secondLevelData);

            if (!canResearchPriorityIncome && !_stationPressure.IsStationCritical && _scout.TryBuy(shipCount,
                    hasMiningSelection && miningFacilityCount < miningFacilityTarget,
                    canPlaceStructure))
            {
                return;
            }

            var snapshot = new EnemyProductionSnapshot(
                _stateProvider.DefendsBase,
                miningFacilityCount,
                shipCount,
                _unitLimitModel.ShipOrdersCount,
                defensePlatformCount,
                _factionModel.CurrentLevel,
                miningFacilityTarget,
                canBuildDefense ? defensePlatformCount + 1 : defensePlatformCount,
                hasMiningOption,
                hasShipOption,
                canBuildShip && !shipHeldBySaving,
                canBuildMining,
                canBuildDefense,
                hasLevelUpOption,
                canLevelUp,
                canResearchIncome,
                canResearchCombat,
                // Before the first corvette is allowed, missing capture wings are the opening fleet.
                canOrderShips || needsCaptureWings && hasSquadronFallback,
                _stationPressure.IsStationCritical,
                canResearchPriorityIncome);
            EnemyProductionCategory category = _decisionModel.Evaluate(snapshot);
            // P7: the second station follows miners and a due station level, and is never bought while critical.
            bool minersMissing = snapshot.MiningFacilityCount < snapshot.MiningFacilityTarget && snapshot.HasMiningOption;
            if (category is not (EnemyProductionCategory.Mining or EnemyProductionCategory.Level) && !minersMissing &&
                !_decisionModel.IsLevelDue(snapshot) && _secondStationPurchase.TryBuyStation(critical))
            {
                return;
            }
            // A second-station upgrade follows miners, priority income research and a due station level, and comes
            // before combat research, platforms and ships.
            if (secondStationLevelDue && _rules.IsAffordable(secondLevelData) &&
                category is not (EnemyProductionCategory.Mining or EnemyProductionCategory.Level) &&
                !(category == EnemyProductionCategory.Research && canResearchIncome) &&
                !(category == EnemyProductionCategory.None && _decisionModel.IsLevelDue(snapshot)) &&
                _secondStationPurchase.TryBuyLevel(secondLevelData, critical))
            {
                return;
            }
            // One build at a time while a satellite or mine waits, a level is due or an income tier is unaffordable,
            // except while the fleet is below its minimum: rebuilding the fleet is never throttled (P4).
            if (!_purchaseProcessor.IsUpgradingStation && _purchaseProcessor.HasActiveProduction &&
                !critical && !_decisionModel.NeedsMinimumFleet(shipCount) &&
                category is (EnemyProductionCategory.Ship or EnemyProductionCategory.Defense) &&
                (PriorityConstructionPending || _decisionModel.IsLevelDue(snapshot) ||
                 incomeTier != null && !canResearchIncome))
            {
                return;
            }

            if (category == EnemyProductionCategory.None && _decisionModel.IsLevelDue(snapshot))
            {
                DefenseReserve = levelData.Price;
                _recorder.TrackSaving($"Level{_factionModel.CurrentLevel + 1}");
            }
            if (secondStationReserve > 0f && !_decisionModel.NeedsMinimumFleet(shipCount) &&
                (category is EnemyProductionCategory.Ship or EnemyProductionCategory.Defense ||
                 category == EnemyProductionCategory.Research && !canResearchIncome))
            {
                DefenseReserve = secondStationReserve;
                _recorder.TrackSaving(secondStationLevelDue ? $"SecondStationLevel{_secondStation.CurrentLevel + 1}" : "SecondStation");
                return;
            }
            // Fleet plan picks bypass the level-4 capital override: the plan's jobs already hold the capitals.
            bool boughtCapital = false;
            if (category == EnemyProductionCategory.Ship && !pickedByPlan && _factionModel.CurrentLevel >= 4 &&
                _stateProvider.PrefersAssaultCapitals &&
                _ships.TrySelectShip(shipCount, _capacityBlocked, out var capital, requireAffordable: true,
                    capitalOnly: true, respectJobTargets: true) &&
                _plan.LeavesSavedMoney("capital", UnitKeys.Get(capital.Key), capital.Value.Price))
            {
                ship = capital;
                hasPick = false;
                hasSquadronFallback = false;
                combatChoice = UnitTypeId.Ship(ship.Key);
                boughtCapital = true;
            }

            bool buildSquadron = !_stationPressure.IsStationCritical && !hasPick && !buysFittingShip &&
                                 category == EnemyProductionCategory.Ship &&
                                 (hasSquadronFallback ||
                                  !_decisionModel.NeedsMinimumFleet(shipCount) &&
                                  (_factionModel.CurrentLevel < 4 || !combatChoice.IsShip ||
                                   !_factionModel.IsAssaultCapital(combatChoice.ShipType, _profileCatalog.Get(combatChoice).ShipClass)) &&
                                  _wings.TrySelectSquadron(shipCount, out squadron, needsCaptureWings) &&
                                  _rules.IsAffordable(squadron.Value) &&
                                  _plan.LeavesSavedMoney("fallbackWing", UnitKeys.Get(squadron.Key),
                                      squadron.Value.Price));
            // Satellites and mines on captured sites are paid before any ship and any extra wing; only missing capture
            // wings keep being bought meanwhile.
            if (!critical && PriorityConstructionPending && category == EnemyProductionCategory.Ship &&
                !(buildSquadron && needsCaptureWings) && !(hasPick && !pickedByPlan && !pickId.IsShip))
            {
                return;
            }

            UnitRequest request = category switch
            {
                EnemyProductionCategory.Ship when hasPick && pickId.IsShip =>
                    _requestFactory.ConstructUnitRequest(pickData, pickId.ShipType),
                EnemyProductionCategory.Ship when hasPick =>
                    _requestFactory.ConstructUnitRequest(pickData, pickId.SquadronType),
                EnemyProductionCategory.Ship when buildSquadron =>
                    _requestFactory.ConstructUnitRequest(squadron.Value, squadron.Key),
                EnemyProductionCategory.Ship =>
                    _requestFactory.ConstructUnitRequest(ship.Value, ship.Key),
                EnemyProductionCategory.Mining =>
                    _requestFactory.ConstructUnitRequest(mining.Value, mining.Key),
                EnemyProductionCategory.Defense =>
                    _requestFactory.ConstructUnitRequest(defense.Value, defense.Key),
                EnemyProductionCategory.Level =>
                    _requestFactory.ConstructUnitRequest(levelData, _factionModel.CurrentLevel),
                EnemyProductionCategory.Research when canResearchIncome =>
                    _researchPicker.CreateResearchRequest(incomeResearch, incomeTier),
                EnemyProductionCategory.Research =>
                    _researchPicker.CreateResearchRequest(combatResearch, combatTier),
                EnemyProductionCategory.None => null,
                _ => throw new ArgumentOutOfRangeException(nameof(category))
            };

            // Miners still missing, a due station level and the second station's reserve come before an interceptor.
            float mandatoryCosts = secondStationReserve +
                (secondStationLevelDue ? secondLevelData.Price : 0f) +
                (_decisionModel.IsLevelDue(snapshot) ? levelData.Price : 0f) +
                (hasMiningSelection ? Math.Max(0, miningFacilityTarget - miningFacilityCount) * mining.Value.Price : 0f);
            if (request == null)
            {
                if (needsCaptureWings)
                {
                    _parallelInterceptor.TryBuy(shipCount, mandatoryCosts);
                }

                return;
            }

            DefenseReserve = request.FactionData.Price;

            if (DiagnosticsSwitches.DetailedConsoleLogs)
            {
                Debug.Log(
                $"[EnemyAI:Production] BattleTime={BattleClock.CurrentElapsed:F1}, Player={_owner.Id}:{FactionLogKeys.Get(_owner.Faction)}, State={_stateProvider.CurrentState}, " +
                $"FactionLevel={_factionModel.CurrentLevel}, Category={category}, Counter={hasPick && !pickedByPlan}, " +
                $"FleetPlan={pickedByPlan}, " +
                $"Unit={request.Id}, Mining={miningFacilityCount}/{miningFacilityTarget}, " +
                $"Defense={defensePlatformCount}/{snapshot.DefensePlatformTarget}, " +
                $"Cost={request.FactionData.Price}, " +
                $"Money={_economyModel.Money}");
            }

            _recorder.RecordPurchase(category, hasPick && !pickedByPlan, request,
                category == EnemyProductionCategory.Ship ? _ships.GetArrivalSeconds(
                    buildSquadron ? UnitTypeId.Squadron(squadron.Key) : combatChoice,
                    request.FactionData) : 0f,
                GetPurchasePath(category, pickedByPlan, boughtCapital, buysFittingShip, hasPick, critical), planOff);
            if (category is EnemyProductionCategory.Ship or EnemyProductionCategory.Level)
            {
                _recorder.ClearSaving();
            }
            float moneyBefore = _economyModel.Money;
            if (category == EnemyProductionCategory.Defense)
            {
                // Placement at completion uses the flags this purchase was checked with (W50).
                _purchaseProcessor.PurchaseDefense(request, shipBlockedByCapacity, firstPlatformsOnly);
                _structures.DelayPlatformTier(request.FactionData);
            }
            else
            {
                _purchaseProcessor.Purchase(request);
            }

            // Run G: the kept plan pick's saving ends here, once its purchase is processed (not on its payable tick).
            if (category == EnemyProductionCategory.Ship && pickedByPlan)
            {
                _plan.NoteBought(pickId);
            }

            if (category == EnemyProductionCategory.Ship && (request is ShipUnitRequest || pickedByPlan))
            {
                _surplus.TryBuy(moneyBefore, request.FactionData, pickedByPlan, _capacityBlocked);
            }

            if (category == EnemyProductionCategory.Mining && isMinerRebuy)
            {
                _nextMinerRebuyTime = BattleClock.CurrentElapsed + MINER_REBUY_INTERVAL;
            }

            if (category == EnemyProductionCategory.Research && !canResearchIncome)
            {
                _nextCombatResearchTime = BattleClock.CurrentElapsed + COMBAT_RESEARCH_INTERVAL;
            }

            if (needsCaptureWings)
            {
                _parallelInterceptor.TryBuy(shipCount, mandatoryCosts);
            }
        }

        private void NoteShipLosses(int shipCount)
        {
            if (_lastShipCount >= 0 && shipCount < _lastShipCount)
            {
                _lastShipLossAt = BattleClock.CurrentElapsed;
            }

            _lastShipCount = shipCount;
        }

        /// <summary>
        /// The purchase row's <c>path</c>: which choice bought a combat unit (plan, capital override, W46 fitting ship,
        /// counter pick, critical-station defender, else the fallback balance or wing pick); empty for other categories.
        /// </summary>
        private static string GetPurchasePath(EnemyProductionCategory category, bool pickedByPlan, bool boughtCapital,
            bool boughtFittingShip, bool hasPick, bool critical)
        {
            if (category != EnemyProductionCategory.Ship)
            {
                return "";
            }

            return pickedByPlan ? "plan"
                : boughtCapital ? "capital"
                : boughtFittingShip ? "fitting"
                : hasPick ? "counter"
                : critical ? "critical"
                : "fallback";
        }

        /// <summary>
        /// One platform queued or under construction at a time; its tier interval already filtered the selection (W50).
        /// A repair platform is never a first platform: it only joins armed ones (its position was checked at selection).
        /// L5 (2026-11-30 battle: 118k banked at the cap): a must-spend AI builds platforms in parallel. User 2026-12-07:
        /// so does any AI at the unit cap - with no ship to build, only the purchase queue and build time limit
        /// platforms, as for a player (battle 20261207_125225: 7.9k → 203k banked at 240/240).
        /// </summary>
        private bool CanBuildDefense(bool hasDefenseSelection, KeyValuePair<DefendPlatformType, FactionData> defense,
            bool shipBlockedByCapacity, bool platformsBlockedByPressure, bool firstPlatformsOnly)
        {
            bool isRepairPlatform = hasDefenseSelection && defense.Value.IsRepairPlatform;
            return (!_purchaseProcessor.HasPlatformInProgress || _factionModel.MustSpend || shipBlockedByCapacity) &&
                   !platformsBlockedByPressure && hasDefenseSelection && _rules.IsAffordable(defense.Value) &&
                   (isRepairPlatform
                       ? !firstPlatformsOnly
                       : _enemyStructurePlacementService.TryGetDefensePosition(shipBlockedByCapacity, firstPlatformsOnly,
                           EnemyPlatformTier.IsBig(defense.Value), out _));
        }

        /// <summary>The next main-station level, while this AI hosts production and the upgrade can be queued; else null.</summary>
        private FactionData SelectLevelUpgrade()
        {
            FactionData levelData = CanUpgradeStation ? _factionModel.GetCurrentLevelFactionData() : null;
            if (levelData != null &&
                !_purchaseProcessor.CanQueue(_factionModel.CurrentLevel.ToString(), levelData.MaxCount))
            {
                levelData = null;
            }

            return levelData;
        }

        /// <summary>
        /// The battle side's assault gate: money for <see cref="EnemyFactionModel.MINIMUM_ASSAULT_CAPITALS"/> of the
        /// cheapest available assault capital (from level 4) plus the next level and income tier.
        /// </summary>
        private void UpdateAssaultSurplus(FactionData levelData, ResearchTierData incomeTier)
        {
            float cheapestCapital = float.PositiveInfinity;
            if (_factionModel.CurrentLevel >= 4)
            {
                foreach (var option in _factionModel.ShipFactionData)
                {
                    if (_factionModel.IsAssaultCapital(option.Key, _profileCatalog.Get(UnitTypeId.Ship(option.Key)).ShipClass) &&
                        _rules.IsAvailable(UnitTypeId.Ship(option.Key), option.Value))
                    {
                        cheapestCapital = Mathf.Min(cheapestCapital, option.Value.Price);
                    }
                }
            }

            _factionModel.HasAssaultSurplus = _economyModel.Money >=
                EnemyFactionModel.MINIMUM_ASSAULT_CAPITALS * cheapestCapital + (levelData?.Price ?? 0f) + (incomeTier?.FactionData.Price ?? 0f);
        }

        /// <summary>
        /// From level 2 the second station's price is held before ships, like a due station level, so buying what fights
        /// now cannot starve it; after the main station falls the second station's upgrades are held the same way.
        /// </summary>
        private float GetSecondStationReserve(bool critical, bool secondStationLevelDue, FactionData secondLevelData)
        {
            float reserve = _structures.GetSecondStationReserve(critical);
            if (reserve <= 0f && secondStationLevelDue && _structures.IsSecondStationTheBase())
            {
                reserve = secondLevelData.Price;
            }

            return reserve;
        }
    }
}
