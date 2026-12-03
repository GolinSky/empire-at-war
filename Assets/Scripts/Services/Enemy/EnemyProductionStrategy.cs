using System;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Models.Players;
using System.Collections.Generic;
using EmpireAtWar.Controllers.Factions;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.Entities.BaseEntity.EntityFacades;
using EmpireAtWar.Services.Stations;
using EmpireAtWar.Entities.DefendPlatform;
using EmpireAtWar.Entities.EnemyFaction.Models;
using EmpireAtWar.Entities.EnemyFaction.Models.Combat;
using EmpireAtWar.Entities.EnemyFaction.Models.FleetPlan;
using EmpireAtWar.Entities.EnemyFaction.Models.Intel;
using EmpireAtWar.Entities.Units;
using EmpireAtWar.Entities.MiningFacility;
using EmpireAtWar.Entities.SpaceStation;
using EmpireAtWar.Entities.Squadrons;
using EmpireAtWar.Models.Economy;
using EmpireAtWar.Models.Factions;
using EmpireAtWar.Services.Economy;
using EmpireAtWar.Services.Saves;
using EmpireAtWar.Models.Reinforcement;
using Unity.Profiling;
using UnityEngine;

namespace EmpireAtWar.Services.Enemy
{
    public sealed class EnemyProductionStrategy
    {
        private static readonly ProfilerMarker _evaluateMarker = new ProfilerMarker("EnemyAI.Production.Evaluate");

        private const float MINIMUM_PRODUCTION_INTERVAL = 1f;

        /// <summary>Wings per ship while the fleet plan has no open job (its wing target replaces this).</summary>
        private const int SHIPS_PER_SQUADRON = 2;
        private const int MINIMUM_CAPTURE_WINGS = 3;
        private const float COMBAT_RESEARCH_INTERVAL = 30f;
        /// <summary>Combat research in production at once; the other pipelines stay free for ships and platforms.</summary>
        public const int MAX_ACTIVE_COMBAT_RESEARCH = 2;
        private const float STATION_PLACEMENT_RETRY_SECONDS = 10f;
        private const int MAX_LEVEL1_CORVETTES = 2;
        /// <summary>Wings capture the opening; the first corvette may be bought from this battle time.</summary>
        public const float OPENING_NO_CORVETTE_SECONDS = 30f;
        private const float NON_COMPETING_RESEARCH_SHARE = 0.25f;
        /// <summary>An own ship lost this recently means the fleet is fighting: a replacement is kept paid (P6).</summary>
        public const float RECENT_SHIP_LOSS_SECONDS = 60f;
        private const float PATROL_WING_RETRY_SECONDS = 60f;
        private const int SAVING_MIN_SHIPS = 10;
        private const float SAVING_MIN_ADVANTAGE = 1f;
        /// <summary>
        /// A small or losing fleet without station pressure may save this long for a fleet plan unit, so its income
        /// reaches cruisers and capitals instead of the cheapest ship it can pay for now.
        /// </summary>
        private const float PLAN_SHORT_SAVE_SECONDS = 30f;
        /// <summary>
        /// Money of at least this share of one wave bill, with nothing of the current wave queueable, buys from the
        /// next wave. Half a wave: the 2026-12-01 20:00 AIs held 26–60k against a bill of about 70k.
        /// </summary>
        private const float PLAN_AHEAD_BILL_SHARE = 0.5f;
        private const float SURPLUS_SHIP_FACTOR = 2f;
        /// <summary>Ships more than this many levels below the station level are no longer bought.</summary>
        private const int SHIP_TIER_SPAN = 1;
        private const float MINER_REBUY_INTERVAL = 10f;

        private readonly IEnemyPurchaseProcessor _purchaseProcessor;
        private readonly IUnitRequestFactory _requestFactory;
        private readonly IEconomyModelObserver _economyModel;
        private readonly IEnemyAiStateProvider _stateProvider;
        private readonly IEnemyStructurePlacementService _enemyStructurePlacementService;
        private readonly IProductionAccess _productionAccess;

        private readonly EnemyFactionModel _factionModel;
        private readonly IFactionResearchModelObserver _research;
        private readonly PlayerSlot _owner;
        private readonly EnemyProductionDecisionModel _decisionModel;
        private readonly EnemyUnitLimitModel _unitLimitModel;
        private readonly ReinforcementData _reinforcementData;
        private readonly ForceCompositionBuilder _forceBuilder;
        private readonly UnitCombatProfileCatalog _profileCatalog;
        private readonly EnemyCounterProductionModel _counterModel;
        private readonly HostileIntelModel _intel;
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly EnemyAiScheduler _scheduler;
        private readonly IEnemySquadronCommander _squadrons;
        private readonly SecondStationLevelModel _secondStation;
        private readonly EnemyFleetPlanModel _fleetPlan;
        private readonly FleetPlanSaving _planSaving = new FleetPlanSaving();
        private readonly IIncomeRate _incomeRate;
        private readonly FleetUnitStatus _unitStatus;
        private readonly float[] _jobWeights = new float[EnemyFleetPlanModel.JobCount];
        private readonly List<double> _candidateScores = new List<double>();
        private readonly System.Text.StringBuilder _fleetPlanText = new System.Text.StringBuilder();

        private EnemyAiScheduler.WorkHandle _workHandle;

        private readonly ForceComposition _ownForce = new ForceComposition();
        private readonly ForceComposition _hostileForce = new ForceComposition();
        private readonly Dictionary<UnitTypeId, int> _liveUnitCounts = new Dictionary<UnitTypeId, int>();
        private readonly List<ProductionCandidate> _candidates = new List<ProductionCandidate>();
        private readonly List<(KeyValuePair<ShipType, FactionData> Option, float Arrival, float PerCredit, float PerSlot)>
            _criticalShips = new List<(KeyValuePair<ShipType, FactionData>, float, float, float)>();
        private readonly List<UnitTypeId> _candidateIds = new List<UnitTypeId>();
        private readonly List<FactionData> _candidateData = new List<FactionData>();
        private readonly Dictionary<DefendPlatformType, int> _platformCounts = new Dictionary<DefendPlatformType, int>();

        private int _observedReleaseVersion;
        private float _nextCombatResearchTime;
        // Each platform tier has its own purchase interval, also the rebuy delay after a loss (W50).
        private float _nextSmallPlatformTime;
        private float _nextBigPlatformTime;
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
                                            CountReservedMiningFacilities() < GetMiningFacilityTarget();

        /// <summary>Population the AI may pay for: the fleet cap plus the held reserve.</summary>
        private int PurchaseCapacityLimit =>
            EnemyUnitLimitModel.GetPurchaseCapacityLimit(_reinforcementData.MaxUnitCapacity);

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
            _fleetPlan = fleetPlan;
            _incomeRate = incomeRate;
            _unitStatus = new FleetUnitStatus(this);
            _secondStation = secondStation;
            _squadrons = squadrons;
            _scheduler = scheduler;
            _owner = owner;
            _stationPressure = stationPressure;
            _forceBuilder = forceBuilder;
            _profileCatalog = profileCatalog;
            _counterModel = counterModel;
            _intel = intelRegistry.Get(owner.Team);
            _factionModel = factionModel;
            _research = research;
            _purchaseProcessor = purchaseProcessor;
            _requestFactory = requestFactory;
            _economyModel = economyModel;
            _stateProvider = stateProvider;
            _decisionModel = decisionModel;
            _unitLimitModel = unitLimitModel;
            _reinforcementData = reinforcementData;
            _enemyStructurePlacementService = enemyStructurePlacementService;
            _productionAccess = productionAccess;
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
            if (_workHandle == null) return;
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
            _fleetPlan.Evaluate(_economyModel.Money, _incomeRate.IncomePerSecond, _unitStatus);
            if (TryBuyPatrolWing()) return;
            int shipCount = CountReservedShips();
            if (TryBuyHeroWing(shipCount)) return;
            if (TryBuyHeroShip(shipCount)) return;
            if (TryBuyAllySiegePlatform()) return;
            int miningFacilityCount = CountReservedMiningFacilities();
            int defensePlatformCount = CountReservedDefensePlatforms();
            bool canPlaceStructure = _enemyStructurePlacementService.TryGetPosition(out _);
            bool hasMiningSelection = TrySelectMiningFacility(
                out KeyValuePair<MiningFacilityType, FactionData> mining);
            // Lost miners come back one per MINER_REBUY_INTERVAL, and none while the base is threatened or after its loss.
            bool isMinerRebuy = miningFacilityCount < _peakMiningCount;
            bool minerAllowed = _enemyStructurePlacementService.CanPlaceMiner &&
                                (!isMinerRebuy || BattleClock.CurrentElapsed >= _nextMinerRebuyTime);
            _peakMiningCount = Math.Max(_peakMiningCount, miningFacilityCount);
            bool hasMiningOption = canPlaceStructure && hasMiningSelection && minerAllowed;
            bool canBuildMining = hasMiningOption && IsAffordable(mining.Value);
            TrackPlatformLosses();
            // A small fleet takes the cheapest platform: a big one would cost it the ships of its opening.
            bool hasDefenseSelection = TrySelectDefense(shipCount < SAVING_MIN_SHIPS,
                out KeyValuePair<DefendPlatformType, FactionData> defense);

