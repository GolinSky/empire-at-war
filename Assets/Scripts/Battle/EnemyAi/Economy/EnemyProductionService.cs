using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using System;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Squadrons;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Players;
using UnityEngine;
using EmpireAtWar.Core;
using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// The AI's purchases and build queue: accepts or rejects a purchase, advances the builds every tick and hands
    /// finished builds to <see cref="EnemyDeploymentService"/>. Also the AI's station income and station cheat.
    /// </summary>
    public sealed class EnemyProductionService : Controller<EnemyFactionModel>, IEnemyPurchaseProcessor, IEnemyStationCheat, IInitializable, ILateDisposable,
        ITickable
    {
        private readonly IWallet _wallet;
        private readonly IEconomyModelObserver _economyModel;
        private readonly UnitCombatProfileCatalog _profiles;
        private readonly IEnemyAiStateProvider _aiState;
        private readonly IEnemyStructurePlacementService _enemyStructurePlacementService;
        private readonly IProductionAccess _productionAccess;
        private readonly IEnemySquadronCommander _squadronCommander;
        private readonly IPlayerRegistry _playerRegistry;
        private readonly EnemyUnitLimitModel _unitLimitModel;
        private readonly BattleRules _battleRules;
        private readonly PlayerSlot _owner;
        private readonly EnemyBuildQueue _builds = new EnemyBuildQueue();
        private readonly FactionResearchModel _research;
        private readonly SecondStationLevelModel _secondStation;
        private readonly EnemyUnitUnlocks _unlocks;
        private readonly EnemyDeploymentService _deployment;
        private readonly Comparison<UnitRequest> _smallestShipFirst;
        private readonly Comparison<UnitRequest> _strongestShipFirst;
        // Cached: a method group passed every tick allocates a new delegate each time.
        private readonly Action<UnitRequest> _executeBuild;
        private readonly Action<IReadOnlyList<UnitRequest>, int> _deployDefenseWave;
        private readonly HashSet<string> _busyPipelines = new HashSet<string>();
        private readonly List<ShipUnitRequest> _refundOrder = new List<ShipUnitRequest>();
        private readonly List<ShipUnitRequest> _readyShips = new List<ShipUnitRequest>();
        /// <summary>Seconds between two queue refunds for a saved fleet-plan ship (a refund must not loop).</summary>
        private const float QUEUE_REFUND_COOLDOWN_SECONDS = 60f;
        private readonly EnemyProductionRecorder _recorder;
        private float _nextQueueRefundAt;
        private float _reserveFullAt = float.NegativeInfinity;
        private float _assaultWavePlanUntil;
        private bool _outerWingCountSent;
        private bool _isInitialized;

        public EnemyProductionService(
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
            BattleRules battleRules,
            PlayerSlot owner,
            IEnemyAiStateProvider aiState,
            SpaceStationFactory stationFactory,
            UnitCombatProfileCatalog profiles,
            SecondStationLevelModel secondStation,
            IEnemyForwardSpawnAnchors forwardAnchors,
            IEconomyModelObserver economyModel,
            EnemyUnitUnlocks unlocks) : base(model)
        {
            _unlocks = unlocks;
            _economyModel = economyModel;
            _secondStation = secondStation;
            _deployment = new EnemyDeploymentService(model, _builds, wallet, shipSpawnPoints,
                enemyStructurePlacementService, productionAccess, squadronLauncher, squadronCommander, shipFactory,
                miningFacilityFactory, defendPlatformFactory, stationFactory, research, unitLimitModel,
                battleRules, owner, aiState, profiles, secondStation, forwardAnchors);
            _smallestShipFirst = _deployment.CompareHullSize;
            _strongestShipFirst = _deployment.CompareStrength;
            _executeBuild = _deployment.Execute;
            _deployDefenseWave = _deployment.DeployDefenseWave;
            _owner = owner;
            _recorder = new EnemyProductionRecorder(owner);
            _aiState = aiState;
            _profiles = profiles;
            _playerRegistry = playerRegistry;
            _research = research;
            StationIncomeSource = new StationIncomeSource(model, research, secondStation, economyProvider);
            _wallet = wallet;
            _unitLimitModel = unitLimitModel;
            _battleRules = battleRules;
            _enemyStructurePlacementService = enemyStructurePlacementService;
            _productionAccess = productionAccess;
            _squadronCommander = squadronCommander;
        }

        /// <summary>The AI's station income in its own economy.</summary>
        public StationIncomeSource StationIncomeSource { get; }
        public bool HasPendingReinforcement => _builds.Count > 0;
        public bool PriorityConstructionPending { get; set; }
        public bool IsUpgradingStation => _builds.Builds.Any(build => build.Request is LevelUnitRequest);
        public bool IsUpgradingSecondStation =>
            _builds.Builds.Any(build => build.Request is SecondStationLevelUnitRequest);
        public bool HasActiveProduction => _builds.Builds.Any(build => build.TimeLeft > 0f);
        public IReadOnlyList<EnemyPendingBuild> PendingBuilds => _builds.Builds;
        public bool HasPlatformInProgress =>
            _builds.Builds.Any(build => build.Request is DefendPlatformUnitRequest) ||
            _deployment.HasPlatformConstructing;
        /// <summary>Living squadrons the AI paid for; hangar squadrons are free and never listed.</summary>
        public IEnumerable<long> BuiltSquadrons => _deployment.BuiltSquadrons;
        private PlayerId Owner => _owner.Id;

        public bool CanQueue(string requestId, int maxCount) =>
            (requestId != SecondStationUnitRequest.REQUEST_ID ||
             Model.AdditionalStationsBuilt == 0 && Model.HasSecondStationLevel &&
             _productionAccess.ProductionHost == Owner && _productionAccess.HasHostBase) &&
            _builds.CanAdd(requestId, maxCount);
        public float GetQueueRemainingTime(string requestId) => _builds.GetRemainingTime(requestId);
        public bool HasWaitingBuild(string requestId) => _builds.CountUnfinished(requestId) > 1;

        /// <summary>Ship queue rule only: the second-station rule of <see cref="CanQueue"/> does not apply to ships.</summary>
        public bool CanQueueInPlaceOf(ShipUnitRequest order, string requestId, int maxCount) =>
            _builds.CanAdd(requestId, maxCount, order);

        public void CancelQueuedShip(ShipUnitRequest order)
        {
            _builds.RemoveAll(request => ReferenceEquals(request, order));
            _unitLimitModel.CancelShipOrder();
            _deployment.ReleaseUnit(order);
            _wallet.Refund(order);
        }

        public void ReserveExternalPipeline(string requestId) => _builds.ReserveExternalPipeline(requestId);

        public void ReleaseExternalPipeline(string requestId) => _builds.ReleaseExternalPipeline(requestId);

        public void Initialize()
        {
            if (_isInitialized)
            {
                return;
            }

            _unitLimitModel.Reset();
            _enemyStructurePlacementService.Reset();
            StationIncomeSource.Register();
            Model.OnLevelUpgraded += RecalculateIncome;
            _secondStation.BuiltChanged += HandleSecondStationChanged;
            _playerRegistry.RegisterAiStationCheat(Owner, this);
            _isInitialized = true;
        }

        public void LateDispose()
        {
            CancelPendingBuilds();

            if (!_isInitialized)
            {
                return;
            }

            StationIncomeSource.Release();
            Model.OnLevelUpgraded -= RecalculateIncome;
            _secondStation.BuiltChanged -= HandleSecondStationChanged;
            _playerRegistry.UnregisterAiStationCheat(Owner);
            _isInitialized = false;
        }

        public bool ForceUpgradeStation()
        {
            if (_productionAccess.ProductionHost != Owner ||
                Model.GetCurrentLevelFactionData() == null || !_productionAccess.HasHostBase)
            {
                return false;
            }

            // Refund a building upgrade so its later completion cannot exceed the level limit.
            foreach (EnemyPendingBuild upgrade in _builds.Builds.Where(build => build.Request is LevelUnitRequest))
            {
                _wallet.Refund(upgrade.Request);
            }

            _builds.RemoveAll(request => request is LevelUnitRequest);
            Model.CompleteLevelUpgrade();
            return true;
        }

        public void Purchase(UnitRequest unitRequest)
        {
            if (unitRequest is SecondStationLevelUnitRequest secondLevel && !CanUpgradeSecondStation(secondLevel) ||
                !CanQueue(unitRequest.Id, PurchaseLimits.GetQueueLimit(unitRequest)) ||
                unitRequest is SecondStationUnitRequest && !_enemyStructurePlacementService.TryGetSecondStationPosition(out _) ||
                !_productionAccess.CanProduce ||
                unitRequest is LevelUnitRequest &&
                (_productionAccess.ProductionHost != Owner || !_productionAccess.HasHostBase))
            {
                _recorder.PurchaseUnavailable(unitRequest);
                return;
            }

            switch (unitRequest)
            {
                case LevelUnitRequest levelUnitRequest:
                    if (IsUpgradingStation || !_wallet.TrySpend(levelUnitRequest))
                    {
                        return;
                    }

                    break;
                case SecondStationLevelUnitRequest:
                    if (IsUpgradingSecondStation || !_wallet.TrySpend(unitRequest))
                    {
                        return;
                    }

                    break;
                case ShipUnitRequest:
                    if (!TryReserveAndSpend(unitRequest))
                    {
                        return;
                    }

                    _unitLimitModel.RecordShipOrder();
                    break;
                // A research reservation blocks a second purchase of the line until the tier completes.
                case ResearchUnitRequest:
                case SecondStationUnitRequest:
                case SquadronUnitRequest:
                case MiningFacilityUnitRequest:
                case DefendPlatformUnitRequest:
                    if (!TryReserveAndSpend(unitRequest))
                    {
                        return;
                    }

                    break;
                default:
                    return;
            }

            _recorder.PurchaseAccepted(unitRequest, _unitLimitModel.CurrentUnitCapacity);
            _recorder.DockShipAccepted(unitRequest, Model);
            // Platforms and miners wait their queue build time like a human's, then are placed and built on site (W69).
            _builds.Add(unitRequest, unitRequest.FactionData.BuildTime);
        }

        public void PurchaseDefense(UnitRequest unitRequest, bool allowExtra, bool firstOnly)
        {
            _deployment.RecordDefenseFlags(unitRequest, allowExtra, firstOnly);
            Purchase(unitRequest);
            if (!_builds.Builds.Any(build => build.Request == unitRequest))
            {
                _deployment.ForgetDefenseFlags(unitRequest);
                return;
            }

            _deployment.HoldPlatformSpot(unitRequest);
        }

        public void PurchaseAllySiegePlatform(UnitRequest unitRequest)
        {
            _deployment.AddAllySiegeBuild(unitRequest);
            Purchase(unitRequest);
            if (!_builds.Builds.Any(build => build.Request == unitRequest))
            {
                _deployment.ForgetAllySiegeBuild(unitRequest);
                return;
            }

            _deployment.HoldPlatformSpot(unitRequest);
        }

        public void Tick()
        {
            if (!_outerWingCountSent)
            {
                _squadronCommander.SetOuterWingCount(
                    EnemyWingPricing.HasCheapFighterWing(Model.SquadronFactionData, _profiles) ? 2 : 1);
                _outerWingCountSent = true;
            }
            _squadronCommander.SetWingPatrol(Model.HasWingPatrolLevel);
            bool hasRally = _aiState.TryGetReinforcementRally(out Vector3 rally, out bool defendHome);
            _squadronCommander.SetStationDefense(hasRally && defendHome ? rally : (Vector3?)null);
            _squadronCommander.SetZoneScoutTarget(_aiState.ZoneScoutTarget);
            _aiState.ReportReinforcementBudget(GetReinforcementBudget());
            if (!defendHome)
            {
                _deployment.DropHeldReinforcement();
            }

            bool hasStation = _productionAccess.TryGetProductionBase(out var station);
            _recorder.Station(hasStation, station, defendHome, _secondStation);
            _recorder.DockOwnership(_unlocks.OwnsDock, Model.CurrentLevel);
            AdvanceBuilds(Time.deltaTime, defendHome);
        }

        public void Advance(float deltaTime)
        {
            _aiState.TryGetReinforcementRally(out _, out bool defendHome);
            AdvanceBuilds(deltaTime, defendHome);
        }

        /// <summary>Puts back a saved build: its reservation is taken again and it keeps its time left.</summary>
        public void RestorePendingBuild(UnitRequest unitRequest, float timeLeft)
        {
            _deployment.AdoptReservation(unitRequest);
            // A superseded second-station upgrade is refunded when it completes.
            _builds.Add(unitRequest, timeLeft);
        }

        /// <summary>Counts a restored unit against the limits again and frees its slot when it is gone.</summary>
        public void AdoptShip(IEntity ship, ShipUnitRequest unitRequest) => _deployment.AdoptShip(ship, unitRequest);

        public void AdoptSquadron(ISquadronFacade squadron, SquadronUnitRequest unitRequest) =>
            _deployment.AdoptSquadron(squadron, unitRequest);

        public void AdoptMiningFacility(IEntity facility, MiningFacilityUnitRequest unitRequest) =>
            _deployment.AdoptMiningFacility(facility, unitRequest);

        public void AdoptDefendPlatform(IEntity platform, DefendPlatformUnitRequest unitRequest) =>
            _deployment.AdoptDefendPlatform(platform, unitRequest);

        public void AdoptSecondStation(IEntity station, SecondStationUnitRequest unitRequest) =>
            _deployment.AdoptSecondStation(station, unitRequest);

        /// <summary>
        /// W63 addendum: what this AI can still add to a fight: its bank, the credits its free unit capacity takes at the
        /// average price per slot of its unlocked ships, and the seconds until a ship bought now is on the map (a free
        /// production pipeline or the shortest running build, plus the average build time).
        /// </summary>
        private EnemyReinforcementBudget GetReinforcementBudget()
        {
            float price = 0f;
            float slots = 0f;
            float buildTime = 0f;
            int types = 0;
            foreach (KeyValuePair<ShipType, FactionData> ship in Model.ShipFactionData)
            {
                if (!_unlocks.IsUnlocked(UnitTypeId.Ship(ship.Key), ship.Value))
                {
                    continue;
                }

                price += ship.Value.Price;
                slots += ship.Value.UnitCapacity;
                buildTime += ship.Value.BuildTime;
                types++;
            }
            int free = Math.Max(0, _battleRules.MaxUnitCapacity - _unitLimitModel.CurrentUnitCapacity);
            float capacityCredits = slots > 0f ? free * price / slots : 0f;
            float readySeconds = (types > 0 ? buildTime / types : 0f) + GetPipelineWaitSeconds();
            float now = BattleClock.CurrentElapsed;
            if (Model.IsAtUnitCap)
            {
                _reserveFullAt = now;
            }

            Model.MustSpend = EnemyMustSpendRule.MustSpend(
                EnemyMustSpendRule.IsReserveFull(Model.IsAtUnitCap, now, _reserveFullAt), _economyModel.Money,
                EnemyMustSpendRule.FleetReplacementCost(price, slots, _battleRules.MaxUnitCapacity),
                Model.MustSpend);
            return new EnemyReinforcementBudget(_economyModel.Money, capacityCredits, readySeconds);
        }

        /// <summary>Zero while a production pipeline is free; otherwise the time left on the shortest running build.</summary>
        private float GetPipelineWaitSeconds()
        {
            _busyPipelines.Clear();
            float shortest = float.PositiveInfinity;
            IReadOnlyList<EnemyPendingBuild> builds = _builds.Builds;
            for (int i = 0; i < builds.Count; i++)
            {
                EnemyPendingBuild build = builds[i];
                if (build.TimeLeft <= 0f)
                {
                    continue;
                }

                _busyPipelines.Add(build.Request.Id);
                shortest = Mathf.Min(shortest, build.TimeLeft);
            }
            return _busyPipelines.Count >= PurchaseLimits.MAX_ACTIVE_PIPELINES ? shortest : 0f;
        }

        /// <summary>True when an unlocked assault capital fits the free purchase capacity (fleet cap plus reserve).</summary>
        private bool AssaultCapitalFits()
        {
            int free = EnemyPurchaseMath.GetPurchaseCapacityLimit(_battleRules.MaxUnitCapacity) -
                       _unitLimitModel.CurrentUnitCapacity;
            foreach (KeyValuePair<ShipType, FactionData> ship in Model.ShipFactionData)
            {
                UnitTypeId unit = UnitTypeId.Ship(ship.Key);
                if (_unlocks.IsUnlocked(unit, ship.Value) && ship.Value.UnitCapacity <= free &&
                    Model.IsAssaultCapital(ship.Key, _profiles.Get(unit).ShipClass))
                {
                    return true;
                }
            }

            return false;
        }

        private void AdvanceBuilds(float deltaTime, bool defendHome)
        {
            if (!defendHome)
            {
                FreeRoomForSavedShip();
                FreeMoneyForSavedShip();
            }
            bool assault = !defendHome && _aiState.AssaultsBase;
            if (Model.CurrentLevel >= 4)
            {
                bool hasHeldReserve = HasHeldShipReserve();
                bool hasCapitalBuilding = HasAssaultCapitalBuilding();
                if (hasHeldReserve && hasCapitalBuilding)
                {
                    _assaultWavePlanUntil = BattleClock.CurrentElapsed + EnemyDeploymentRules.ASSAULT_WAVE_INTERVAL;
                }
                // At the unit cap no assault capital fits, so there is nothing to wait for: the plan counts as met (W33).
                Model.IsAssaultCapitalCapped = !AssaultCapitalFits();
                Model.HasAssaultReinforcementPlan = Model.IsAssaultCapitalCapped || hasCapitalBuilding &&
                    (hasHeldReserve || assault && BattleClock.CurrentElapsed < _assaultWavePlanUntil);
            }
            bool holdReserve = _productionAccess.CanProduce && (defendHome || _aiState.HoldFinishedReinforcements);
            // Opening: each ship deploys as soon as it is built, one by one, until the first outer zone is held.
            bool landingOpeningFleet = !defendHome &&
                (_aiState.ActiveShipCount < EnemyDeploymentRules.MINIMUM_REINFORCEMENT_WAVE || !_aiState.HoldsOuterZone);
            int minimumGroup = EnemyDeploymentRules.GetMinimumGroup(holdReserve, landingOpeningFleet, defendHome);
            bool allowLoneUnit = assault || !defendHome &&
                                 _unitLimitModel.CurrentUnitCapacity >= _battleRules.MaxUnitCapacity;
            // After the opening the strongest held ship lands first; the opening and a home defense land the smallest
            // first, so every ship that fits lands.
            bool strongestFirst = !landingOpeningFleet && !defendHome;
            _deployment.SetLandingOrder(strongestFirst);
            // A wave split over ticks by the spawn budget keeps one landing plan until its last ship lands.
            if (!_builds.HasReleasedBuilds)
            {
                _deployment.BeginDeploymentTick(CollectShipsReadyBy(deltaTime));
            }
            _builds.Advance(deltaTime, _executeBuild, minimumGroup,
                EnemyDeploymentRules.GetGroupWaitSeconds(allowLoneUnit),
                batchDeploymentRetries: defendHome,
                deployWave: defendHome && holdReserve ? _deployDefenseWave : null,
                maxBlockedHoldSeconds: EnemyDeploymentRules.MAX_DEPLOYMENT_HOLD_SECONDS,
                shipDeployOrder: strongestFirst ? _strongestShipFirst : _smallestShipFirst,
                maxCombatSpawns: EnemyDeploymentRules.MAX_COMBAT_SPAWNS_PER_TICK);
            Model.HeldShips = _builds.CountHeldShips();
            Model.HeldShipValue = _builds.SumHeldShipValue();
            Model.ReserveReadyCapacity = _builds.CountReadyCombatCapacity();
            Model.HeldAssaultCapitals = Model.CurrentLevel >= 4 ? CountHeldAssaultCapitals() : 0;
        }

        /// <summary>
        /// The fleet plan's paid ship lacks room (<see cref="EnemyFactionModel.SavedShipRoomNeeded"/>): the cheapest
        /// finished reserve ships waiting to land, at most half its size, are refunded until it fits. Nothing is refunded when the whole
        /// waiting reserve cannot free enough; assault capitals are kept.
        /// </summary>
        private void FreeRoomForSavedShip()
        {
            int needed = Model.SavedShipRoomNeeded;
            if (needed <= 0)
            {
                return;
            }

            Model.SavedShipRoomNeeded = 0;
            _refundOrder.Clear();
            int available = 0;
            IReadOnlyList<EnemyPendingBuild> builds = _builds.Builds;
            for (int i = 0; i < builds.Count; i++)
            {
                if (builds[i].TimeLeft > 0f || builds[i].Request is not ShipUnitRequest ship ||
                    ship.FactionData.UnitCapacity * 2 > Model.SavedShipCapacity ||
                    Model.IsAssaultCapital(ship.Key, _profiles.Get(UnitTypeId.Ship(ship.Key)).ShipClass))
                {
                    continue;
                }

                _refundOrder.Add(ship);
                available += ship.FactionData.UnitCapacity;
            }
            if (available < needed)
            {
                return;
            }

            _refundOrder.Sort((first, second) => first.FactionData.Price.CompareTo(second.FactionData.Price));
            int freed = 0;
            int refunded = 0;
            foreach (ShipUnitRequest ship in _refundOrder)
            {
                if (freed >= needed)
                {
                    break;
                }

                _builds.RemoveAll(request => ReferenceEquals(request, ship));
                _unitLimitModel.CancelShipOrder();
                _deployment.ReleaseUnit(ship);
                _wallet.Refund(ship);
                freed += ship.FactionData.UnitCapacity;
                refunded++;
            }
            _recorder.ReserveRefund(needed, freed, refunded, _economyModel.Money);
        }

        /// <summary>
        /// The fleet plan's saved ship lacks money (<see cref="EnemyFactionModel.SavedShipMoneyNeeded"/>): ships still
        /// being built that cost at most half of it are cancelled, cheapest first, until the refunds cover the gap. Nothing
        /// is cancelled when all of them together cannot; assault capitals are kept.
        /// </summary>
        private void FreeMoneyForSavedShip()
        {
            float needed = Model.SavedShipMoneyNeeded;
            if (needed <= 0f)
            {
                return;
            }

            Model.SavedShipMoneyNeeded = 0f;
            if (BattleClock.CurrentElapsed < _nextQueueRefundAt)
            {
                return;
            }

            _refundOrder.Clear();
            float available = 0f;
            IReadOnlyList<EnemyPendingBuild> builds = _builds.Builds;
            for (int i = 0; i < builds.Count; i++)
            {
                if (builds[i].TimeLeft <= 0f || builds[i].Request is not ShipUnitRequest ship ||
                    ship.FactionData.Price * 2f > Model.SavedShipPrice ||
                    Model.IsAssaultCapital(ship.Key, _profiles.Get(UnitTypeId.Ship(ship.Key)).ShipClass))
                {
                    continue;
                }

                _refundOrder.Add(ship);
                available += ship.FactionData.Price;
            }
            if (available < needed)
            {
                return;
            }

            _refundOrder.Sort((first, second) => first.FactionData.Price.CompareTo(second.FactionData.Price));
            float freed = 0f;
            int refunded = 0;
            foreach (ShipUnitRequest ship in _refundOrder)
            {
                if (freed >= needed)
                {
                    break;
                }

                CancelQueuedShip(ship);
                freed += ship.FactionData.Price;
                refunded++;
            }
            _nextQueueRefundAt = BattleClock.CurrentElapsed + QUEUE_REFUND_COOLDOWN_SECONDS;
            _recorder.QueueRefund(needed, freed, refunded, Model.SavedShipPrice, _economyModel.Money);
        }

        /// <summary>Finished ships that may land within <paramref name="deltaTime"/>: this tick's wave.</summary>
        private List<ShipUnitRequest> CollectShipsReadyBy(float deltaTime)
        {
            _readyShips.Clear();
            IReadOnlyList<EnemyPendingBuild> builds = _builds.Builds;
            for (int i = 0; i < builds.Count; i++)
            {
                if (builds[i].Request is ShipUnitRequest ship && builds[i].TimeLeft <= deltaTime &&
                    builds[i].DeploymentRetryIn <= deltaTime)
                {
                    _readyShips.Add(ship);
                }
            }

            return _readyShips;
        }

        // Loops instead of LINQ: AdvanceBuilds runs every AI tick.
        private bool HasHeldShipReserve()
        {
            IReadOnlyList<EnemyPendingBuild> builds = _builds.Builds;
            for (int i = 0; i < builds.Count; i++)
            {
                if (builds[i].IsReadyForDeployment && builds[i].Request is ShipUnitRequest)
                {
                    return true;
                }
            }

            return false;
        }

        private int CountHeldAssaultCapitals()
        {
            int count = 0;
            IReadOnlyList<EnemyPendingBuild> builds = _builds.Builds;
            for (int i = 0; i < builds.Count; i++)
            {
                if (builds[i].TimeLeft <= 0f && builds[i].Request is ShipUnitRequest ship &&
                    Model.IsAssaultCapital(ship.Key, _profiles.Get(UnitTypeId.Ship(ship.Key)).ShipClass))
                {
                    count++;
                }
            }

            return count;
        }

        private bool HasAssaultCapitalBuilding()
        {
            IReadOnlyList<EnemyPendingBuild> builds = _builds.Builds;
            for (int i = 0; i < builds.Count; i++)
            {
                if (builds[i].TimeLeft > 0f && builds[i].Request is ShipUnitRequest ship &&
                    Model.IsAssaultCapital(ship.Key, _profiles.Get(UnitTypeId.Ship(ship.Key)).ShipClass))
                {
                    return true;
                }
            }

            return false;
        }

        private bool TryReserveAndSpend(UnitRequest unitRequest)
        {
            FactionData factionData = unitRequest.FactionData;
            // The human purchase limits (D6): unique units (heroes, dreadnoughts) once, structures to MaxCount, other ships and squadrons by population only.
            if (!_unitLimitModel.TryReserve(unitRequest,
                    EnemyPurchaseMath.GetPurchaseCapacityLimit(_battleRules.MaxUnitCapacity)))
            {
                _recorder.PurchaseOverCapacity(unitRequest, _unitLimitModel.CurrentUnitCapacity, factionData.UnitCapacity);
                return false;
            }

            if (_wallet.TrySpend(unitRequest))
            {
                return true;
            }

            _recorder.PurchaseUnaffordable(unitRequest);
            _deployment.ReleaseUnit(unitRequest);
            return false;
        }

        private void RecalculateIncome(int level) => StationIncomeSource.Recalculate();

        private void HandleSecondStationChanged(bool built)
        {
            // StationIncomeSource recalculates the income on the same event, before this handler.
            if (built)
            {
                return;
            }
            // A lost second station takes its queued upgrade with it.
            foreach (EnemyPendingBuild upgrade in _builds.Builds.Where(build => build.Request is SecondStationLevelUnitRequest))
            {
                _deployment.ReleaseUnit(upgrade.Request);
                _wallet.Refund(upgrade.Request);
            }
            _builds.RemoveAll(request => request is SecondStationLevelUnitRequest);
        }

        /// <summary>The second station stands, the upgrade is its next level, and it stays at or below the main level.</summary>
        private bool CanUpgradeSecondStation(SecondStationLevelUnitRequest request) =>
            _secondStation.IsBuilt && request.Level == _secondStation.CurrentLevel &&
            _secondStation.CurrentLevel < Model.CurrentLevel;

        private void CancelPendingBuilds()
        {
            foreach (EnemyPendingBuild pendingBuild in _builds.Builds)
            {
                if (pendingBuild.Request is ShipUnitRequest)
                {
                    _unitLimitModel.CancelShipOrder();
                }
                _deployment.ReleaseUnit(pendingBuild.Request);
            }

            _builds.Clear();
            _deployment.ClearPurchaseFlags();
        }
    }
}
