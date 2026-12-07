using System;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Squadrons;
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
        private const float STATION_PLACEMENT_RETRY_SECONDS = 10f;
        /// <summary>Wings capture the opening; the first corvette may be bought from this battle time.</summary>
        public const float OPENING_NO_CORVETTE_SECONDS = 30f;
        private const float NON_COMPETING_RESEARCH_SHARE = 0.25f;
        /// <summary>Money, as a multiple of a capacity-blocked plan ship's price, from which any plan ship may refund room.</summary>
        private const float RICH_REFUND_PRICE_SCALE = 5f;
        /// <summary>An own ship lost this recently means the fleet is fighting: a replacement is kept paid (P6).</summary>
        public const float RECENT_SHIP_LOSS_SECONDS = 60f;
        private const float PATROL_WING_RETRY_SECONDS = 60f;
        private const float SURPLUS_SHIP_FACTOR = 2f;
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
        private readonly ReinforcementData _reinforcementData;
        private readonly UnitCombatProfileCatalog _profileCatalog;
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly EnemyAiScheduler _scheduler;
        private readonly IEnemySquadronCommander _squadrons;
        private readonly SecondStationLevelModel _secondStation;

        private readonly EnemyPurchaseRules _rules;
        private readonly EnemyShipPicker _ships;
        private readonly EnemyWingPicker _wings;
        private readonly EnemyStructurePicker _structures;
        private readonly EnemyResearchPicker _researchPicker;
        private readonly EnemyFleetPlanPicker _plan;

        private EnemyAiScheduler.WorkHandle _workHandle;

        private int _observedReleaseVersion;
        private float _nextCombatResearchTime;
        private float _nextStationPlacementCheck;
        private string _savingUnit = "";
        /// <summary>The last evaluation's ship choice was affordable but blocked by the unit cap (W34 b).</summary>
        private bool _capacityBlocked;
        private float _savingSince = -1f;
        private int _lastShipCount = -1;
        private float _lastShipLossAt = float.NegativeInfinity;
        private float _patrolWingRetryAt = float.NegativeInfinity;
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
            ReinforcementData reinforcementData,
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
            IIncomeRate incomeRate)
        {
            _secondStation = secondStation;
            _squadrons = squadrons;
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
            _reinforcementData = reinforcementData;
            _enemyStructurePlacementService = enemyStructurePlacementService;
            _productionAccess = productionAccess;
            _rules = new EnemyPurchaseRules(purchaseProcessor, economyModel, productionAccess, factionModel, owner,
                unitLimitModel, reinforcementData, profileCatalog);
            _ships = new EnemyShipPicker(_rules, purchaseProcessor, economyModel, stateProvider,
                enemyStructurePlacementService, productionAccess, factionModel, owner, decisionModel, unitLimitModel,
                reinforcementData, forceBuilder, profileCatalog, counterModel, intel, stationPressure);
            _wings = new EnemyWingPicker(_rules, stateProvider, factionModel, owner, unitLimitModel, forceBuilder,
                profileCatalog, stationPressure, fleetPlan, _ships.LiveUnitCounts);
            _structures = new EnemyStructurePicker(_rules, purchaseProcessor, economyModel,
                enemyStructurePlacementService, productionAccess, factionModel, owner, unitLimitModel, secondStation);
            _researchPicker = new EnemyResearchPicker(_rules, purchaseProcessor, requestFactory, research);
            _plan = new EnemyFleetPlanPicker(_rules, _ships, economyModel, stateProvider, factionModel, owner,
                decisionModel, unitLimitModel, reinforcementData, forceBuilder, profileCatalog, counterModel, intel,
                stationPressure, fleetPlan, incomeRate);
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
            if (TryBuyPatrolWing())
            {
                return;
            }

            int shipCount = _rules.CountReservedShips();
            if (TryBuyHeroWing(shipCount))
            {
                return;
            }

            if (TryBuyHeroShip(shipCount))
            {
                return;
            }

            if (TryBuyAllySiegePlatform())
            {
                return;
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
            bool needsCaptureWings = !critical && _rules.CountReservedSquadrons() + _wings.CountHangarSquadrons() <
                _wings.GetCaptureWingTarget();
            // A small or losing fleet buys what fights now; only a strong fleet may save for a unit it cannot pay.
            // User rule 2026-12-06: money buys cheap units now only when something precious is attacked (own or team
            // station, a held zone); otherwise the fleet plan saves for its Standard/Quality picks. The old rule (fewer
            // than 10 ships or weaker than every known hostile) kept a small Rebel fleet on Cheap picks for the whole
            // battle (341 Cheap picks, all buy-now).
            bool buyNow = _stationPressure.HasPressure || _stateProvider.HasTeamStationPressure ||
                          _stateProvider.HoldsZoneUnderAttack;
            // Normal buying fills the fleet plan's jobs; a critical station, missing capture wings, a dying fleet and the
            // level-1 opening keep their own paths. With open jobs and nothing payable the plan waits (no round-robin).
            bool usePlan = _plan.UsesFleetPlan(critical, needsCaptureWings);
            UnitTypeId pickId = default;
            FactionData pickData = null;
            bool pickedByPlan = usePlan && _plan.TrySelectPlanUnit(shipCount, hasSquadronRoom, buyNow,
                out pickId, out pickData);
            bool hasPick = pickedByPlan || !usePlan && !hasDefenseShip && !needsCaptureWings && _ships.TrySelectCounterUnit(
                !hasSquadronRoom || !critical && canOrderShips && _decisionModel.NeedsMinimumFleet(shipCount),
                hasSquadronRoom, buyNow, out pickId, out pickData);
            bool hasSquadronFallback = !hasPick && !usePlan && (needsCaptureWings || !critical && !canOrderShips) &&
                                       _wings.TrySelectSquadron(shipCount, out squadron, needsCaptureWings) &&
                                       _rules.IsAffordable(squadron.Value);
            // Under station pressure money buys what can fight now; saving for a capital loses the station.
            bool hasShip = hasDefenseShip ||
                           !critical && !usePlan && !hasPick && !hasSquadronFallback && canOrderShips &&
                           _ships.TrySelectShip(shipCount, _capacityBlocked, out ship, requireAffordable: buyNow);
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
                _ships.TrySelectShip(shipCount, _capacityBlocked, out fitting, requireAffordable: true) &&
                _economyModel.Money >= shipChoice.Price + fitting.Value.Price;
            if (buysFittingShip)
            {
                UnitTypeId savedFor = hasPick ? pickId : hasShip
                    ? UnitTypeId.Ship(ship.Key) : UnitTypeId.Squadron(squadron.Key);
                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "fittingShip",
                    FormattableString.Invariant(
                        $"unit={fitting.Key};cost={fitting.Value.Price};savingFor={savedFor};savingCost={shipChoice.Price};money={_economyModel.Money:F1}"));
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
                                    _stateProvider.CurrentState != EnemyStrategicState.DefendBase;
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
            // One platform queued or under construction at a time; its tier interval already filtered the selection (W50).
            // A repair platform is never a first platform: it only joins armed ones (its position was checked at selection).
            bool isRepairPlatform = hasDefenseSelection && EnemyRepairPlatformRule.IsRepairPlatform(defense.Key);
            // L5 (2026-11-30 battle: 118k banked at the cap): a must-spend AI builds platforms in parallel. User
            // 2026-12-07: so does any AI at the unit cap - with no ship to build, only the purchase queue and build time
            // limit platforms, as for a player (battle 20261207_125225: 7.9k → 203k banked at 240/240).
            bool canBuildDefense = (!_purchaseProcessor.HasPlatformInProgress || _factionModel.MustSpend ||
                                    shipBlockedByCapacity) &&
                !platformsBlockedByPressure && hasDefenseSelection && _rules.IsAffordable(defense.Value) &&
                (isRepairPlatform
                    ? !firstPlatformsOnly
                    : _enemyStructurePlacementService.TryGetDefensePosition(shipBlockedByCapacity, firstPlatformsOnly,
                        EnemyPlatformTier.IsBig(defense.Value), out _));
            UnitTypeId combatChoice = hasPick ? pickId : hasShip
                ? UnitTypeId.Ship(ship.Key) : UnitTypeId.Squadron(squadron.Key);
            if (_stationPressure.IsStationCritical && !hasShipOption)
            {
                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "production-wait",
                    FormattableString.Invariant($"critical=True;etaSeconds=Infinity;timeToLoss={_stationPressure.EstimatedTimeToLossSeconds:F1};") +
                    "reason=no affordable combat unit can arrive before station loss");
            }
            if (shipBlockedByCapacity)
            {
                RecordCapSpend(hasDefenseSelection, canBuildDefense);
            }

            _capacityBlocked = shipBlockedByCapacity;
            _factionModel.IsAtUnitCap = shipBlockedByCapacity;
            bool choiceFits = hasShipOption && _rules.FitsRemainingCapacity(shipChoice);
            // A big ship that does not fit yet may still be saved for: it is built for the fleet after the next losses.
            bool savingForShip = !critical && hasShipOption && !canBuildShip;
            if (savingForShip)
            {
                TrackSaving(combatChoice.ToString());
            }

            float savingForSeconds = GetSavingForSeconds();
            if (hasShipOption && !canBuildShip)
            {
                string waitReason = !_rules.IsAffordable(shipChoice) ? "saving" : "capacity";
                // Capacity rows name the best ship that fits and can be paid now ("none" when nothing fits).
                string bestFit = !choiceFits && canOrderShips &&
                    _ships.TrySelectShip(shipCount, _capacityBlocked, out KeyValuePair<ShipType, FactionData> bestFitShip,
                        requireAffordable: true)
                    ? bestFitShip.Key.ToString() : "none";
                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "production-wait",
                    FormattableString.Invariant($"unit={combatChoice};capacity={_unitLimitModel.CurrentUnitCapacity}/{_rules.PurchaseCapacityLimit};live={_unitLimitModel.DeployedUnitCapacity}/{_reinforcementData.MaxUnitCapacity};required={shipChoice.UnitCapacity};cost={shipChoice.Price};money={_economyModel.Money:F1};critical={_stationPressure.IsStationCritical};criticalCause={_stationPressure.CriticalCause};etaSeconds={_ships.GetArrivalSeconds(combatChoice, shipChoice):F1};timeToLoss={_stationPressure.EstimatedTimeToLossSeconds:F1};saving={_savingUnit};savingFor={savingForSeconds:F1};fits={choiceFits};bestFit={bestFit};reason={waitReason}"));
            }
            FactionData levelData = CanUpgradeStation ? _factionModel.GetCurrentLevelFactionData() : null;
            if (levelData != null &&
                !_purchaseProcessor.CanQueue(_factionModel.CurrentLevel.ToString(), levelData.MaxCount))
            {
                levelData = null;
            }
            bool hasLevelUpOption = levelData != null;
            bool canLevelUp = levelData != null && levelData.Price <= _economyModel.Money;
            bool canResearchIncome = _researchPicker.TrySelectResearch(true, out ResearchType incomeResearch,
                                         out ResearchTierData incomeTier) &&
                                     _rules.IsAffordable(incomeTier.FactionData);
            bool canResearchPriorityIncome = canResearchIncome &&
                incomeResearch is ResearchType.IncreasedProduction or ResearchType.IncreasedStationIncome;
            // User 2026-12-06: orbital weapons come during a station assault, for the ion charge against its shields.
            bool assaulting = _stateProvider.CurrentState == EnemyStrategicState.AssaultBase;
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

            int miningFacilityTarget = _structures.GetMiningFacilityTarget();

            float cheapestCapital = float.PositiveInfinity;
            if (_factionModel.CurrentLevel >= 4)
            {
                foreach (var option in _factionModel.ShipFactionData)
                {
                    if (_factionModel.IsAssaultCapital(option.Key, _profileCatalog.Get(UnitTypeId.Ship(option.Key)).ShipClass) &&
                        _rules.IsAvailable(option.Value))
                    {
                        cheapestCapital = Mathf.Min(cheapestCapital, option.Value.Price);
                    }
                }
            }

            _factionModel.HasAssaultSurplus = _economyModel.Money >=
                EnemyFactionModel.MINIMUM_ASSAULT_CAPITALS * cheapestCapital + (levelData?.Price ?? 0f) + (incomeTier?.FactionData.Price ?? 0f);

            bool secondStationLevelDue = _structures.IsSecondStationLevelDue(critical, out FactionData secondLevelData);
            // From level 2 the second station's price is held before ships, like a due station level, so buying what
            // fights now cannot starve it; after the main station falls the second station's upgrades are held the same way.
            float secondStationReserve = _structures.GetSecondStationReserve(critical);
            if (secondStationReserve <= 0f && secondStationLevelDue && _structures.IsSecondStationTheBase())
            {
                secondStationReserve = secondLevelData.Price;
            }

            if (!canResearchPriorityIncome && !_stationPressure.IsStationCritical && TryBuyScout(shipCount,
                    hasMiningSelection && miningFacilityCount < miningFacilityTarget,
                    canPlaceStructure))
            {
                return;
            }

            var snapshot = new EnemyProductionSnapshot(
                _stateProvider.CurrentState,
                miningFacilityCount,
                shipCount,
                _unitLimitModel.ShipOrdersCount,
                defensePlatformCount,
                _factionModel.CurrentLevel,
                miningFacilityTarget,
                canBuildDefense ? defensePlatformCount + 1 : defensePlatformCount,
                hasMiningOption,
                hasShipOption,
                canBuildShip,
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
                !_decisionModel.IsLevelDue(snapshot) && TryBuySecondStation(critical))
            {
                return;
            }
            // A second-station upgrade follows miners, priority income research and a due station level, and comes
            // before combat research, platforms and ships.
            if (secondStationLevelDue && _rules.IsAffordable(secondLevelData) &&
                category is not (EnemyProductionCategory.Mining or EnemyProductionCategory.Level) &&
                !(category == EnemyProductionCategory.Research && canResearchIncome) &&
                !(category == EnemyProductionCategory.None && _decisionModel.IsLevelDue(snapshot)) &&
                TryBuySecondStationLevel(secondLevelData, critical))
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
                TrackSaving($"Level{_factionModel.CurrentLevel + 1}");
            }
            if (secondStationReserve > 0f && !_decisionModel.NeedsMinimumFleet(shipCount) &&
                (category is EnemyProductionCategory.Ship or EnemyProductionCategory.Defense ||
                 category == EnemyProductionCategory.Research && !canResearchIncome))
            {
                DefenseReserve = secondStationReserve;
                TrackSaving(secondStationLevelDue ? $"SecondStationLevel{_secondStation.CurrentLevel + 1}" : "SecondStation");
                return;
            }
            // Fleet plan picks bypass the level-4 capital override: the plan's jobs already hold the capitals.
            if (category == EnemyProductionCategory.Ship && !pickedByPlan && _factionModel.CurrentLevel >= 4 &&
                _stateProvider.CurrentState is (EnemyStrategicState.Consolidate or EnemyStrategicState.AssaultBase or
                    EnemyStrategicState.RaidStructures) &&
                _ships.TrySelectShip(shipCount, _capacityBlocked, out var capital, requireAffordable: true,
                    capitalOnly: true))
            {
                ship = capital;
                hasPick = false;
                hasSquadronFallback = false;
                combatChoice = UnitTypeId.Ship(ship.Key);
            }

            bool buildSquadron = !_stationPressure.IsStationCritical && !hasPick && !buysFittingShip &&
                                 category == EnemyProductionCategory.Ship &&
                                 (hasSquadronFallback ||
                                  !_decisionModel.NeedsMinimumFleet(shipCount) &&
                                  (_factionModel.CurrentLevel < 4 || !combatChoice.IsShip ||
                                   !_factionModel.IsAssaultCapital(combatChoice.ShipType, _profileCatalog.Get(combatChoice).ShipClass)) &&
                                  _wings.TrySelectSquadron(shipCount, out squadron, needsCaptureWings) &&
                                  _rules.IsAffordable(squadron.Value));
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
                    TryBuyParallelInterceptor(shipCount, mandatoryCosts);
                }

                return;
            }

            DefenseReserve = request.FactionData.Price;

            if (DiagnosticsSwitches.DetailedConsoleLogs)
            {
                Debug.Log(
                $"[EnemyAI:Production] BattleTime={BattleClock.CurrentElapsed:F1}, Player={_owner.Id}:{_owner.Faction}, State={_stateProvider.CurrentState}, " +
                $"FactionLevel={_factionModel.CurrentLevel}, Category={category}, Counter={hasPick && !pickedByPlan}, " +
                $"FleetPlan={pickedByPlan}, " +
                $"Unit={request.Id}, Mining={miningFacilityCount}/{miningFacilityTarget}, " +
                $"Defense={defensePlatformCount}/{snapshot.DefensePlatformTarget}, " +
                $"Cost={request.FactionData.Price}, " +
                $"Money={_economyModel.Money}");
            }

            EnemyAiTelemetry.RecordPurchase(_owner.Id, _owner.Faction, _stateProvider.CurrentState, category,
                hasPick && !pickedByPlan, request.Id, request.FactionData.Price, _economyModel.Money,
                _stationPressure.IsStationCritical,
                category == EnemyProductionCategory.Ship ? _ships.GetArrivalSeconds(
                    buildSquadron ? UnitTypeId.Squadron(squadron.Key) : combatChoice,
                    request.FactionData) : 0f,
                _stationPressure.EstimatedTimeToLossSeconds,
                _savingUnit, GetSavingForSeconds());
            if (category is EnemyProductionCategory.Ship or EnemyProductionCategory.Level)
            {
                _savingUnit = "";
                _savingSince = -1f;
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

            if (category == EnemyProductionCategory.Ship && (request is ShipUnitRequest || pickedByPlan))
            {
                TryBuySurplusShip(moneyBefore, request.FactionData, pickedByPlan);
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
                TryBuyParallelInterceptor(shipCount, mandatoryCosts);
            }
        }

        /// <summary>
        /// From level 2, once its price is paid and no mandatory satellite or mine waits. Never while the station is
        /// critical (P7): that money buys defenders.
        /// </summary>
        private bool TryBuySecondStation(bool critical)
        {
            float now = BattleClock.CurrentElapsed;
            if (critical || now < _nextStationPlacementCheck || !_factionModel.HasSecondStationLevel ||
                _factionModel.AdditionalStationsBuilt != 0 || _productionAccess.ProductionHost != _owner.Id ||
                !_productionAccess.HasHostBase || PriorityConstructionPending)
            {
                return false;
            }

            FactionData data = _factionModel.SecondStationData;
            if (_economyModel.Money < data.Price ||
                !_rules.CanReserve<SecondStationUnitRequest>(SecondStationUnitRequest.REQUEST_ID, data))
            {
                return false;
            }

            _nextStationPlacementCheck = now + STATION_PLACEMENT_RETRY_SECONDS;
            if (!_enemyStructurePlacementService.TryGetSecondStationPosition(out _))
            {
                return false;
            }

            UnitRequest request = _requestFactory.ConstructSecondStationRequest(data);
            _purchaseProcessor.Purchase(request);
            EnemyAiTelemetry.RecordPurchase(_owner.Id, _owner.Faction, _stateProvider.CurrentState,
                EnemyProductionCategory.SecondStation, false, request.Id, data.Price, _economyModel.Money,
                critical, 0f, _stationPressure.EstimatedTimeToLossSeconds);
            return true;
        }

        private bool TryBuySecondStationLevel(FactionData data, bool critical)
        {
            UnitRequest request = _requestFactory.ConstructSecondStationLevelRequest(data, _secondStation.CurrentLevel);
            if (!_purchaseProcessor.CanQueue(request.Id, data.MaxCount))
            {
                return false;
            }

            _purchaseProcessor.Purchase(request);
            EnemyAiTelemetry.RecordPurchase(_owner.Id, _owner.Faction, _stateProvider.CurrentState,
                EnemyProductionCategory.SecondStationLevel, false, request.Id, data.Price, _economyModel.Money,
                critical, 0f, _stationPressure.EstimatedTimeToLossSeconds);
            return true;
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
        /// While money stays at <see cref="SURPLUS_SHIP_FACTOR"/> times the price of the ship just bought, the best ship
        /// that fits and is affordable with what is left is bought in the same cycle (W46). The 7 production pipelines
        /// and one waiting build per type (W18) end the loop; so does a purchase that spends nothing. From level 2:
        /// level-1 corvettes stay one at a time.
        /// </summary>
        /// <param name="byPlan">The first purchase filled a fleet plan job: the extra units fill the next short jobs.</param>
        private void TryBuySurplusShip(float moneyBefore, FactionData bought, bool byPlan)
        {
            if (!_factionModel.HasSurplusShipLevel || _stationPressure.IsStationCritical)
            {
                return;
            }

            float money = moneyBefore;
            float price = bought.Price;
            while (money >= SURPLUS_SHIP_FACTOR * price && TrySelectSurplusUnit(byPlan, out UnitRequest request))
            {
                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "surplusShip",
                    FormattableString.Invariant(
                        $"unit={request.Id};cost={request.FactionData.Price};money={_economyModel.Money:F1};plan={byPlan}"));
                RecordExtraPurchase(request);
                float beforePurchase = _economyModel.Money;
                _purchaseProcessor.Purchase(request);
                if (_economyModel.Money >= beforePurchase)
                {
                    return;
                }

                money = _economyModel.Money;
                price = request.FactionData.Price;
            }
        }

        /// <summary>A payable unit that fits now: the fleet plan's next pick, or the balance ship choice.</summary>
        private bool TrySelectSurplusUnit(bool byPlan, out UnitRequest request)
        {
            request = null;
            if (!byPlan)
            {
                if (!_ships.CanOrderAnyShip() || !_ships.TrySelectShip(_rules.CountReservedShips(), _capacityBlocked,
                        out KeyValuePair<ShipType, FactionData> extra, requireAffordable: true))
                {
                    return false;
                }

                request = _requestFactory.ConstructUnitRequest(extra.Value, extra.Key);
                return true;
            }
            int shipCount = _rules.CountReservedShips();
            _plan.Evaluate();
            if (!_plan.TrySelectPlanUnit(shipCount, _wings.HasSquadronRoom(shipCount), true,
                    out UnitTypeId id, out FactionData data) || !_rules.FitsRemainingCapacity(data))
            {
                return false;
            }

            request = id.IsShip
                ? _requestFactory.ConstructUnitRequest(data, id.ShipType)
                : _requestFactory.ConstructUnitRequest(data, id.SquadronType);
            return true;
        }

        private void TrackSaving(string unit)
        {
            if (_savingUnit == unit)
            {
                return;
            }

            _savingUnit = unit;
            _savingSince = BattleClock.CurrentElapsed;
        }

        private float GetSavingForSeconds() =>
            _savingSince >= 0f ? Mathf.Max(0f, BattleClock.CurrentElapsed - _savingSince) : 0f;

        /// <summary>
        /// Mining has no visible place to go: one fighter is bought to scout the fog for build space.
        /// The squadron commander flies a squadron to the scout target.
        /// </summary>
        private bool TryBuyScout(int shipCount, bool needsMining, bool canPlaceStructure)
        {
            if (!needsMining ||
                canPlaceStructure ||
                _rules.CountReservedSquadrons() > 0 ||
                !_enemyStructurePlacementService.TryGetScoutTarget(out _) ||
                !_wings.TrySelectSquadron(shipCount, out KeyValuePair<SquadronType, FactionData> scout, captureWing: true) ||
                !_rules.IsAffordable(scout.Value))
            {
                return false;
            }

            UnitRequest request = _requestFactory.ConstructUnitRequest(scout.Value, scout.Key);
            if (DiagnosticsSwitches.DetailedConsoleLogs)
            {
                Debug.Log(
                $"[EnemyAI:Production] BattleTime={BattleClock.CurrentElapsed:F1}, Player={_owner.Id}:{_owner.Faction}, Category=Scout, Unit={request.Id}, " +
                $"Cost={request.FactionData.Price}, Money={_economyModel.Money}");
            }

            RecordExtraPurchase(request);
            _purchaseProcessor.Purchase(request);
            return true;
        }

        /// <summary>A purchase row for a unit bought outside the main choice (surplus ship, scout, patrol wing, interceptor).</summary>
        private void RecordExtraPurchase(UnitRequest request) =>
            EnemyAiTelemetry.RecordPurchase(_owner.Id, _owner.Faction, _stateProvider.CurrentState,
                EnemyProductionCategory.Ship, false, request.Id, request.FactionData.Price, _economyModel.Money,
                _stationPressure.IsStationCritical, 0f, _stationPressure.EstimatedTimeToLossSeconds,
                _savingUnit, GetSavingForSeconds());

        /// <summary>
        /// From level 2 the patrol is a fighter or interceptor wing. When no wing can be spared, the cheapest one is
        /// bought outside the wing cap; one order per <see cref="PATROL_WING_RETRY_SECONDS"/> while it builds.
        /// </summary>
        private bool TryBuyPatrolWing()
        {
            if (_stationPressure.HasPressure || !_squadrons.NeedsPatrolWing ||
                BattleClock.CurrentElapsed < _patrolWingRetryAt)
            {
                return false;
            }

            if (!_wings.TrySelectPatrolWing(out KeyValuePair<SquadronType, FactionData> cheapest) ||
                !_rules.IsAffordable(cheapest.Value))
            {
                return false;
            }

            _patrolWingRetryAt = BattleClock.CurrentElapsed + PATROL_WING_RETRY_SECONDS;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "patrolWingPurchase",
                $"unit={cheapest.Key};price={cheapest.Value.Price}");
            UnitRequest request = _requestFactory.ConstructUnitRequest(cheapest.Value, cheapest.Key);
            RecordExtraPurchase(request);
            _purchaseProcessor.Purchase(request);
            return true;
        }

        /// <summary>
        /// G5.4 (D3, no money transfer): a rich AI builds platforms behind a besieged allied station, a repair platform
        /// first, then the best armed platform it can pay for. One platform at a time below the unit cap; not under own
        /// station pressure.
        /// </summary>
        private bool TryBuyAllySiegePlatform()
        {
            // The own besieged station takes siege platforms too, from any money that pays one (user battle
            // 2026-12-06 12:57: the Rebel station fell with no platform; 7k of 600k went to defense).
            if (PriorityConstructionPending || _purchaseProcessor.HasPlatformInProgress && !_capacityBlocked)
            {
                return false;
            }

            if (!_structures.TrySelectAllySiegePlatform(_stationPressure.HasPressure,
                    out KeyValuePair<DefendPlatformType, FactionData> choice))
            {
                return false;
            }

            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "allySiegePlatform",
                FormattableString.Invariant($"unit={choice.Key};price={choice.Value.Price};money={_economyModel.Money:F1}"));
            UnitRequest request = _requestFactory.ConstructUnitRequest(choice.Value, choice.Key);
            RecordExtraPurchase(request);
            _purchaseProcessor.PurchaseAllySiegePlatform(request);
            return true;
        }

        /// <summary>
        /// A hero waits while the fleet plan saves for a ship: it is bought only when the money left still pays for that
        /// ship (battle 20261206_193905: Vader took the Victory II savings).
        /// </summary>
        private bool LeavesPlanSaving(float heroPrice) => _economyModel.Money - heroPrice >= _plan.SavedPickPrice;

        /// <summary>
        /// G8 (2026-11-30): every available hero wing is bought once the money pays for it and rebought after its loss,
        /// outside the wing cap and the strikecraft-specialist skip of counter picks (heroes were never bought). Not
        /// before the minimum fleet and not while the station is critical or a priority build waits.
        /// </summary>
        private bool TryBuyHeroWing(int shipCount)
        {
            if (_stationPressure.IsStationCritical || PriorityConstructionPending ||
                _decisionModel.NeedsMinimumFleet(shipCount))
            {
                return false;
            }

            if (!_wings.TrySelectHeroWing(out KeyValuePair<SquadronType, FactionData> option) ||
                !LeavesPlanSaving(option.Value.Price))
            {
                return false;
            }

            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "heroPurchase",
                FormattableString.Invariant($"unit={option.Key};price={option.Value.Price};money={_economyModel.Money:F1}"));
            UnitRequest request = _requestFactory.ConstructUnitRequest(option.Value, option.Key);
            RecordExtraPurchase(request);
            _purchaseProcessor.Purchase(request);
            return true;
        }

        /// <summary>
        /// D7 (user 2026-12-01): every available hero ship is bought once the money pays for it and rebought after its
        /// loss, outside the fleet plan, under the hero wing guards; it must fit the free capacity and be able to land.
        /// </summary>
        private bool TryBuyHeroShip(int shipCount)
        {
            if (_stationPressure.IsStationCritical || PriorityConstructionPending ||
                _decisionModel.NeedsMinimumFleet(shipCount))
            {
                return false;
            }

            if (!_ships.TrySelectHeroShip(out KeyValuePair<ShipType, FactionData> option) ||
                !LeavesPlanSaving(option.Value.Price))
            {
                return false;
            }

            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "heroShipPurchase",
                FormattableString.Invariant($"unit={option.Key};price={option.Value.Price};money={_economyModel.Money:F1}"));
            UnitRequest request = _requestFactory.ConstructUnitRequest(option.Value, option.Key);
            RecordExtraPurchase(request);
            _purchaseProcessor.Purchase(request);
            return true;
        }

        /// <summary>
        /// While capture wings are missing, one interceptor wing builds beside them on its own pipeline when the money
        /// left after the mandatory bill (<paramref name="mandatoryCosts"/>) pays for it. Nothing is added while a
        /// satellite or mine on a captured site waits.
        /// </summary>
        private void TryBuyParallelInterceptor(int shipCount, float mandatoryCosts)
        {
            if (PriorityConstructionPending || _stationPressure.IsStationCritical || !_wings.HasSquadronRoom(shipCount) ||
                !_wings.TrySelectCheapestWing(ShipClass.Interceptor, out KeyValuePair<SquadronType, FactionData> interceptor) ||
                _purchaseProcessor.GetQueueRemainingTime(interceptor.Key.ToString()) > 0f ||
                _economyModel.Money - mandatoryCosts < interceptor.Value.Price)
            {
                return;
            }

            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "parallelInterceptor",
                FormattableString.Invariant(
                    $"unit={interceptor.Key};cost={interceptor.Value.Price};money={_economyModel.Money:F1};mandatory={mandatoryCosts:F1}"));
            UnitRequest request = _requestFactory.ConstructUnitRequest(interceptor.Value, interceptor.Key);
            RecordExtraPurchase(request);
            _purchaseProcessor.Purchase(request);
        }

        // N5: at the unit cap money buys no ship, so the platform interval no longer holds it back
        // (2026-11-26: an ally at 120/120 banked 67k → 256k in 530 s while placing three platforms).
        /// <summary>N5: at the unit cap, why money is not going into platforms; one row per change.</summary>
        private void RecordCapSpend(bool hasDefenseSelection, bool canBuildDefense)
        {
            string key = FormattableString.Invariant(
                $"platformSelected={hasDefenseSelection};canBuild={canBuildDefense};inProgress={_purchaseProcessor.HasPlatformInProgress}");
            if (key == _lastCapSpend)
            {
                return;
            }

            _lastCapSpend = key;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "capSpend",
                FormattableString.Invariant($"{key};money={_economyModel.Money:F0}"));
        }

        private string _lastCapSpend;
    }
}