            KeyValuePair<SquadronType, FactionData> squadron = default;
            KeyValuePair<ShipType, FactionData> ship = default;
            _stationPressure.DefenderArrivalSeconds = _stationPressure.HasPressure
                ? GetQuickestDefenderArrival() : float.PositiveInfinity;
            bool critical = _stationPressure.IsStationCritical;
            bool canOrderShips = CanOrderAnyShip();
            // P1 (user 2026-11-23): a station about to fall buys the best defender it can pay for now and that arrives
            // in time; with none payable the counter path below buys what it can.
            bool hasDefenseShip = critical && canOrderShips && TrySelectShip(shipCount, out ship, requireAffordable: true);
            bool hasSquadronRoom = HasSquadronRoom(shipCount);
            bool needsCaptureWings = !critical && CountReservedSquadrons() + CountHangarSquadrons() <
                GetCaptureWingTarget();
            // A small or losing fleet buys what fights now; only a strong fleet may save for a unit it cannot pay.
            bool buyNow = _stationPressure.HasPressure || !CanSaveForUnit(shipCount);
            // Normal buying fills the fleet plan's jobs; a critical station, missing capture wings, a dying fleet and the
            // level-1 opening keep their own paths. With open jobs and nothing payable the plan waits (no round-robin).
            bool usePlan = UsesFleetPlan(critical, needsCaptureWings);
            UnitTypeId pickId = default;
            FactionData pickData = null;
            bool pickedByPlan = usePlan && TrySelectPlanUnit(shipCount, hasSquadronRoom, buyNow,
                out pickId, out pickData);
            bool hasPick = pickedByPlan || !usePlan && !hasDefenseShip && !needsCaptureWings && TrySelectCounterUnit(
                !hasSquadronRoom || !critical && canOrderShips && _decisionModel.NeedsMinimumFleet(shipCount),
                hasSquadronRoom, buyNow, out pickId, out pickData);
            bool hasSquadronFallback = !hasPick && !usePlan && (needsCaptureWings || !critical && !canOrderShips) &&
                                       TrySelectSquadron(shipCount, out squadron, needsCaptureWings) &&
                                       IsAffordable(squadron.Value);
            // Under station pressure money buys what can fight now; saving for a capital loses the station.
            bool hasShip = hasDefenseShip ||
                           !critical && !usePlan && !hasPick && !hasSquadronFallback && canOrderShips &&
                           TrySelectShip(shipCount, out ship, requireAffordable: buyNow);
            // F4: with nothing that arrives in time, the quickest paid ship still defends the falling station.
            if (critical && !hasPick && !hasShip && !hasSquadronFallback && canOrderShips &&
                TrySelectShip(shipCount, out ship, requireAffordable: true, allowLateDefender: true))
                hasShip = true;
            bool hasShipOption = hasPick || hasShip || hasSquadronFallback;
            FactionData shipChoice = hasPick ? pickData : hasShip ? ship.Value : squadron.Value;
            // W46: a choice that does not fit the free capacity keeps being saved for, but money for both it and an
            // affordable ship that fits buys the fitting ship now.
            KeyValuePair<ShipType, FactionData> fitting = default;
            // The fleet plan already prefers a fitting unit of a short job; at the cap its choice waits for the cap rules.
            bool buysFittingShip = !critical && !pickedByPlan && hasShipOption && canOrderShips &&
                !FitsRemainingCapacity(shipChoice) &&
                TrySelectShip(shipCount, out fitting, requireAffordable: true) &&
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
            DefenseReserve = GetShipReserve(hasShipOption, shipChoice);
            bool canBuildShip = hasShipOption && IsAffordable(shipChoice) && FitsRemainingCapacity(shipChoice);
            // A fleet at the unit limit cannot spend on ships, so held zones take further platforms.
            bool shipBlockedByCapacity = hasShipOption && IsAffordable(shipChoice) && !canBuildShip;
            // No platforms while a team station is under pressure and a ship can be bought.
            bool platformsBlockedByPressure = canBuildShip && _stateProvider.HasTeamStationPressure;
            // P5: ships that fit the free capacity come first while the fleet is below its minimum or the money cannot
            // pay both the ship and the platform: then only the first platform of the station ring or of a held zone
            // is placed. Otherwise platforms grow with the faction level (2026-11-29 F2, D1: ships first if poor).
            bool shipsCompeteForMoney = hasShipOption ? !shipBlockedByCapacity : canOrderShips && HasFittingShipType();
            bool fundsShipAndPlatform = hasShipOption && hasDefenseSelection &&
                                        _economyModel.Money >= shipChoice.Price + defense.Value.Price;
            bool firstPlatformsOnly = shipsCompeteForMoney &&
                                      (_decisionModel.NeedsMinimumFleet(shipCount) || !fundsShipAndPlatform);
            // One platform queued or under construction at a time; its tier interval already filtered the selection (W50).
            // A repair platform is never a first platform: it only joins armed ones (its position was checked at selection).
            bool isRepairPlatform = hasDefenseSelection && EnemyRepairPlatformRule.IsRepairPlatform(defense.Key);
            // L5 (2026-11-30 battle: 118k banked at the cap): a must-spend AI builds platforms in parallel.
            bool canBuildDefense = (!_purchaseProcessor.HasPlatformInProgress || _factionModel.MustSpend) &&
                !platformsBlockedByPressure && hasDefenseSelection && IsAffordable(defense.Value) &&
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
            if (shipBlockedByCapacity) RecordCapSpend(hasDefenseSelection, canBuildDefense);
            _capacityBlocked = shipBlockedByCapacity;
            _factionModel.IsAtUnitCap = shipBlockedByCapacity;
            bool choiceFits = hasShipOption && FitsRemainingCapacity(shipChoice);
            // A big ship that does not fit yet may still be saved for: it is built for the fleet after the next losses.
            bool savingForShip = !critical && hasShipOption && !canBuildShip;
            if (savingForShip)
                TrackSaving(combatChoice.ToString());
            float savingForSeconds = GetSavingForSeconds();
            if (hasShipOption && !canBuildShip)
            {
                string waitReason = !IsAffordable(shipChoice) ? "saving" : "capacity";
                // Capacity rows name the best ship that fits and can be paid now ("none" when nothing fits).
                string bestFit = !choiceFits && canOrderShips &&
                    TrySelectShip(shipCount, out KeyValuePair<ShipType, FactionData> bestFitShip, requireAffordable: true)
                    ? bestFitShip.Key.ToString() : "none";
                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "production-wait",
                    FormattableString.Invariant($"unit={combatChoice};capacity={_unitLimitModel.CurrentUnitCapacity}/{PurchaseCapacityLimit};live={_unitLimitModel.DeployedUnitCapacity}/{_reinforcementData.MaxUnitCapacity};required={shipChoice.UnitCapacity};cost={shipChoice.Price};money={_economyModel.Money:F1};critical={_stationPressure.IsStationCritical};criticalCause={_stationPressure.CriticalCause};etaSeconds={GetArrivalSeconds(combatChoice, shipChoice):F1};timeToLoss={_stationPressure.EstimatedTimeToLossSeconds:F1};saving={_savingUnit};savingFor={savingForSeconds:F1};fits={choiceFits};bestFit={bestFit};reason={waitReason}"));
            }
            FactionData levelData = CanUpgradeStation ? _factionModel.GetCurrentLevelFactionData() : null;
            if (levelData != null &&
                !_purchaseProcessor.CanQueue(_factionModel.CurrentLevel.ToString(), levelData.MaxCount))
            {
                levelData = null;
            }
            bool hasLevelUpOption = levelData != null;
            bool canLevelUp = levelData != null && levelData.Price <= _economyModel.Money;
            bool canResearchIncome = TrySelectResearch(true, out ResearchType incomeResearch,
                                         out ResearchTierData incomeTier) &&
                                     IsAffordable(incomeTier.FactionData);
            bool canResearchPriorityIncome = canResearchIncome &&
                incomeResearch is ResearchType.IncreasedProduction or ResearchType.IncreasedStationIncome;
            bool canResearchCombat = TrySelectResearch(false, out ResearchType combatResearch,
                                         out ResearchTierData combatTier) &&
                                     IsAffordable(combatTier.FactionData) &&
                                     BattleClock.CurrentElapsed >= _nextCombatResearchTime;
            // P6: at the unit cap the ship waits for a free slot, not for money: research is not held back.
            if (savingForShip && !shipBlockedByCapacity)
            {
                float nonCompetingCap = shipChoice.Price * NON_COMPETING_RESEARCH_SHARE;
                if (canResearchIncome && !canResearchPriorityIncome && incomeTier.FactionData.Price > nonCompetingCap)
                    canResearchIncome = false;
                if (canResearchCombat && combatTier.FactionData.Price > nonCompetingCap)
                    canResearchCombat = false;
            }
            int miningFacilityTarget = GetMiningFacilityTarget();

            float cheapestCapital = float.PositiveInfinity;
            if (_factionModel.CurrentLevel >= 4)
                foreach (var option in _factionModel.ShipFactionData)
                    if (_factionModel.IsAssaultCapital(option.Key, _profileCatalog.Get(UnitTypeId.Ship(option.Key)).ShipClass) &&
                        IsAvailable(option.Value))
                        cheapestCapital = Mathf.Min(cheapestCapital, option.Value.Price);
            _factionModel.HasAssaultSurplus = _economyModel.Money >=
                EnemyFactionModel.MINIMUM_ASSAULT_CAPITALS * cheapestCapital + (levelData?.Price ?? 0f) + (incomeTier?.FactionData.Price ?? 0f);

            bool secondStationLevelDue = IsSecondStationLevelDue(critical, out FactionData secondLevelData);
            // From level 2 the second station's price is held before ships, like a due station level, so buying what
            // fights now cannot starve it; after the main station falls the second station's upgrades are held the same way.
            float secondStationReserve = GetSecondStationReserve(critical);
            if (secondStationReserve <= 0f && secondStationLevelDue && IsSecondStationTheBase())
                secondStationReserve = secondLevelData.Price;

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
                return;
            // A second-station upgrade follows miners, priority income research and a due station level, and comes
            // before combat research, platforms and ships.
            if (secondStationLevelDue && IsAffordable(secondLevelData) &&
                category is not (EnemyProductionCategory.Mining or EnemyProductionCategory.Level) &&
                !(category == EnemyProductionCategory.Research && canResearchIncome) &&
                !(category == EnemyProductionCategory.None && _decisionModel.IsLevelDue(snapshot)) &&
                TryBuySecondStationLevel(secondLevelData, critical))
                return;
            // One build at a time while a satellite or mine waits, a level is due or an income tier is unaffordable,
            // except while the fleet is below its minimum: rebuilding the fleet is never throttled (P4).
            if (!_purchaseProcessor.IsUpgradingStation && _purchaseProcessor.HasActiveProduction &&
                !critical && !_decisionModel.NeedsMinimumFleet(shipCount) &&
                category is (EnemyProductionCategory.Ship or EnemyProductionCategory.Defense) &&
                (PriorityConstructionPending || _decisionModel.IsLevelDue(snapshot) ||
                 incomeTier != null && !canResearchIncome))
                return;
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
                TrySelectShip(shipCount, out var capital, requireAffordable: true, capitalOnly: true))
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
                                  TrySelectSquadron(shipCount, out squadron, needsCaptureWings) &&
                                  IsAffordable(squadron.Value));
            // Satellites and mines on captured sites are paid before any ship and any extra wing; only missing capture
            // wings keep being bought meanwhile.
            if (!critical && PriorityConstructionPending && category == EnemyProductionCategory.Ship &&
                !(buildSquadron && needsCaptureWings) && !(hasPick && !pickedByPlan && !pickId.IsShip))
                return;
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
                    CreateResearchRequest(incomeResearch, incomeTier),
                EnemyProductionCategory.Research =>
                    CreateResearchRequest(combatResearch, combatTier),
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
                if (needsCaptureWings) TryBuyParallelInterceptor(shipCount, mandatoryCosts);
                return;
            }

            DefenseReserve = request.FactionData.Price;

            Debug.Log(
                $"[EnemyAI:Production] BattleTime={BattleClock.CurrentElapsed:F1}, Player={_owner.Id}:{_owner.Faction}, State={_stateProvider.CurrentState}, " +
                $"FactionLevel={_factionModel.CurrentLevel}, Category={category}, Counter={hasPick && !pickedByPlan}, " +
                $"FleetPlan={pickedByPlan}, " +
                $"Unit={request.Id}, Mining={miningFacilityCount}/{miningFacilityTarget}, " +
                $"Defense={defensePlatformCount}/{snapshot.DefensePlatformTarget}, " +
                $"Cost={request.FactionData.Price}, " +
                $"Money={_economyModel.Money}");
            EnemyAiTelemetry.RecordPurchase(_owner.Id, _owner.Faction, _stateProvider.CurrentState, category,
                hasPick && !pickedByPlan, request.Id, request.FactionData.Price, _economyModel.Money,
                _stationPressure.IsStationCritical,
                category == EnemyProductionCategory.Ship ? GetArrivalSeconds(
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
                DelayPlatformTier(request.FactionData);
            }
            else
                _purchaseProcessor.Purchase(request);
            if (category == EnemyProductionCategory.Ship && (request is ShipUnitRequest || pickedByPlan))
                TryBuySurplusShip(moneyBefore, request.FactionData, pickedByPlan);
            if (category == EnemyProductionCategory.Mining && isMinerRebuy)
                _nextMinerRebuyTime = BattleClock.CurrentElapsed + MINER_REBUY_INTERVAL;
            if (category == EnemyProductionCategory.Research && !canResearchIncome)
                _nextCombatResearchTime = BattleClock.CurrentElapsed + COMBAT_RESEARCH_INTERVAL;
            if (needsCaptureWings) TryBuyParallelInterceptor(shipCount, mandatoryCosts);
        }

        /// <summary>
        /// From level 2, once its price is paid and no mandatory satellite or mine waits. Never while the station is
        /// critical (P7): that money buys defenders.
        /// </summary>
        private bool TryBuySecondStation(bool critical)
        {
            float now = BattleClock.CurrentElapsed;
            if (critical || now < _nextStationPlacementCheck || _factionModel.CurrentLevel < 2 ||
                _factionModel.AdditionalStationsBuilt != 0 || _productionAccess.ProductionHost != _owner.Id ||
                !_productionAccess.HasHostBase || PriorityConstructionPending)
                return false;
            FactionData data = _factionModel.SecondStationData;
            if (_economyModel.Money < data.Price ||
                !CanReserve<SecondStationUnitRequest>(SecondStationUnitRequest.REQUEST_ID, data)) return false;
            _nextStationPlacementCheck = now + STATION_PLACEMENT_RETRY_SECONDS;
            if (!_enemyStructurePlacementService.TryGetSecondStationPosition(out _)) return false;

            UnitRequest request = _requestFactory.ConstructSecondStationRequest(data);
            _purchaseProcessor.Purchase(request);
            EnemyAiTelemetry.RecordPurchase(_owner.Id, _owner.Faction, _stateProvider.CurrentState,
                EnemyProductionCategory.SecondStation, false, request.Id, data.Price, _economyModel.Money,
                critical, 0f, _stationPressure.EstimatedTimeToLossSeconds);
            return true;
        }

        /// <summary>
        /// Price of the second station while it is wanted (level 2+, none built, own base standing, nothing mandatory
        /// pending) but not yet affordable; 0 otherwise.
        /// </summary>
        private float GetSecondStationReserve(bool critical)
        {
            if (critical || _factionModel.CurrentLevel < 2 || _factionModel.AdditionalStationsBuilt != 0 ||
                _productionAccess.ProductionHost != _owner.Id || !_productionAccess.HasHostBase ||
                PriorityConstructionPending)
                return 0f;
            FactionData data = _factionModel.SecondStationData;
            return IsAffordable(data) ||
                   !CanReserve<SecondStationUnitRequest>(SecondStationUnitRequest.REQUEST_ID, data) ? 0f : data.Price;
        }

        /// <summary>
        /// The second station stands below the main station's level and no upgrade of it builds. While the main station
        /// stands, a critical station or a pending satellite or mine comes first.
        /// </summary>
        private bool IsSecondStationLevelDue(bool critical, out FactionData data)
        {
            data = null;
            if (!_secondStation.IsBuilt || _secondStation.CurrentLevel >= _factionModel.CurrentLevel ||
                _productionAccess.ProductionHost != _owner.Id || _purchaseProcessor.IsUpgradingSecondStation)
                return false;
            if ((critical || PriorityConstructionPending) && !IsSecondStationTheBase()) return false;
            data = _factionModel.GetSecondStationLevelFactionData(_secondStation.CurrentLevel);
            return data != null;
        }

        private bool TryBuySecondStationLevel(FactionData data, bool critical)
        {
            UnitRequest request = _requestFactory.ConstructSecondStationLevelRequest(data, _secondStation.CurrentLevel);
            if (!_purchaseProcessor.CanQueue(request.Id, data.MaxCount)) return false;
            _purchaseProcessor.Purchase(request);
            EnemyAiTelemetry.RecordPurchase(_owner.Id, _owner.Faction, _stateProvider.CurrentState,
                EnemyProductionCategory.SecondStationLevel, false, request.Id, data.Price, _economyModel.Money,
                critical, 0f, _stationPressure.EstimatedTimeToLossSeconds);
            return true;
        }

        /// <summary>The main station fell and the second station is the host's production base.</summary>
        private bool IsSecondStationTheBase() =>
            _secondStation.IsBuilt && _productionAccess.TryGetProductionBase(out IEntity productionBase) &&
            productionBase.Owner == _owner.Id && productionBase.TryGetFacade(out ISecondStationFacade _);

        private int GetMiningFacilityTarget()
        {
            int target = 0;
            foreach (FactionData mining in _factionModel.MiningFactions.Values)
                if (IsAvailable(mining)) target += mining.MaxCount;
            return target;
        }

        private bool FitsRemainingCapacity(FactionData data) =>
            data.UnitCapacity <= PurchaseCapacityLimit - _unitLimitModel.CurrentUnitCapacity;

        private void NoteShipLosses(int shipCount)
        {
            if (_lastShipCount >= 0 && shipCount < _lastShipCount) _lastShipLossAt = BattleClock.CurrentElapsed;
            _lastShipCount = shipCount;
        }

        /// <summary>
        /// Money optional satellites leave alone for the fleet (P6, user 2026-11-23). A choice that fits the free
        /// capacity keeps its whole price. A choice that does not fit (the unit cap) keeps money only while the fleet
        /// fights, and then only <see cref="GetReplacementPrice"/>: in a quiet phase the money arms pads instead.
        /// </summary>
        private float GetShipReserve(bool hasShipOption, FactionData shipChoice)
        {
            if (!hasShipOption) return 0f;
            bool fits = FitsRemainingCapacity(shipChoice);
            bool fighting = !fits && IsFleetFighting();
            return SelectShipReserve(shipChoice.Price, fits, fighting, fighting ? GetReplacementPrice(shipChoice) : 0f);
        }

        /// <summary>P6 rule: the whole price of a choice that fits; at the cap a replacement's price while fighting, else none.</summary>
        public static float SelectShipReserve(float choicePrice, bool choiceFits, bool fleetFighting,
            float replacementPrice) =>
            choiceFits ? choicePrice : fleetFighting ? Math.Min(choicePrice, replacementPrice) : 0f;

        /// <summary>A ship of <paramref name="unitCapacity"/> fits once the largest own ship type is lost.</summary>
        public static bool FitsAfterOneLoss(int unitCapacity, int freeCapacity, int largestOwnCapacity) =>
            unitCapacity <= freeCapacity + largestOwnCapacity;

        /// <summary>
        /// Own or team station under pressure, the main force in a combat or retreat state, or an own ship lost within
        /// <see cref="RECENT_SHIP_LOSS_SECONDS"/>.
        /// </summary>
        private bool IsFleetFighting() =>
            _stationPressure.HasPressure || _stateProvider.HasTeamStationPressure ||
            _stateProvider.CurrentState is (EnemyStrategicState.EngageLocal or EnemyStrategicState.DefendBase or
                EnemyStrategicState.HuntFleet or EnemyStrategicState.AssaultBase or
                EnemyStrategicState.RaidStructures or EnemyStrategicState.RetreatValue) ||
            BattleClock.CurrentElapsed - _lastShipLossAt < RECENT_SHIP_LOSS_SECONDS;

        /// <summary>
        /// Price of the ship that one loss would make room for (P6 option D): the choice itself when losing the
        /// largest own ship type frees enough capacity, otherwise the dearest orderable ship that would fit then.
        /// </summary>
        private float GetReplacementPrice(FactionData shipChoice)
        {
            int largestOwn = GetLargestOwnCapacity();
            int free = PurchaseCapacityLimit - _unitLimitModel.CurrentUnitCapacity;
            if (FitsAfterOneLoss(shipChoice.UnitCapacity, free, largestOwn)) return shipChoice.Price;
            int dearest = 0;
            foreach (KeyValuePair<ShipType, FactionData> option in _factionModel.ShipFactionData)
            {
                UnitTypeId unitType = UnitTypeId.Ship(option.Key);
                if (FitsAfterOneLoss(option.Value.UnitCapacity, free, largestOwn) && IsAvailable(option.Value) &&
                    IsShipClassAllowed(unitType) && IsShipTierAllowed(option.Value, unitType) &&
                    CanReserve<ShipUnitRequest>(option.Key.ToString(), option.Value, true))
                    dearest = Math.Max(dearest, option.Value.Price);
            }
            return dearest;
        }

        private int CountReservedShips()
        {
            int count = 0;
            foreach (KeyValuePair<ShipType, FactionData> option
                     in _factionModel.ShipFactionData)
            {
                count += _unitLimitModel.GetReservedCount<ShipUnitRequest>(
                    option.Key.ToString());
            }

            return count;
        }

        private int CountReservedMiningFacilities()
        {
            int count = 0;
            foreach (KeyValuePair<MiningFacilityType, FactionData> option
                     in _factionModel.MiningFactions)
            {
                count += _unitLimitModel.GetReservedCount<MiningFacilityUnitRequest>(
                    option.Key.ToString());
            }

            return count;
        }

        private int CountReservedDefensePlatforms()
        {
            int count = 0;
            foreach (KeyValuePair<DefendPlatformType, FactionData> option
                     in _factionModel.DefendPlatforms)
            {
                count += _unitLimitModel.GetReservedCount<DefendPlatformUnitRequest>(
                    option.Key.ToString());
            }

            return count;
        }

        private bool TrySelectMiningFacility(
            out KeyValuePair<MiningFacilityType, FactionData> selected)
        {
            selected = default;
            bool found = false;
            foreach (KeyValuePair<MiningFacilityType, FactionData> option
                     in _factionModel.MiningFactions)
            {
                if (option.Value.AvailableLevel > _factionModel.CurrentLevel ||
                    !CanReserve<MiningFacilityUnitRequest>(
                        option.Key.ToString(),
                        option.Value))
                {
                    continue;
                }

                if (!found || option.Value.Price < selected.Value.Price)
                {
                    selected = option;
                    found = true;
                }
            }

            return found;
        }

        /// <summary>
        /// Rates every buildable ship and squadron against all hostile units; units already bought but not yet
        /// in play count toward the own force so the same counter is not bought twice.
        /// </summary>
        private bool TrySelectCounterUnit(
            bool shipsOnly,
            bool hasSquadronRoom,
            bool requireAffordable,
            out UnitTypeId selectedId,
            out FactionData selectedData)
        {
            selectedId = default;
            selectedData = null;
            PlayerId self = _owner.Id;
            // Counters answer what the team has seen of the enemy, not the whole hidden map; an armada that threatens a
            // team asset and outmatches the fleet is answered alone, so new ships are bought to beat it.
            if (!_stateProvider.TryCopyOutmatchingArmada(_hostileForce))
                _forceBuilder.BuildKnown(_hostileForce, _intel, Time.time, sighting => true);
            // A fleet that dies fast with no station pressure buys like a critical station: what arrives in time.
            bool fleetEmergency = _stateProvider.TryGetFleetEmergency(out float fleetTimeToLoss, out _);
            bool emergency = _stationPressure.IsStationCritical || fleetEmergency;
            float timeToLoss = fleetEmergency
                ? Math.Min(_stationPressure.EstimatedTimeToLossSeconds, fleetTimeToLoss)
                : _stationPressure.EstimatedTimeToLossSeconds;
            if (_hostileForce.IsEmpty && !emergency)
                return false;
            _forceBuilder.Build(_ownForce, entity => entity.Owner == self, _liveUnitCounts);
            _candidates.Clear();
            _candidateIds.Clear();
            _candidateData.Clear();
            foreach (KeyValuePair<ShipType, FactionData> option in _factionModel.ShipFactionData)
            {
                UnitTypeId unitId = UnitTypeId.Ship(option.Key);
                // D7: hero ships have their own rule (TryBuyHeroShip), never a counter pick.
                AddCounterOption<ShipUnitRequest>(unitId, option.Key.ToString(), option.Value,
                    !option.Value.IsHero && IsAvailable(option.Value) && IsShipClassAllowed(unitId) &&
                    IsShipTierAllowed(option.Value, unitId), hasSquadronRoom, requireAffordable);
            }

            // Bombers fight beside ships: with no own ship to go with they only wait at a hold and die there.
            // A critical station is the exception: its defence wings fly to the station, not to a hold.
            bool hasOwnShips = HasLiveShips() || _stationPressure.IsStationCritical;
            foreach (KeyValuePair<SquadronType, FactionData> option in _factionModel.SquadronFactionData)
            {
                UnitTypeId squadronId = UnitTypeId.Squadron(option.Key);
                bool bomber = _profileCatalog.Get(squadronId).ShipClass == ShipClass.Bomber;
                AddCounterOption<SquadronUnitRequest>(squadronId, option.Key.ToString(),
                    option.Value, !shipsOnly && hasSquadronRoom && (hasOwnShips || !bomber), hasSquadronRoom,
                    requireAffordable);
            }

            // G4.3 (2026-11-30): slots are priced against the live fleet cap, not the free remainder: at 1 free slot a
            // 25-population flagship cost 25× a 1-slot unit and was never picked (Executor, Viscount, MC80, Xyston).
            if (!_counterModel.TrySelect(_ownForce, _hostileForce, _candidates, out int index,
                    _economyModel.Money,
                    _reinforcementData.MaxUnitCapacity,
                    emergency, timeToLoss))
            {
                return false;
            }

            selectedId = _candidateIds[index];
            selectedData = _candidateData[index];
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "counter-selection",
                $"unit={selectedId};candidates={_candidates.Count};score={_counterModel.SelectedScore:F6};" +
                $"strikecraftCovered={_counterModel.StrikecraftCovered};" +
                $"capacity={_unitLimitModel.CurrentUnitCapacity}/{PurchaseCapacityLimit};" +
                $"live={_unitLimitModel.DeployedUnitCapacity}/{_reinforcementData.MaxUnitCapacity};" +
                $"required={selectedData.UnitCapacity};cost={selectedData.Price};money={_economyModel.Money}");
            return true;
        }

        /// <summary>
        /// Counts pending units of this type into the own force; adds it as a candidate when
        /// <paramref name="isSelectable"/>. A carrier's hangar is valued only while squadrons have room, because
        /// hangar squadrons share the squadron cap.
        /// </summary>
        private void AddCounterOption<TRequest>(
            UnitTypeId unitTypeId,
            string requestId,
            FactionData data,
            bool isSelectable,
            bool hasSquadronRoom,
            bool requireAffordable)
        {
            _liveUnitCounts.TryGetValue(unitTypeId, out int liveCount);
            int reservedCount = _unitLimitModel.GetReservedCount<TRequest>(requestId);
            int pendingCount = reservedCount - liveCount;
            for (int i = 0; i < pendingCount; i++)
            {
                _ownForce.AddNew(_profileCatalog.Get(unitTypeId), true);
            }

            // Select the next reinforcement before checking free population. Otherwise every small
            // loss gets replaced by a cheap ship and a selected capital can never fit.
            if (!isSelectable || !IsAvailable(data) || !CanReserve<TRequest>(requestId, data, true))
            {
                return;
            }

            if (requireAffordable && !IsAffordable(data)) return;
            if (_stationPressure.IsStationCritical && (!IsAffordable(data) ||
                // A defender for a falling station must land now: it needs live fleet room, not reserve room.
                _unitLimitModel.DeployedUnitCapacity + data.UnitCapacity > _reinforcementData.MaxUnitCapacity)) return;

            _candidates.Add(new ProductionCandidate(_profileCatalog.Get(unitTypeId), data.Price,
                Math.Max(reservedCount, liveCount), hasSquadronRoom, data.UnitCapacity,
                GetArrivalSeconds(unitTypeId, data)));
            _candidateIds.Add(unitTypeId);
            _candidateData.Add(data);
        }

        private bool TrySelectShip(
            int shipCount,
            out KeyValuePair<ShipType, FactionData> selected,
            bool requireAffordable = false,
            bool capitalOnly = false,
            bool allowLateDefender = false)
        {
            selected = default;
            bool found = false;
            float bestPriority = float.MaxValue;
            _criticalShips.Clear();
            KeyValuePair<ShipType, FactionData> bestPerSlot = default;
            float bestSlotValue = 0f;
            int dearest = 0;
            KeyValuePair<ShipType, FactionData> lateDefender = default;
            float lateArrival = float.PositiveInfinity;
            foreach (KeyValuePair<ShipType, FactionData> option
                     in _factionModel.ShipFactionData)
            {
                // Affordability is checked after selection so the AI saves for higher-tier ships.
                UnitTypeId unitType = UnitTypeId.Ship(option.Key);
                // D7: hero ships have their own rule (TryBuyHeroShip), never a balance pick.
                if (option.Value.IsHero || !IsAvailable(option.Value) || !IsShipClassAllowed(unitType) ||
                    !IsShipTierAllowed(option.Value, unitType) ||
                    !CanReserve<ShipUnitRequest>(
                        option.Key.ToString(),
                        option.Value, true))
                {
                    continue;
                }

                if (requireAffordable && (!IsAffordable(option.Value) || !FitsRemainingCapacity(option.Value)))
                    continue;
                if (capitalOnly && !_factionModel.IsAssaultCapital(option.Key, _profileCatalog.Get(unitType).ShipClass))
                    continue;

                int reservedCount = _unitLimitModel.GetReservedCount<ShipUnitRequest>(
                    option.Key.ToString());
                float combatValuePerCredit = _profileCatalog.Get(unitType).GetCombatValue() /
                    Math.Max(1, option.Value.Price);
                bool fits = FitsRemainingCapacity(option.Value);
                // Saving for a ship that does not fit the free capacity stays allowed (dreadnoughts, battlecruisers
                // are built for the future), at a lower priority than ships that fit (W34, user 2026-11-22; W46).
                float priority = _decisionModel.CalculateShipPriority(
                    _stateProvider.CurrentState,
                    shipCount,
                    reservedCount,
                    option.Value.BuildTime,
                    option.Value.UnitCapacity,
                    combatValuePerCredit,
                    fits);
                if (_stationPressure.IsStationCritical)
                {
                    if (combatValuePerCredit <= 0f) continue;
                    float arrival = GetArrivalSeconds(unitType, option.Value);
                    if (float.IsPositiveInfinity(arrival)) continue;
                    if (!(arrival <= _stationPressure.EstimatedTimeToLossSeconds))
                    {
                        if (arrival < lateArrival)
                        {
                            lateDefender = option;
                            lateArrival = arrival;
                        }
                        continue;
                    }
                    _criticalShips.Add((option, arrival, combatValuePerCredit,
                        _profileCatalog.Get(unitType).GetCombatValue() / Math.Max(1, option.Value.UnitCapacity)));
                    continue;
                }
                float perSlot = _profileCatalog.Get(unitType).GetCombatValue() / Math.Max(1, option.Value.UnitCapacity);
                dearest = Math.Max(dearest, option.Value.Price);
                if (fits && perSlot > bestSlotValue)
                {
                    bestPerSlot = option;
                    bestSlotValue = perSlot;
                }
                if (!found || priority < bestPriority ||
                    priority == bestPriority && option.Value.Price < selected.Value.Price)
                {
                    selected = option;
                    bestPriority = priority;
                    found = true;
                }
            }

            if (_stationPressure.IsStationCritical)
            {
                if (TrySelectCriticalShip(out selected)) return true;
                // 2026-11-29 F4: nothing arrives before the estimated loss → the quickest paid defender still goes when
                // asked; a late ship beats a lost station with the money banked (23k unspent while a Rebel station fell).
                if (!allowLateDefender || !requireAffordable || float.IsPositiveInfinity(lateArrival)) return false;
                selected = lateDefender;
                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "criticalLateDefender",
                    FormattableString.Invariant(
                        $"unit={lateDefender.Key};etaSeconds={lateArrival:F1};timeToLoss={_stationPressure.EstimatedTimeToLossSeconds:F1}"));
                return true;
            }
            // At the unit cap with money for the dearest candidate, a freed slot goes to the best value per slot (W34 b).
            if (found && _capacityBlocked && bestSlotValue > 0f && _economyModel.Money >= dearest)
                selected = bestPerSlot;
            return found;
        }

        /// <summary>
        /// Among ships that arrive before the station falls: those inside the tier span when any arrives in time.
        /// With money for the dearest of them, the best combat value per capacity slot wins (the cap, not money,
        /// limits the fleet); otherwise arrival time per combat value per credit, as before (W35).
        /// </summary>
        private bool TrySelectCriticalShip(out KeyValuePair<ShipType, FactionData> selected)
        {
            selected = default;
            if (_criticalShips.Count == 0) return false;
            int floor = GetShipTierFloor();
            bool anyInSpan = false;
            foreach (var candidate in _criticalShips)
                anyInSpan |= candidate.Option.Value.AvailableLevel >= floor;
            int dearest = 0;
            foreach (var candidate in _criticalShips)
                if (!anyInSpan || candidate.Option.Value.AvailableLevel >= floor)
                    dearest = Math.Max(dearest, candidate.Option.Value.Price);
            bool bySlot = _economyModel.Money >= dearest;
            float best = float.MaxValue;
            bool found = false;
            foreach (var candidate in _criticalShips)
            {
                if (anyInSpan && candidate.Option.Value.AvailableLevel < floor) continue;
                float priority = bySlot ? -candidate.PerSlot : Math.Max(1f, candidate.Arrival) / candidate.PerCredit;
                if (found && (priority > best || priority == best &&
                        candidate.Option.Value.Price >= selected.Value.Price)) continue;
                selected = candidate.Option;
                best = priority;
                found = true;
            }
            _criticalShips.Clear();
            return found;
        }

        /// <summary>
        /// Arrival time of the quickest affordable ship that fits the free capacity (W36 critical rule). With none
        /// affordable, the quickest unlocked one that fits (I4): no money must not make the station look safer.
        /// </summary>
        private float GetQuickestDefenderArrival()
        {
            float quickest = float.PositiveInfinity;
            float quickestUnpaid = float.PositiveInfinity;
            foreach (KeyValuePair<ShipType, FactionData> option in _factionModel.ShipFactionData)
            {
                UnitTypeId unitType = UnitTypeId.Ship(option.Key);
                // A unique type (hero, dreadnought) already queued or alive cannot be bought as a defender.
                if (!IsAvailable(option.Value) || !FitsRemainingCapacity(option.Value) ||
                    !IsShipClassAllowed(unitType) || _profileCatalog.Get(unitType).GetCombatValue() <= 0f ||
                    !CanReserve<ShipUnitRequest>(option.Key.ToString(), option.Value, true)) continue;
                float arrival = GetArrivalSeconds(unitType, option.Value);
                quickestUnpaid = Math.Min(quickestUnpaid, arrival);
                if (IsAffordable(option.Value)) quickest = Math.Min(quickest, arrival);
            }
            return float.IsPositiveInfinity(quickest) ? quickestUnpaid : quickest;
        }

        /// <summary>A ship type that may be ordered now and fits the free capacity, whatever its price (P5).</summary>
        private bool HasFittingShipType()
        {
            foreach (KeyValuePair<ShipType, FactionData> option in _factionModel.ShipFactionData)
            {
                UnitTypeId unitType = UnitTypeId.Ship(option.Key);
                if (IsAvailable(option.Value) && IsShipClassAllowed(unitType) && FitsRemainingCapacity(option.Value) &&
                    CanReserve<ShipUnitRequest>(option.Key.ToString(), option.Value, true)) return true;
            }
            return false;
        }

        /// <summary>
        /// Queue wait + build time, plus travel to the station threat when one is known, else to the fight of a fleet
        /// emergency (the safe point of its hit-and-run cycle, or its ships).
        /// </summary>
        private float GetArrivalSeconds(UnitTypeId unitTypeId, FactionData data)
        {
            float travel = 0f;
            Vector3 fleetPoint = default;
            bool toFleet = !_stationPressure.HasThreatPosition &&
                _stateProvider.TryGetFleetEmergency(out _, out fleetPoint);
            if ((_stationPressure.HasThreatPosition || toFleet) &&
                _productionAccess.TryGetProductionBase(out var productionBase))
            {
                Vector3 threat = toFleet ? fleetPoint :
                    new Vector3(_stationPressure.ThreatX, _stationPressure.ThreatY, _stationPressure.ThreatZ);
                Vector3 offset = threat - productionBase.GetFacade<IEntityTransformFacade>().Transform.position;
                offset.y = 0f;
                travel = unitTypeId.IsShip
                    ? _profileCatalog.GetShipTravelTime(unitTypeId.ShipType, offset.magnitude)
                    : _profileCatalog.GetSquadronTravelTime(unitTypeId.SquadronType, offset.magnitude);
            }
            return _purchaseProcessor.GetQueueRemainingTime(unitTypeId.ToString()) + data.BuildTime + travel;
        }

        /// <summary>
        /// True while wings number fewer than the fleet plan's wave wants (bomber and fighter jobs; one per
        /// <see cref="SHIPS_PER_SQUADRON"/> ships without an open plan job), never fewer than the capture wings. Before the first ship is
        /// bought the wings are the whole fleet and stop at the opening cap (<see cref="EnemyWingPricing"/>: 6 cheap,
        /// 4 otherwise), so the opening money reaches mines and satellites.
        /// </summary>
        /// <remarks>Station and carrier hangar wings count toward the cap so hangars are no way around it.</remarks>
        private bool HasSquadronRoom(int shipCount)
        {
            int wings = CountReservedSquadrons() + CountHangarSquadrons();
            if (_stationPressure.IsStationCritical) return wings < MINIMUM_CAPTURE_WINGS;
            if (shipCount == 0) return wings < GetOpeningWingCap();
            int fleetWings = _fleetPlan.HasOpenJobs ? _fleetPlan.WingTarget : shipCount / SHIPS_PER_SQUADRON;
            return wings < Math.Max(GetCaptureWingTarget(), fleetWings);
        }

        private int GetOpeningWingCap() =>
            EnemyWingPricing.HasCheapFighterWing(_factionModel.SquadronFactionData, _profileCatalog)
                ? EnemyWingPricing.CHEAP_OPENING_WING_CAP : EnemyWingPricing.OPENING_WING_CAP;

        // Big maps have more expansion zones than early ships: one capture wing per eligible zone plus one.
        private int GetCaptureWingTarget() =>
            Math.Max(MINIMUM_CAPTURE_WINGS, _stateProvider.EligibleExpansionZoneCount + 1);

        /// <summary>
        /// Saving for a unit the AI cannot pay yet is allowed only for a fleet of at least
        /// <see cref="SAVING_MIN_SHIPS"/> ships that beats the known hostile force, outside recovery mode.
        /// </summary>
        private bool CanSaveForUnit(int shipCount)
        {
            if (shipCount < SAVING_MIN_SHIPS || _enemyStructurePlacementService.IsRecovering) return false;
            PlayerId self = _owner.Id;
            _forceBuilder.BuildKnown(_hostileForce, _intel, Time.time, sighting => true);
            _forceBuilder.Build(_ownForce, entity => entity.Owner == self, _liveUnitCounts);
            return CombatMatchup.Advantage(_ownForce, _hostileForce) >= SAVING_MIN_ADVANTAGE;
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
            if (_factionModel.CurrentLevel < 2 || _stationPressure.IsStationCritical) return;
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
                if (_economyModel.Money >= beforePurchase) return;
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
                if (!CanOrderAnyShip() || !TrySelectShip(CountReservedShips(),
                        out KeyValuePair<ShipType, FactionData> extra, requireAffordable: true)) return false;
                request = _requestFactory.ConstructUnitRequest(extra.Value, extra.Key);
                return true;
            }
            int shipCount = CountReservedShips();
            _fleetPlan.Evaluate(_economyModel.Money, _incomeRate.IncomePerSecond, _unitStatus);
            if (!TrySelectPlanUnit(shipCount, HasSquadronRoom(shipCount), true,
                    out UnitTypeId id, out FactionData data) || !FitsRemainingCapacity(data)) return false;
            request = id.IsShip
                ? _requestFactory.ConstructUnitRequest(data, id.ShipType)
                : _requestFactory.ConstructUnitRequest(data, id.SquadronType);
            return true;
        }

        private void TrackSaving(string unit)
        {
            if (_savingUnit == unit) return;
            _savingUnit = unit;
            _savingSince = BattleClock.CurrentElapsed;
        }

        private float GetSavingForSeconds() =>
            _savingSince >= 0f ? Mathf.Max(0f, BattleClock.CurrentElapsed - _savingSince) : 0f;

        private bool IsLevel1Corvette(FactionData data, UnitTypeId id) =>
            data.AvailableLevel <= 1 && _profileCatalog.Get(id).ShipClass == ShipClass.Corvette;

        private int CountReservedLevel1Corvettes()
        {
            int count = 0;
            foreach (KeyValuePair<ShipType, FactionData> option in _factionModel.ShipFactionData)
            {
                if (IsLevel1Corvette(option.Value, UnitTypeId.Ship(option.Key)))
                    count += _unitLimitModel.GetReservedCount<ShipUnitRequest>(option.Key.ToString());
            }
            return count;
        }

        /// <summary>
        /// Level-1 corvettes answer enemy wings in the opening: none in the first
        /// <see cref="OPENING_NO_CORVETTE_SECONDS"/>, at most <see cref="MAX_LEVEL1_CORVETTES"/>, and never once
        /// level 2 is reached, station emergency included. Other ships are bought only from the station's level and
        /// <see cref="SHIP_TIER_SPAN"/> below it, so a high-level station stops filling its queue with early frigates;
        /// a station about to fall takes any ship that arrives in time. An earlier ship stays on the list while it
        /// fights better per credit than every ship of the span (a faction whose best hulls unlock early).
        /// </summary>
        private bool IsShipTierAllowed(FactionData data, UnitTypeId id)
        {
            if (IsLevel1Corvette(data, id))
                return _factionModel.CurrentLevel == 1 && BattleClock.CurrentElapsed >= OPENING_NO_CORVETTE_SECONDS &&
                    CountReservedLevel1Corvettes() < MAX_LEVEL1_CORVETTES;
            if (_stationPressure.IsStationCritical) return true;
            int floor = GetShipTierFloor();
            return data.AvailableLevel >= floor || GetValuePerCredit(id, data) > GetBestSpanValuePerCredit(floor);
        }

        private float GetValuePerCredit(UnitTypeId id, FactionData data) =>
            _profileCatalog.Get(id).GetCombatValue() / Math.Max(1, data.Price);

        private float GetBestSpanValuePerCredit(int floor)
        {
            float best = 0f;
            foreach (KeyValuePair<ShipType, FactionData> option in _factionModel.ShipFactionData)
                if (option.Value.AvailableLevel >= floor && IsAvailable(option.Value))
                    best = Math.Max(best, GetValuePerCredit(UnitTypeId.Ship(option.Key), option.Value));
            return best;
        }

        /// <summary>The highest level floor within <see cref="SHIP_TIER_SPAN"/> that still leaves a ship type to buy.</summary>
        private int GetShipTierFloor()
        {
            int level = _factionModel.CurrentLevel;
            for (int floor = level - SHIP_TIER_SPAN; floor > 1; floor--)
                foreach (KeyValuePair<ShipType, FactionData> option in _factionModel.ShipFactionData)
                    if (option.Value.AvailableLevel >= floor && option.Value.AvailableLevel <= level)
                        return floor;
            return 1;
        }

        /// <summary>Live wings, usable carrier reserves and initial wings of ships still awaiting deployment.</summary>
        private int CountHangarSquadrons()
        {
            int count = _forceBuilder.CountHangarSquadrons(_owner.Id, _liveUnitCounts);
            foreach (KeyValuePair<ShipType, FactionData> option in _factionModel.ShipFactionData)
            {
                UnitTypeId unitType = UnitTypeId.Ship(option.Key);
                _liveUnitCounts.TryGetValue(unitType, out int liveCount);
                int reserved = _unitLimitModel.GetReservedCount<ShipUnitRequest>(option.Key.ToString());
                int pending = reserved - liveCount;
                if (pending > 0)
                {
                    count += pending * _profileCatalog.Get(unitType).Hangar.Count;
                }
            }

            return count;
        }

        private int CountReservedSquadrons()
        {
            int squadronCount = 0;
            foreach (KeyValuePair<SquadronType, FactionData> option
                     in _factionModel.SquadronFactionData)
            {
                squadronCount += _unitLimitModel.GetReservedCount<SquadronUnitRequest>(
                    option.Key.ToString());
            }

            return squadronCount;
        }

        /// <summary>True when any ship type is unlocked at the current level and within its limits.</summary>
        private bool CanOrderAnyShip()
        {
            foreach (KeyValuePair<ShipType, FactionData> option in _factionModel.ShipFactionData)
            {
                UnitTypeId unitType = UnitTypeId.Ship(option.Key);
                if (IsAvailable(option.Value) && IsShipClassAllowed(unitType) &&
                    IsShipTierAllowed(option.Value, unitType) &&
                    CanReserve<ShipUnitRequest>(option.Key.ToString(), option.Value, true))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Mining has no visible place to go: one fighter is bought to scout the fog for build space.
        /// The squadron commander flies a squadron to the scout target.
        /// </summary>
        private bool TryBuyScout(int shipCount, bool needsMining, bool canPlaceStructure)
        {
            if (!needsMining ||
                canPlaceStructure ||
                CountReservedSquadrons() > 0 ||
                !_enemyStructurePlacementService.TryGetScoutTarget(out _) ||
                !TrySelectSquadron(shipCount, out KeyValuePair<SquadronType, FactionData> scout, captureWing: true) ||
                !IsAffordable(scout.Value))
            {
                return false;
            }

            UnitRequest request = _requestFactory.ConstructUnitRequest(scout.Value, scout.Key);
            Debug.Log(
                $"[EnemyAI:Production] BattleTime={BattleClock.CurrentElapsed:F1}, Player={_owner.Id}:{_owner.Faction}, Category=Scout, Unit={request.Id}, " +
                $"Cost={request.FactionData.Price}, Money={_economyModel.Money}");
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
                BattleClock.CurrentElapsed < _patrolWingRetryAt) return false;
            KeyValuePair<SquadronType, FactionData> cheapest = default;
            bool found = false;
            foreach (KeyValuePair<SquadronType, FactionData> option in _factionModel.SquadronFactionData)
            {
                ShipClass wingClass = _profileCatalog.Get(UnitTypeId.Squadron(option.Key)).ShipClass;
                if (wingClass != ShipClass.Fighter && wingClass != ShipClass.Interceptor ||
                    !IsAvailable(option.Value) || !CanReserve<SquadronUnitRequest>(option.Key.ToString(), option.Value) ||
                    found && option.Value.Price >= cheapest.Value.Price) continue;
                cheapest = option;
                found = true;
            }
            if (!found || !IsAffordable(cheapest.Value)) return false;
            _patrolWingRetryAt = BattleClock.CurrentElapsed + PATROL_WING_RETRY_SECONDS;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "patrolWingPurchase",
                $"unit={cheapest.Key};price={cheapest.Value.Price}");
            UnitRequest request = _requestFactory.ConstructUnitRequest(cheapest.Value, cheapest.Key);
            RecordExtraPurchase(request);
            _purchaseProcessor.Purchase(request);
            return true;
        }

        /// <summary>G5.4: money of this many platform prices makes the AI rich enough to fortify an ally's station.</summary>
        private const float ALLY_SIEGE_RICH_FACTOR = 4f;

        /// <summary>
        /// G5.4 (D3, no money transfer): a rich AI builds platforms behind a besieged allied station, a repair platform
        /// first, then the best armed platform it can pay for. One platform at a time; not under own station pressure.
        /// </summary>
        private bool TryBuyAllySiegePlatform()
        {
            if (_stationPressure.HasPressure || PriorityConstructionPending || _purchaseProcessor.HasPlatformInProgress)
                return false;
            KeyValuePair<DefendPlatformType, FactionData> repair = default;
            KeyValuePair<DefendPlatformType, FactionData> armed = default;
            bool hasRepair = false;
            bool hasArmed = false;
            foreach (KeyValuePair<DefendPlatformType, FactionData> option in _factionModel.DefendPlatforms)
            {
                if (!IsAvailable(option.Value) || !IsAffordable(option.Value) ||
                    !(_factionModel.MustSpend || _economyModel.Money >= ALLY_SIEGE_RICH_FACTOR * option.Value.Price) ||
                    !CanReserve<DefendPlatformUnitRequest>(option.Key.ToString(), option.Value)) continue;
                if (EnemyRepairPlatformRule.IsRepairPlatform(option.Key))
                {
                    repair = option;
                    hasRepair = true;
                }
                else if (!hasArmed || option.Value.Price > armed.Value.Price)
                {
                    armed = option;
                    hasArmed = true;
                }
            }
            KeyValuePair<DefendPlatformType, FactionData> choice;
            if (hasRepair && _enemyStructurePlacementService.TryGetAllySiegePlatformPosition(true, out _)) choice = repair;
            else if (hasArmed && _enemyStructurePlacementService.TryGetAllySiegePlatformPosition(false, out _))
                choice = armed;
            else return false;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "allySiegePlatform",
                FormattableString.Invariant($"unit={choice.Key};price={choice.Value.Price};money={_economyModel.Money:F1}"));
            UnitRequest request = _requestFactory.ConstructUnitRequest(choice.Value, choice.Key);
            RecordExtraPurchase(request);
            _purchaseProcessor.PurchaseAllySiegePlatform(request);
            return true;
        }

        /// <summary>
        /// G8 (2026-11-30): every available hero wing is bought once the money pays for it and rebought after its loss,
        /// outside the wing cap and the strikecraft-specialist skip of counter picks (heroes were never bought). Not
        /// before the minimum fleet and not while the station is critical or a priority build waits.
        /// </summary>
        private bool TryBuyHeroWing(int shipCount)
        {
            if (_stationPressure.IsStationCritical || PriorityConstructionPending ||
                _decisionModel.NeedsMinimumFleet(shipCount)) return false;
            foreach (KeyValuePair<SquadronType, FactionData> option in _factionModel.SquadronFactionData)
            {
                if (_profileCatalog.Get(UnitTypeId.Squadron(option.Key)).ShipClass != ShipClass.HeroStrikecraft ||
                    !IsAvailable(option.Value) || !IsAffordable(option.Value) ||
                    !CanReserve<SquadronUnitRequest>(option.Key.ToString(), option.Value)) continue;
                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "heroPurchase",
                    FormattableString.Invariant($"unit={option.Key};price={option.Value.Price};money={_economyModel.Money:F1}"));
                UnitRequest request = _requestFactory.ConstructUnitRequest(option.Value, option.Key);
                RecordExtraPurchase(request);
                _purchaseProcessor.Purchase(request);
                return true;
            }
            return false;
        }

        /// <summary>
        /// D7 (user 2026-12-01): every available hero ship is bought once the money pays for it and rebought after its
        /// loss, outside the fleet plan, under the hero wing guards; it must fit the free capacity and be able to land.
        /// </summary>
        private bool TryBuyHeroShip(int shipCount)
        {
            if (_stationPressure.IsStationCritical || PriorityConstructionPending ||
                _decisionModel.NeedsMinimumFleet(shipCount)) return false;
            foreach (KeyValuePair<ShipType, FactionData> option in _factionModel.ShipFactionData)
            {
                if (!option.Value.IsHero || !IsAvailable(option.Value) || !IsAffordable(option.Value) ||
                    !FitsRemainingCapacity(option.Value) || !IsShipClassAllowed(UnitTypeId.Ship(option.Key)) ||
                    !CanReserve<ShipUnitRequest>(option.Key.ToString(), option.Value)) continue;
                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "heroShipPurchase",
                    FormattableString.Invariant($"unit={option.Key};price={option.Value.Price};money={_economyModel.Money:F1}"));
                UnitRequest request = _requestFactory.ConstructUnitRequest(option.Value, option.Key);
                RecordExtraPurchase(request);
                _purchaseProcessor.Purchase(request);
                return true;
            }
            return false;
        }

        /// <summary>
        /// The fleet plan buys from level 2 while a job of its template can be ordered. A critical station, missing
        /// capture wings and a fleet that dies fast keep their own paths (what arrives in time); level 1 keeps the
        /// opening rules (capture wings, at most <see cref="MAX_LEVEL1_CORVETTES"/> corvettes).
        /// </summary>
        private bool UsesFleetPlan(bool critical, bool needsCaptureWings) =>
            _factionModel.CurrentLevel >= 2 && !critical && !needsCaptureWings && _fleetPlan.HasOpenJobs &&
            !_stateProvider.TryGetFleetEmergency(out _, out _);

        /// <summary>
        /// The fleet plan's next unit. Under station pressure only the money counts; a fleet that must buy now
        /// (<paramref name="buyNow"/>) may save <see cref="PLAN_SHORT_SAVE_SECONDS"/> of income; a strong one up to the
        /// wave budget. Wings join from the minimum fleet on, while wings have room. A pick the money does not pay yet is
        /// kept as the pick (<see cref="FleetPlanSaving"/>) until it is bought, cannot be ordered, no longer fits, or
        /// the station comes under pressure.
        /// </summary>
        private bool TrySelectPlanUnit(int shipCount, bool hasSquadronRoom, bool buyNow,
            out UnitTypeId selectedId, out FactionData selectedData)
        {
            selectedId = default;
            selectedData = null;
            UpdateJobWeights();
            // The plan's own wing gaps open wing buys for the plan only: free hangar fighters over their target must not
            // close the bomber job (2026-12-01 20:00: FighterCover 10/4 held BomberStrike at 5/10). The other wing paths
            // keep the total wing limit (2026-12-01 22:00: 75 wings in 5 minutes when they shared this rule).
            bool planWingGap = _fleetPlan.GetDeficit(FleetJob.BomberStrike) +
                _fleetPlan.GetDeficit(FleetJob.FighterCover) > 0;
            bool allowWings = (hasSquadronRoom || planWingGap) && !_decisionModel.NeedsMinimumFleet(shipCount);
            float spendLimit = _stationPressure.HasPressure ? _economyModel.Money
                : buyNow ? _economyModel.Money + _incomeRate.IncomePerSecond * PLAN_SHORT_SAVE_SECONDS
                : _fleetPlan.Budget;
            int free = PurchaseCapacityLimit - _unitLimitModel.CurrentUnitCapacity;
            if (!_stationPressure.HasPressure && _planSaving.TryGet(BattleClock.CurrentElapsed, out FleetPlanPick kept) &&
                CanOrderForPlan(kept.Unit) && GetData(kept.Unit).UnitCapacity <= free)
            {
                selectedId = kept.Unit;
                selectedData = GetData(kept.Unit);
                if (IsAffordable(selectedData)) _planSaving.Clear();
                RecordFleetPlan(true, kept, spendLimit, false, true);
                return true;
            }
            _planSaving.Clear();
            bool found = _fleetPlan.TrySelect(_unitStatus, spendLimit, free, GetLargestOwnCapacity(), _jobWeights,
                true, allowWings, out FleetPlanPick pick);
            bool ahead = !found && !_stationPressure.HasPressure && _economyModel.Money >=
                             PLAN_AHEAD_BILL_SHARE * _fleetPlan.GetBill(_fleetPlan.Tier, _unitStatus) &&
                         _fleetPlan.TrySelectNextWave(_unitStatus, _economyModel.Money, free, GetLargestOwnCapacity(),
                             _jobWeights, true, allowWings, out pick);
            found |= ahead;
            RecordFleetPlan(found, pick, spendLimit, ahead, false);
            if (!found) return false;
            selectedId = pick.Unit;
            selectedData = GetData(pick.Unit);
            if (!_stationPressure.HasPressure && pick.FitsCapacity && !IsAffordable(selectedData))
                _planSaving.Track(pick, BattleClock.CurrentElapsed);
            return true;
        }

        /// <summary>
        /// Counter picks weight the job deficits instead of picking the unit: a job's weight is 1 + the best counter
        /// score among its units ÷ the best score of all units; 1 for every job while no hostile is known. Screen is
        /// the exception: its raise goes to the fighter wings (<see cref="EnemyFleetPlanModel.PreferFightersOverScreen"/>).
        /// </summary>
        private void UpdateJobWeights()
        {
            Array.Fill(_jobWeights, 1f);
            RaiseCounterJobWeights();
            EnemyFleetPlanModel.PreferFightersOverScreen(_jobWeights);
        }

        private void RaiseCounterJobWeights()
        {
            if (!_stateProvider.TryCopyOutmatchingArmada(_hostileForce))
                _forceBuilder.BuildKnown(_hostileForce, _intel, Time.time, sighting => true);
            if (_hostileForce.IsEmpty) return;
            PlayerId self = _owner.Id;
            _forceBuilder.Build(_ownForce, entity => entity.Owner == self, _liveUnitCounts);
            _candidates.Clear();
            _candidateIds.Clear();
            _candidateData.Clear();
            foreach (KeyValuePair<ShipType, FactionData> option in _factionModel.ShipFactionData)
                AddCounterOption<ShipUnitRequest>(UnitTypeId.Ship(option.Key), option.Key.ToString(), option.Value,
                    IsAvailable(option.Value), true, false);
            foreach (KeyValuePair<SquadronType, FactionData> option in _factionModel.SquadronFactionData)
                AddCounterOption<SquadronUnitRequest>(UnitTypeId.Squadron(option.Key), option.Key.ToString(),
                    option.Value, IsAvailable(option.Value) && !option.Value.IsHero, true, false);
            _counterModel.ScoreAll(_ownForce, _hostileForce, _candidates, _candidateScores, _economyModel.Money,
                _reinforcementData.MaxUnitCapacity);
            double best = 0.0;
            foreach (double score in _candidateScores) best = Math.Max(best, score);
            if (best <= 0.0) return;
            for (int i = 0; i < _candidateScores.Count; i++)
                if (_candidateScores[i] > 0.0)
                    _fleetPlan.RaiseJobWeight(_candidateIds[i], 1f + (float)(_candidateScores[i] / best), _jobWeights);
        }

        /// <summary>One <c>fleetPlan</c> row per plan evaluation: tier, wave, the pick or the wait, and every job's fill.</summary>
        private void RecordFleetPlan(bool found, FleetPlanPick pick, float spendLimit, bool ahead, bool kept)
        {
            _fleetPlanText.Clear();
            _fleetPlanText.Append(FormattableString.Invariant(
                $"tier={_fleetPlan.Tier};wave={_fleetPlan.Wave};budget={_fleetPlan.Budget:F0};spend={spendLimit:F0};"));
            if (found)
                _fleetPlanText.Append(
                    $"job={pick.Job};unit={pick.Unit};grade={pick.Grade};fits={pick.FitsCapacity};ahead={ahead};kept={kept};");
            _fleetPlanText.Append("deficits=");
            for (int i = 0; i < EnemyFleetPlanModel.JobCount; i++)
            {
                FleetJob job = (FleetJob)i;
                _fleetPlanText.Append(FormattableString.Invariant(
                    $"{job}:{_fleetPlan.GetFilled(job)}/{_fleetPlan.GetTarget(job)}x{_jobWeights[i]:F2},"));
            }
            _fleetPlanText.Append(found ? ";reason=pick" : ";reason=wait");
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "fleetPlan", _fleetPlanText.ToString());
        }

        /// <summary>Population of the largest own ship type, alive or bought.</summary>
        private int GetLargestOwnCapacity()
        {
            int largest = 0;
            foreach (KeyValuePair<ShipType, FactionData> option in _factionModel.ShipFactionData)
                if (_unitLimitModel.GetReservedCount<ShipUnitRequest>(option.Key.ToString()) > 0)
                    largest = Math.Max(largest, option.Value.UnitCapacity);
            return largest;
        }

        private bool TryGetData(UnitTypeId unit, out FactionData data) => unit.IsShip
            ? _factionModel.ShipFactionData.TryGetValue(unit.ShipType, out data)
            : _factionModel.SquadronFactionData.TryGetValue(unit.SquadronType, out data);

        private FactionData GetData(UnitTypeId unit) => unit.IsShip
            ? _factionModel.ShipFactionData[unit.ShipType]
            : _factionModel.SquadronFactionData[unit.SquadronType];

        private int GetReservedCount(UnitTypeId unit) => unit.IsShip
            ? _unitLimitModel.GetReservedCount<ShipUnitRequest>(unit.ShipType.ToString())
            : _unitLimitModel.GetReservedCount<SquadronUnitRequest>(unit.SquadronType.ToString());

        /// <summary>
        /// A fleet plan unit may be bought at all: unlocked, not a hero, below its purchase limit and able to land.
        /// Plan picks skip the station-level tier floor (a level 5 station still buys a Carrack) and the level-1
        /// corvette rules.
        /// </summary>
        private bool IsOfferedForPlan(UnitTypeId unit) =>
            TryGetData(unit, out FactionData data) && IsAvailable(data) && !data.IsHero &&
            (!unit.IsShip || IsShipClassAllowed(unit)) &&
            GetReservedCount(unit) < EnemyUnitLimitModel.GetPurchaseLimit(data, true) &&
            EnemyUnitLimitModel.GetCapacity(data, true) <= PurchaseCapacityLimit;

        /// <summary><see cref="IsOfferedForPlan"/> and may be queued now: queue limit, no build of the type waiting.</summary>
        private bool CanOrderForPlan(UnitTypeId unit) =>
            IsOfferedForPlan(unit) && (unit.IsShip
                ? CanReserve<ShipUnitRequest>(unit.ShipType.ToString(), GetData(unit), true)
                : CanReserve<SquadronUnitRequest>(unit.SquadronType.ToString(), GetData(unit), true));

        /// <summary>D4: wings the hangars of owned ships field; bomber wings fill BomberStrike, the rest FighterCover.</summary>
        private int CountHangarWings(FleetJob job)
        {
            int count = 0;
            foreach (KeyValuePair<ShipType, FactionData> option in _factionModel.ShipFactionData)
            {
                int owned = _unitLimitModel.GetReservedCount<ShipUnitRequest>(option.Key.ToString());
                if (owned == 0) continue;
                foreach (UnitCombatProfile wing in _profileCatalog.Get(UnitTypeId.Ship(option.Key)).Hangar)
                    if (wing.ShipClass == ShipClass.Bomber == (job == FleetJob.BomberStrike)) count += owned;
            }
            return count;
        }

        /// <summary>Production's view of each unit type for the fleet plan.</summary>
        private sealed class FleetUnitStatus : IFleetUnitStatus
        {
            private readonly EnemyProductionStrategy _strategy;

            public FleetUnitStatus(EnemyProductionStrategy strategy) => _strategy = strategy;

            public bool IsUnlocked(UnitTypeId unit) =>
                _strategy.TryGetData(unit, out FactionData data) && _strategy.IsAvailable(data);

            public bool IsOffered(UnitTypeId unit) => _strategy.IsOfferedForPlan(unit);
            public bool CanOrder(UnitTypeId unit) => _strategy.CanOrderForPlan(unit);
            public float GetPrice(UnitTypeId unit) => _strategy.GetData(unit).Price;
            public int GetCapacity(UnitTypeId unit) => _strategy.GetData(unit).UnitCapacity;
            public int GetOwned(UnitTypeId unit) => _strategy.GetReservedCount(unit);
            public int GetHangarWings(FleetJob job) => _strategy.CountHangarWings(job);
        }

        /// <summary>
        /// Picks a wing while <see cref="HasSquadronRoom"/> outside the fleet plan: the cheapest
        /// <see cref="ShipClass.Fighter"/> wing (the cheapest interceptor when the faction has no fighter yet), a bomber
        /// only when there is neither. Bombers for the fleet come from the plan's BomberStrike job.
        /// Interceptors come from <see cref="TryBuyParallelInterceptor"/>. Hero wings are never picked here.
        /// </summary>
        private bool TrySelectSquadron(
            int shipCount,
            out KeyValuePair<SquadronType, FactionData> selected,
            bool captureWing = false)
        {
            selected = default;
            if (!HasSquadronRoom(shipCount))
            {
                return false;
            }

            bool hasFighter = TrySelectCheapestWing(ShipClass.Fighter, out KeyValuePair<SquadronType, FactionData> fighter) ||
                              TrySelectCheapestWing(ShipClass.Interceptor, out fighter);
            if (captureWing && hasFighter)
            {
                selected = fighter;
                return true;
            }

            bool found = false;
            bool selectedIsBomber = false;
            int selectedCount = 0;
            foreach (KeyValuePair<SquadronType, FactionData> option
                     in _factionModel.SquadronFactionData)
            {
                if (!IsAvailable(option.Value) ||
                    !CanReserve<SquadronUnitRequest>(
                        option.Key.ToString(),
                        option.Value))
                {
                    continue;
                }

                ShipClass wingClass = _profileCatalog.Get(UnitTypeId.Squadron(option.Key)).ShipClass;
                bool isCheapFighter = hasFighter && option.Key == fighter.Key;
                if (wingClass == ShipClass.HeroStrikecraft ||
                    wingClass != ShipClass.Bomber && hasFighter && !isCheapFighter)
                    continue;
                bool isBomber = wingClass == ShipClass.Bomber;
                int count = _unitLimitModel.GetReservedCount<SquadronUnitRequest>(option.Key.ToString());
                if (found && (isBomber && !selectedIsBomber ||
                              isBomber == selectedIsBomber && (count > selectedCount ||
                                  count == selectedCount && option.Value.Price >= selected.Value.Price)))
                {
                    continue;
                }

                selected = option;
                selectedIsBomber = isBomber;
                selectedCount = count;
                found = true;
            }

            return found;
        }

        /// <summary>The cheapest available wing of <paramref name="wingClass"/> that can be queued now.</summary>
        private bool TrySelectCheapestWing(ShipClass wingClass, out KeyValuePair<SquadronType, FactionData> selected)
        {
            selected = default;
            bool found = false;
            foreach (KeyValuePair<SquadronType, FactionData> option in _factionModel.SquadronFactionData)
            {
                if (_profileCatalog.Get(UnitTypeId.Squadron(option.Key)).ShipClass != wingClass ||
                    !IsAvailable(option.Value) ||
                    !CanReserve<SquadronUnitRequest>(option.Key.ToString(), option.Value) ||
                    found && option.Value.Price >= selected.Value.Price) continue;
                selected = option;
                found = true;
            }
            return found;
        }

        /// <summary>
        /// While capture wings are missing, one interceptor wing builds beside them on its own pipeline when the money
        /// left after the mandatory bill (<paramref name="mandatoryCosts"/>) pays for it. Nothing is added while a
        /// satellite or mine on a captured site waits.
        /// </summary>
        private void TryBuyParallelInterceptor(int shipCount, float mandatoryCosts)
        {
            if (PriorityConstructionPending || _stationPressure.IsStationCritical || !HasSquadronRoom(shipCount) ||
                !TrySelectCheapestWing(ShipClass.Interceptor, out KeyValuePair<SquadronType, FactionData> interceptor) ||
                _purchaseProcessor.GetQueueRemainingTime(interceptor.Key.ToString()) > 0f ||
                _economyModel.Money - mandatoryCosts < interceptor.Value.Price)
                return;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "parallelInterceptor",
                FormattableString.Invariant(
                    $"unit={interceptor.Key};cost={interceptor.Value.Price};money={_economyModel.Money:F1};mandatory={mandatoryCosts:F1}"));
            UnitRequest request = _requestFactory.ConstructUnitRequest(interceptor.Value, interceptor.Key);
            RecordExtraPurchase(request);
            _purchaseProcessor.Purchase(request);
        }

        /// <summary>
        /// Prefers an affordable type with fewer existing copies, then the strongest platform within budget.
        /// With <paramref name="cheapestOnly"/> the cheapest buildable type is the only choice. A type whose tier
        /// interval runs (<see cref="EnemyPlatformTier"/>) is skipped. A repair platform joins only enough armed
        /// platforms and an uncovered armed platform to stand beside (<see cref="EnemyRepairPlatformRule"/>).
        /// </summary>
        private bool TrySelectDefense(
            bool cheapestOnly,
            out KeyValuePair<DefendPlatformType, FactionData> selected)
        {
            selected = default;
            bool found = false;
            foreach (KeyValuePair<DefendPlatformType, FactionData> option
                     in _factionModel.DefendPlatforms)
            {
                if (EnemyRepairPlatformRule.IsRepairPlatform(option.Key) &&
                    (cheapestOnly || !CanAddRepairPlatform(option.Key)))
                {
                    continue;
                }

                if (!IsAvailable(option.Value) || !IsPlatformTierReady(option.Value) ||
                    !CanReserve<DefendPlatformUnitRequest>(
                        option.Key.ToString(),
                        option.Value))
                {
                    continue;
                }

                if (cheapestOnly)
                {
                    if (!found || option.Value.Price < selected.Value.Price)
                    {
                        selected = option;
                        found = true;
                    }
                    continue;
                }

                bool isAffordable = IsAffordable(option.Value);
                bool isSelectedAffordable = found && IsAffordable(selected.Value);
                int copies = _unitLimitModel.GetReservedCount<DefendPlatformUnitRequest>(option.Key.ToString());
                int selectedCopies = found
                    ? _unitLimitModel.GetReservedCount<DefendPlatformUnitRequest>(selected.Key.ToString()) : int.MaxValue;
                bool isBetter = !found || (isAffordable
                    ? !isSelectedAffordable || copies < selectedCopies ||
                      copies == selectedCopies && option.Value.Price > selected.Value.Price
                    : !isSelectedAffordable && option.Value.Price < selected.Value.Price);
                if (isBetter)
                {
                    selected = option;
                    found = true;
                }
            }

            return found;
        }

        private bool CanAddRepairPlatform(DefendPlatformType repairType)
        {
            int armed = 0;
            foreach (DefendPlatformType type in _factionModel.DefendPlatforms.Keys)
                if (!EnemyRepairPlatformRule.IsRepairPlatform(type))
                    armed += _unitLimitModel.GetReservedCount<DefendPlatformUnitRequest>(type.ToString());
            int repairers = _unitLimitModel.GetReservedCount<DefendPlatformUnitRequest>(repairType.ToString());
            return EnemyRepairPlatformRule.CanAdd(armed, repairers) &&
                   _enemyStructurePlacementService.TryGetRepairPlatformPosition(out _);
        }

        // N5: at the unit cap money buys no ship, so the platform interval no longer holds it back
        // (2026-11-26: an ally at 120/120 banked 67k → 256k in 530 s while placing three platforms).
        /// <summary>N5: at the unit cap, why money is not going into platforms; one row per change.</summary>
        private void RecordCapSpend(bool hasDefenseSelection, bool canBuildDefense)
        {
            string key = FormattableString.Invariant(
                $"platformSelected={hasDefenseSelection};canBuild={canBuildDefense};inProgress={_purchaseProcessor.HasPlatformInProgress}");
            if (key == _lastCapSpend) return;
            _lastCapSpend = key;
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "capSpend",
                FormattableString.Invariant($"{key};money={_economyModel.Money:F0}"));
        }

        private string _lastCapSpend;

        private bool IsPlatformTierReady(FactionData data) => _capacityBlocked || BattleClock.CurrentElapsed >=
            (EnemyPlatformTier.IsBig(data) ? _nextBigPlatformTime : _nextSmallPlatformTime);

        /// <summary>Starts the tier's interval: after a purchase, and after a loss as the rebuy delay (W50).</summary>
        private void DelayPlatformTier(FactionData data)
        {
            float until = BattleClock.CurrentElapsed + EnemyPlatformTier.GetPurchaseInterval(data);
            if (EnemyPlatformTier.IsBig(data)) _nextBigPlatformTime = Math.Max(_nextBigPlatformTime, until);
            else _nextSmallPlatformTime = Math.Max(_nextSmallPlatformTime, until);
        }

        /// <summary>A platform type whose reserved count dropped since the last evaluation lost one: its tier waits.</summary>
        private void TrackPlatformLosses()
        {
            foreach (KeyValuePair<DefendPlatformType, FactionData> option in _factionModel.DefendPlatforms)
            {
                int count = _unitLimitModel.GetReservedCount<DefendPlatformUnitRequest>(option.Key.ToString());
                if (_platformCounts.TryGetValue(option.Key, out int previous) && count < previous)
                    DelayPlatformTier(option.Value);
                _platformCounts[option.Key] = count;
            }
        }

        /// <summary>
        /// Picks the cheapest unlocked next tier, not already being researched, among the lines that raise income
        /// (<paramref name="raisesIncome"/>) or among the combat lines.
        /// </summary>
        private bool TrySelectResearch(
            bool raisesIncome,
            out ResearchType selectedType,
            out ResearchTierData selectedTier)
        {
            selectedType = default;
            selectedTier = null;
            if (!raisesIncome && CountCombatResearchInProduction() >= MAX_ACTIVE_COMBAT_RESEARCH)
            {
                return false;
            }

            foreach (ResearchType researchType in _research.ResearchTypes)
            {
                if (!_research.TryGetNextTier(researchType, out ResearchTierData tier) ||
                    RaisesIncome(tier) != raisesIncome ||
                    !IsAvailable(tier.FactionData) ||
                    !CanReserve<ResearchUnitRequest>(researchType.ToString(), tier.FactionData))
                {
                    continue;
                }

                int priority = IncomePriority(researchType);
                int selectedPriority = IncomePriority(selectedType);
                if (selectedTier == null || priority > selectedPriority ||
                    priority == selectedPriority && tier.FactionData.Price < selectedTier.FactionData.Price)
                {
                    selectedType = researchType;
                    selectedTier = tier;
                }
            }

            return selectedTier != null;
        }

        /// <summary>A line in production still offers the tier being built as its next tier.</summary>
        private int CountCombatResearchInProduction()
        {
            int count = 0;
            foreach (ResearchType researchType in _research.ResearchTypes)
            {
                if (_research.TryGetNextTier(researchType, out ResearchTierData tier) && !RaisesIncome(tier) &&
                    _purchaseProcessor.GetQueueRemainingTime(researchType.ToString()) > 0f)
                {
                    count++;
                }
            }

            return count;
        }

        private static int IncomePriority(ResearchType type) => type switch
        {
            ResearchType.IncreasedStationIncome => 2,
            ResearchType.IncreasedProduction => 1,
            _ => 0
        };

        private static bool RaisesIncome(ResearchTierData tier)
        {
            foreach (ResearchEffect effect in tier.Effects)
            {
                if (effect.Stat == ResearchStat.Income || effect.Stat == ResearchStat.StationIncome)
                {
                    return true;
                }
            }

            return false;
        }

        private UnitRequest CreateResearchRequest(ResearchType researchType, ResearchTierData tier)
        {
            return _requestFactory.ConstructUnitRequest(
                tier.FactionData,
                researchType,
                _research.GetCompletedTiers(researchType) + 1);
        }

        /// <remarks>
        /// A ship type with a build already waiting behind the one in production is not bought again (one in
        /// production, none waiting): the money goes to another type or to the unit being saved for.
        /// </remarks>
        /// <summary>The last force build counted at least one living own ship.</summary>
        private bool HasLiveShips()
        {
            foreach (KeyValuePair<UnitTypeId, int> pair in _liveUnitCounts)
                if (pair.Key.IsShip && pair.Value > 0) return true;
            return false;
        }

        private bool CanReserve<TRequest>(string requestId, FactionData data, bool ignoreUsedCapacity = false)
        {
            bool isCombatUnit = typeof(TRequest) == typeof(ShipUnitRequest) || typeof(TRequest) == typeof(SquadronUnitRequest);
            // The per-type queue and purchase limits are the human ones (W69, D6).
            return _purchaseProcessor.CanQueue(requestId, ProductionModel.GetQueueLimit(data, isCombatUnit)) &&
                (typeof(TRequest) != typeof(ShipUnitRequest) || !_purchaseProcessor.HasWaitingBuild(requestId)) &&
                _unitLimitModel.GetReservedCount<TRequest>(requestId) <
                    EnemyUnitLimitModel.GetPurchaseLimit(data, isCombatUnit) &&
                EnemyUnitLimitModel.GetCapacity(data, isCombatUnit) <= PurchaseCapacityLimit -
                    (ignoreUsedCapacity ? 0 : _unitLimitModel.CurrentUnitCapacity);
        }

        private bool IsShipClassAllowed(UnitTypeId shipId) =>
            (_factionModel.CurrentLevel != 1 || _profileCatalog.Get(shipId).ShipClass == ShipClass.Corvette) &&
            CanLandShip(shipId);

        /// <summary>
        /// W56: with no living own station an assault capital lands only beside the group body, which may be gone when
        /// its long build ends. So without an own station no assault capital is bought (2026-11-29 F5: 65 failed
        /// MC80Justice landings and 3 refunds after the Rebel station fell); ships bought before still land beside the
        /// body or are refunded.
        /// </summary>
        private bool CanLandShip(UnitTypeId shipId) =>
            _productionAccess.ProductionHost == _owner.Id && _productionAccess.HasHostBase ||
            !_factionModel.IsAssaultCapital(shipId.ShipType, _profileCatalog.Get(shipId).ShipClass);

        private bool IsAvailable(FactionData data)
        {
            return data.AvailableLevel <= _factionModel.CurrentLevel;
        }

        private bool IsAffordable(FactionData data)
        {
            return data.Price <= _economyModel.Money;
        }
    }
}
