using EmpireAtWar.Battle.Flow;
using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using EmpireAtWar.Platform.Diagnostics;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Completes the AI's finished builds: levels and research, ship landings, squadron launches and structure
    /// placement. Tracks what it built and frees the unit limits when a unit is gone.
    /// </summary>
    internal sealed class EnemyDeploymentService
    {
        private readonly EnemyFactionModel _model;
        private readonly EnemyBuildQueue _builds;
        private readonly IWallet _wallet;
        private readonly IShipSpawnPoints _shipSpawnPoints;
        private readonly IEnemyStructurePlacementService _enemyStructurePlacementService;
        private readonly IProductionAccess _productionAccess;
        private readonly ISquadronLauncher _squadronLauncher;
        private readonly IEnemySquadronCommander _squadronCommander;
        private readonly ShipFactory _shipFactory;
        private readonly MiningFacilityFactory _miningFacilityFactory;
        private readonly DefendPlatformFactory _defendPlatformFactory;
        private readonly SpaceStationFactory _stationFactory;
        private readonly FactionResearchModel _research;
        private readonly EnemyUnitLimitModel _unitLimitModel;
        private readonly ReinforcementData _reinforcementData;
        private readonly PlayerSlot _owner;
        private readonly IEnemyAiStateProvider _aiState;
        private readonly UnitCombatProfileCatalog _profiles;
        private readonly SecondStationLevelModel _secondStation;
        private readonly EnemyShipLandingPicker _landing;
        private readonly EnemyDeploymentRecorder _recorder;
        private readonly Dictionary<ShipUnitRequest, (Vector3 Position, string Tier, bool Forced, bool Emergency,
            ShipLandingFacing Facing)> _defenseLandings =
            new Dictionary<ShipUnitRequest, (Vector3, string, bool, bool, ShipLandingFacing)>();
        private readonly HashSet<long> _builtSquadrons = new HashSet<long>();
        // Placement flags each platform was bought with; read when its build completes (W50).
        private readonly Dictionary<UnitRequest, (bool AllowExtra, bool FirstOnly)> _defenseFlags =
            new Dictionary<UnitRequest, (bool, bool)>();
        private readonly HashSet<UnitRequest> _allySiegeBuilds = new HashSet<UnitRequest>();
        private readonly HashSet<IEntity> _platforms = new HashSet<IEntity>();
        private readonly ForceComposition _defenseWaveForce = new ForceComposition();
        private readonly HashSet<ShipUnitRequest> _capacityHeld = new HashSet<ShipUnitRequest>();
        // D3: while set, the ship being built lands beside a group ship fighting on its way.
        private Vector3? _dropPoint;
        /// <summary>The oldest completed unit waiting for live fleet capacity; freed slots are kept for it.</summary>
        private UnitRequest _capacityWaiter;
        /// <summary>Battle time the current hold for <see cref="_capacityWaiter"/> started.</summary>
        private float _capacityWaiterSince;
        private bool _holdReported;
        private bool _strongestFirst;

        internal EnemyDeploymentService(
            EnemyFactionModel model,
            EnemyBuildQueue builds,
            IWallet wallet,
            IShipSpawnPoints shipSpawnPoints,
            IEnemyStructurePlacementService enemyStructurePlacementService,
            IProductionAccess productionAccess,
            ISquadronLauncher squadronLauncher,
            IEnemySquadronCommander squadronCommander,
            ShipFactory shipFactory,
            MiningFacilityFactory miningFacilityFactory,
            DefendPlatformFactory defendPlatformFactory,
            SpaceStationFactory stationFactory,
            FactionResearchModel research,
            EnemyUnitLimitModel unitLimitModel,
            ReinforcementData reinforcementData,
            PlayerSlot owner,
            IEnemyAiStateProvider aiState,
            UnitCombatProfileCatalog profiles,
            SecondStationLevelModel secondStation,
            IEnemyForwardSpawnAnchors forwardAnchors)
        {
            _model = model;
            _builds = builds;
            _wallet = wallet;
            _shipSpawnPoints = shipSpawnPoints;
            _enemyStructurePlacementService = enemyStructurePlacementService;
            _productionAccess = productionAccess;
            _squadronLauncher = squadronLauncher;
            _squadronCommander = squadronCommander;
            _shipFactory = shipFactory;
            _miningFacilityFactory = miningFacilityFactory;
            _defendPlatformFactory = defendPlatformFactory;
            _stationFactory = stationFactory;
            _research = research;
            _unitLimitModel = unitLimitModel;
            _reinforcementData = reinforcementData;
            _owner = owner;
            _aiState = aiState;
            _profiles = profiles;
            _secondStation = secondStation;
            _landing = new EnemyShipLandingPicker(model, shipSpawnPoints, productionAccess, aiState, profiles,
                forwardAnchors, owner);
            _recorder = new EnemyDeploymentRecorder(owner);
        }

        /// <summary>Living squadrons the AI paid for; hangar squadrons are free and never listed.</summary>
        internal IEnumerable<long> BuiltSquadrons => _builtSquadrons;
        internal bool HasPlatformConstructing =>
            _platforms.Any(platform => platform.GetFacade<IConstructionFacade>().IsConstructing);
        private PlayerId Owner => _owner.Id;
        /// <summary>W56: the own station (main or second) stands; without it an assault capital lands only on the body.</summary>
        private bool HasOwnLivingStation => _productionAccess.ProductionHost == Owner && _productionAccess.HasHostBase;

        internal void RecordDefenseFlags(UnitRequest unitRequest, bool allowExtra, bool firstOnly) =>
            _defenseFlags[unitRequest] = (allowExtra, firstOnly);

        internal void ForgetDefenseFlags(UnitRequest unitRequest) => _defenseFlags.Remove(unitRequest);

        internal void AddAllySiegeBuild(UnitRequest unitRequest) => _allySiegeBuilds.Add(unitRequest);

        internal void ForgetAllySiegeBuild(UnitRequest unitRequest) => _allySiegeBuilds.Remove(unitRequest);

        internal void ClearPurchaseFlags()
        {
            _defenseFlags.Clear();
            _allySiegeBuilds.Clear();
        }

        internal void BeginDeploymentTick(IReadOnlyList<ShipUnitRequest> readyShips) => _landing.BeginTick(readyShips);

        /// <summary>
        /// D3: a group ship fights on its way and the group keeps going. A finished ship held off-map lands at the
        /// nearest valid spawn point beside it; without a held ship the request waits until it lapses.
        /// </summary>
        internal void DropHeldReinforcement()
        {
            UnitRequest held = null;
            foreach (EnemyPendingBuild build in _builds.Builds)
            {
                if (!build.IsReadyForDeployment || build.Request is not ShipUnitRequest)
                {
                    continue;
                }

                held = build.Request;
                break;
            }
            if (held == null || !_aiState.TryTakeReinforcementDrop(out Vector3 point))
            {
                return;
            }

            _builds.RemoveAll(request => request == held);
            _dropPoint = point;
            try
            {
                Execute(held);
            }
            finally
            {
                _dropPoint = null;
            }
        }

        // Small hulls land first: they fit more points, and each one widens the fog vision for the next.
        internal int CompareHullSize(UnitRequest left, UnitRequest right) =>
            _shipSpawnPoints.GetHullRadius(((ShipUnitRequest)left).Key)
                .CompareTo(_shipSpawnPoints.GetHullRadius(((ShipUnitRequest)right).Key));

        // After the opening the strongest held ship lands first: the dearest, then the smaller hull.
        internal int CompareStrength(UnitRequest left, UnitRequest right)
        {
            int price = right.FactionData.Price.CompareTo(left.FactionData.Price);
            return price != 0 || left is not ShipUnitRequest || right is not ShipUnitRequest
                ? price
                : CompareHullSize(left, right);
        }

        /// <summary>This tick's landing order: strongest first after the opening, smallest first in the opening and a defense.</summary>
        internal void SetLandingOrder(bool strongestFirst) => _strongestFirst = strongestFirst;

        /// <summary>
        /// Lands a defense wave as one decision; units over <paramref name="maxSpawns"/> land on the next ticks through
        /// <see cref="Execute"/>, which searches the same defense landing points.
        /// </summary>
        internal void DeployDefenseWave(IReadOnlyList<UnitRequest> wave, int maxSpawns)
        {
            int spawns = 0;
            if (!_productionAccess.CanProduce || !_aiState.TryGetReinforcementRally(out Vector3 rally, out bool defense) ||
                !defense)
            {
                foreach (UnitRequest request in wave)
                {
                    ExecuteWithinBudget(request, maxSpawns, ref spawns);
                }

                return;
            }

            PlayerId home = GetDeploymentHost();
            _landing.FillDefenseThreats();
            ShipLandingFacing facing = ShipLandingFacing.HostilesOr(rally);
            int squadronCount = 0;
            bool anyPastHoldLimit = false;
            try
            {
                foreach (UnitRequest request in wave)
                {
                    if (request is not ShipUnitRequest ship)
                    {
                        squadronCount++;
                        continue;
                    }
                    // A reserve ship with no live capacity waits; it searches no landing point meanwhile.
                    if (!CanDeployByCapacity(ship, true))
                    {
                        _capacityHeld.Add(ship);
                        continue;
                    }

                    float heldSeconds = _builds.GetDeploymentBlockedSeconds(ship);
                    anyPastHoldLimit |= heldSeconds >= EnemyDeploymentRules.MAX_DEPLOYMENT_HOLD_SECONDS;
                    bool found = _landing.TryFindShipSpawnPosition(home, ship.Key, hasRally: true, defendHome: true, rally,
                        heldSeconds, facing, out Vector3 position, out string tier,
                        out bool forced, out bool emergency);
                    if (!found)
                    {
                        _recorder.DefenseLandingBlocked(ship, rally, tier, heldSeconds);
                        continue;
                    }

                    _shipSpawnPoints.ReserveDefenseLanding(ship, home, ship.Key, position, facing);
                    _defenseLandings.Add(ship, (position, tier, forced, emergency, facing));
                }

                _defenseWaveForce.Clear();
                foreach (ShipUnitRequest landing in _defenseLandings.Keys)
                {
                    _defenseWaveForce.AddNew(_profiles.Get(UnitTypeId.Ship(landing.Key)), true);
                }

                float rating = _aiState.RateStationDefenseWith(_defenseWaveForce);
                bool canDeploy = EnemyDeploymentRules.CanDeployDefenseWave(_defenseLandings.Count, squadronCount,
                    anyPastHoldLimit, rating, _aiState.IsStationCritical);
                if (!canDeploy && _defenseLandings.Count > 0)
                {
                    _recorder.DefenseWaveHeld(_defenseLandings.Count, rating, _aiState.IsStationCritical,
                        _aiState.StationCriticalFields);
                }

                foreach (UnitRequest request in wave)
                {
                    if (request is ShipUnitRequest held && _capacityHeld.Contains(held))
                    {
                        _builds.HoldForCapacity(held, EnemyDeploymentRules.DEPLOYMENT_RETRY_INTERVAL);
                    }
                    else if (request is ShipUnitRequest ship && (!canDeploy || !_defenseLandings.ContainsKey(ship)))
                    {
                        _builds.RetryShipDeployment(ship, EnemyDeploymentRules.DEPLOYMENT_RETRY_INTERVAL);
                    }
                    else if (request is SquadronUnitRequest squadron && !canDeploy)
                    {
                        _builds.RetrySquadronDeployment(squadron, EnemyDeploymentRules.DEPLOYMENT_RETRY_INTERVAL);
                    }
                    else
                    {
                        ExecuteWithinBudget(request, maxSpawns, ref spawns);
                    }
                }
            }
            finally
            {
                foreach (ShipUnitRequest ship in _defenseLandings.Keys)
                {
                    _shipSpawnPoints.ReleaseDefenseLanding(ship);
                }

                _defenseLandings.Clear();
                _capacityHeld.Clear();
            }
        }

        private void ExecuteWithinBudget(UnitRequest request, int maxSpawns, ref int spawns)
        {
            if (spawns >= maxSpawns)
            {
                _builds.ReleaseNextTick(request);
                return;
            }
            // As in EnemyBuildQueue.Advance: a unit that could not land is queued again and spawned nothing.
            int queued = _builds.Count;
            Execute(request);
            if (_builds.Count <= queued) spawns++;
        }

        /// <summary>Counts a restored unit against the limits again and frees its slot when it is gone.</summary>
        internal void AdoptShip(IEntity ship, ShipUnitRequest unitRequest)
        {
            AdoptReservation(unitRequest);
            Track(ship, unitRequest);
        }

        internal void AdoptSquadron(ISquadronFacade squadron, SquadronUnitRequest unitRequest)
        {
            AdoptReservation(unitRequest);
            Track(squadron, unitRequest);
        }

        internal void AdoptMiningFacility(IEntity facility, MiningFacilityUnitRequest unitRequest)
        {
            AdoptReservation(unitRequest);
            Track(facility, unitRequest);
        }

        internal void AdoptDefendPlatform(IEntity platform, DefendPlatformUnitRequest unitRequest)
        {
            AdoptReservation(unitRequest);
            Track(platform, unitRequest);
        }

        internal void AdoptSecondStation(IEntity station, SecondStationUnitRequest unitRequest)
        {
            // A living second station in an older save establishes at least one completed build.
            if (_model.AdditionalStationsBuilt == 0)
            {
                _model.AdditionalStationsBuilt = 1;
            }

            AdoptReservation(unitRequest);
            Track(station, unitRequest);
        }

        internal void AdoptReservation(UnitRequest unitRequest) => _unitLimitModel.Adopt(unitRequest);

        internal void ReleaseUnit(UnitRequest unitRequest)
        {
            // A refunded or cancelled waiter no longer holds freed capacity.
            if (_capacityWaiter == unitRequest)
            {
                _capacityWaiter = null;
            }

            // A refunded or cancelled platform frees the spot it held.
            _enemyStructurePlacementService.TryReleasePlatformSpot(unitRequest, out _, out _);
            _builds.ForgetPurchase(unitRequest);
            _unitLimitModel.Release(unitRequest);
        }

        internal void Execute(UnitRequest unitRequest)
        {
            if (unitRequest is SecondStationLevelUnitRequest secondLevel &&
                (!_secondStation.IsBuilt || secondLevel.Level != _secondStation.CurrentLevel) ||
                unitRequest is SecondStationUnitRequest && _model.AdditionalStationsBuilt > 0 ||
                (unitRequest is LevelUnitRequest
                    ? !_productionAccess.HasHostBase
                    : !_productionAccess.CanProduce && _productionAccess.ProductionHost != Owner &&
                      unitRequest is not SecondStationUnitRequest))
            {
                if (unitRequest is ShipUnitRequest)
                {
                    _unitLimitModel.CancelShipOrder();
                }

                _defenseFlags.Remove(unitRequest);
                ReleaseUnit(unitRequest);
                _wallet.Refund(unitRequest);
                return;
            }
            // Queued reinforcements still arrive after the station falls so the fleet victory can resolve.
            try
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                using (BattleProfilerMarkers.EnemyBuild.Auto())
#endif
                {
                    Build(unitRequest);
                }
            }
            catch (Exception exception)
            {
                if (unitRequest is ShipUnitRequest)
                {
                    _unitLimitModel.CancelShipOrder();
                }
                _defenseFlags.Remove(unitRequest);
                ReleaseUnit(unitRequest);
                _wallet.Refund(unitRequest);
                Debug.LogError(
                    $"[EnemyAI:Production] Build failed for " +
                    $"{unitRequest.GetType().Name} ({unitRequest.Id}). " +
                    $"Purchase refunded.\n{exception}");
            }
        }

        private PlayerId GetDeploymentHost() =>
            !_productionAccess.HasHostBase && _productionAccess.TryGetProductionBase(out var productionBase)
                ? productionBase.Owner : _productionAccess.ProductionHost;

        private void Build(UnitRequest unitRequest)
        {
            bool completed = unitRequest switch
            {
                LevelUnitRequest level => CompleteLevel(level),
                ResearchUnitRequest research => CompleteResearch(research),
                SecondStationLevelUnitRequest secondLevel => CompleteSecondStationLevel(secondLevel),
                ShipUnitRequest ship => DeployShip(ship),
                SquadronUnitRequest squadron => LaunchSquadron(squadron),
                SecondStationUnitRequest station => PlaceSecondStation(station),
                MiningFacilityUnitRequest miner => PlaceMiningFacility(miner),
                DefendPlatformUnitRequest platform => PlaceDefendPlatform(platform),
                _ => true
            };
            if (completed)
            {
                _recorder.BuildCompleted(unitRequest);
            }
        }

        private bool CompleteLevel(LevelUnitRequest request)
        {
            _model.CompleteLevelUpgrade();
            ReleaseUnit(request);
            return true;
        }

        private bool CompleteResearch(ResearchUnitRequest request)
        {
            _research.Complete(request.Key);
            ReleaseUnit(request);
            return true;
        }

        private bool CompleteSecondStationLevel(SecondStationLevelUnitRequest request)
        {
            _secondStation.CompleteLevelUpgrade();
            ReleaseUnit(request);
            return true;
        }

        private bool DeployShip(ShipUnitRequest ship)
        {
            EnemyShipRally rally = ReadReinforcementRally();
            if (!CanDeployByCapacity(ship, rally.DefendHome))
            {
                _builds.HoldForCapacity(ship, EnemyDeploymentRules.DEPLOYMENT_RETRY_INTERVAL);
                return false;
            }

            rally = AimRally(rally);
            float heldSeconds = _builds.GetDeploymentBlockedSeconds(ship);
            bool bodyOnlyCapital = !rally.DefendHome && !HasOwnLivingStation && _landing.IsAssaultCapital(ship);
            EnemyShipLanding landing = ChooseLanding(ship, rally, bodyOnlyCapital, heldSeconds);
            if (landing.WaitsForBody && GivesUpBodyWait(heldSeconds))
            {
                RefundBodyOnlyCapital(ship, heldSeconds);
                return false;
            }
            if (!landing.Found)
            {
                HoldBlockedShip(ship, rally, landing, heldSeconds);
                return false;
            }

            // The heading the landing point's hull test used: a flank faces its enemy, a rally landing the fight or its rally.
            // Resolved for the landing host, the player the point search tested for.
            Quaternion rotation = _shipSpawnPoints.GetLandingRotation(rally.Home, landing.Position, landing.Facing,
                out Vector3? faceAt);
            _recorder.ShipLanded(ship, rally, landing, heldSeconds, _dropPoint.HasValue,
                _builds.GetSecondsSincePurchase(ship), _strongestFirst, rotation, faceAt);
            _builds.ClearDeploymentBlock(ship);
            _builds.ForgetPurchase(ship);
            Track(_shipFactory.Create(Owner, ship.Key, landing.Position, rotation), ship);
            _landing.RecordLanded(landing.Position);
            return true;
        }

        private EnemyShipRally ReadReinforcementRally()
        {
            bool hasRally = _aiState.TryGetReinforcementRally(out Vector3 point, out bool defendHome);
            if (defendHome && !_productionAccess.CanProduce)
            {
                hasRally = false;
                defendHome = false;
            }
            return new EnemyShipRally { Point = point, HasRally = hasRally, DefendHome = defendHome };
        }

        private EnemyShipRally AimRally(EnemyShipRally rally)
        {
            if (_dropPoint is Vector3 drop)
            {
                rally.Point = drop;
                rally.HasRally = true;
                rally.DefendHome = false;
                rally.HasDropPoint = true;
            }
            else if (!rally.DefendHome && _aiState.TryGetPlannedWave(out Vector3 wave))
            {
                rally.Point = wave;
                rally.HasRally = true;
                rally.PlannedWave = true;
            }
            rally.Home = GetDeploymentHost();
            if (!rally.DefendHome && !rally.HasDropPoint && !rally.PlannedWave && _productionAccess.CanProduce &&
                _aiState.TryGetAllyDefenseLanding(out PlayerId allyHost, out Vector3 allyStation))
            {
                rally.Home = allyHost;
                rally.Point = allyStation;
                rally.HasRally = true;
                rally.DefendHome = true;
                rally.AllyDefenseLanding = true;
            }
            return rally;
        }

        private EnemyShipLanding ChooseLanding(ShipUnitRequest ship, EnemyShipRally rally, bool bodyOnlyCapital,
            float heldSeconds)
        {
            if (_defenseLandings.Remove(ship, out var reserved))
            {
                _shipSpawnPoints.ReleaseDefenseLanding(ship);
                return new EnemyShipLanding(true, reserved.Position, reserved.Tier, "rear", reserved.Forced,
                    reserved.Emergency, reserved.Facing);
            }
            return _landing.Choose(ship, rally, bodyOnlyCapital, heldSeconds);
        }

        private bool GivesUpBodyWait(float heldSeconds) =>
            heldSeconds >= EnemyDeploymentRules.DEPLOYMENT_EMERGENCY_SECONDS || !_productionAccess.CanProduce;

        private void RefundBodyOnlyCapital(ShipUnitRequest ship, float heldSeconds)
        {
            _recorder.CapitalRefunded(ship, heldSeconds);
            _builds.ClearDeploymentBlock(ship);
            _unitLimitModel.CancelShipOrder();
            ReleaseUnit(ship);
            _wallet.Refund(ship);
        }

        private void HoldBlockedShip(ShipUnitRequest ship, EnemyShipRally rally, EnemyShipLanding landing,
            float heldSeconds)
        {
            if (!_productionAccess.CanProduce)
            {
                throw new InvalidOperationException(
                    $"No open enemy spawn position is available near a held relay or home for {ship.Key}.");
            }
            _recorder.LandingBlocked(ship, rally, landing, heldSeconds);
            _builds.RetryShipDeployment(ship, EnemyDeploymentRules.DEPLOYMENT_RETRY_INTERVAL);
        }

        private bool LaunchSquadron(SquadronUnitRequest request)
        {
            if (!CanDeployByCapacity(request, false))
            {
                _builds.HoldForCapacity(request, EnemyDeploymentRules.DEPLOYMENT_RETRY_INTERVAL);
                return false;
            }
            if (!_squadronLauncher.TryLaunchFromStation(Owner, request.Key, out ISquadronFacade squadron))
            {
                ReleaseUnit(request);
                _wallet.Refund(request);
                if (DiagnosticsSwitches.DetailedConsoleLogs)
                {
                    Debug.Log(
                        $"[EnemyAI:Production] {request.Id} not launched: " +
                        "no living station. Purchase refunded.");
                }
                return false;
            }

            _recorder.SquadronLaunched(request);
            Track(squadron, request);
            return true;
        }

        private bool PlaceSecondStation(SecondStationUnitRequest request)
        {
            if (!_enemyStructurePlacementService.TryGetSecondStationPosition(out Vector3 position))
            {
                _enemyStructurePlacementService.RecordDeferred(request.Id, 0f);
                _builds.RetryStructurePlacement(request, EnemyDeploymentRules.STATION_PLACEMENT_RETRY_SECONDS);
                return false;
            }
            Track(_stationFactory.CreateSecond(Owner, _owner.Faction, position), request);
            _model.AdditionalStationsBuilt++;
            _enemyStructurePlacementService.RecordPlacement(request.Id, position);
            return true;
        }

        private bool PlaceMiningFacility(MiningFacilityUnitRequest request)
        {
            if (!TryGetStructurePosition(request, out Vector3 position))
            {
                return false;
            }
            Track(_miningFacilityFactory.Create(Owner, request.Key, position), request);
            return true;
        }

        private bool PlaceDefendPlatform(DefendPlatformUnitRequest request)
        {
            if (!TryGetStructurePosition(request, out Vector3 position))
            {
                return false;
            }
            _defenseFlags.Remove(request);
            Track(_defendPlatformFactory.Create(Owner, request.Key, position), request);
            return true;
        }

        /// <summary>
        /// A reserve unit lands only into live fleet capacity. Freed capacity is kept for the unit that waits for it: in
        /// the opening the oldest one (an Executor after the next losses); after the opening the strongest held ship, for
        /// at most <see cref="EnemyDeploymentRules.STRONGEST_SHIP_HOLD_SECONDS"/>, then the next fitting ship lands and
        /// the hold starts again. Others land meanwhile only when both fit. A station defense (and after the opening a
        /// fleet emergency) skips the wait, never the cap. A flagship's hold (<see cref="EnemyDeploymentRules.IsFlagshipHold"/>)
        /// has no expiry and no emergency skip. G4: outside a station defense or a losing fight only the field share of the
        /// cap is fielded; a flagship may use the room above it.
        /// </summary>
        private bool CanDeployByCapacity(UnitRequest request, bool defendHome)
        {
            int max = EnemyFieldCapacityRule.GetFieldCapacity(_reinforcementData.MaxUnitCapacity,
                request.FactionData.UnitCapacity, defendHome || _aiState.IsFightingUnequal);
            int live = _unitLimitModel.DeployedUnitCapacity;
            int capacity = request.FactionData.UnitCapacity;
            float now = BattleClock.CurrentElapsed;
            if (live + capacity > max)
            {
                if (_capacityWaiter == null ||
                    _strongestFirst && request != _capacityWaiter && CompareStrength(request, _capacityWaiter) < 0)
                {
                    _capacityWaiter = request;
                    _capacityWaiterSince = now;
                    _holdReported = false;
                }

                return false;
            }
            if (_capacityWaiter == request)
            {
                _capacityWaiter = null;
                return true;
            }
            if (_capacityWaiter == null || defendHome ||
                live + capacity + _capacityWaiter.FactionData.UnitCapacity <= max)
            {
                return true;
            }
            if (!_strongestFirst)
            {
                return false;
            }
            // The hold for the strongest ship is bounded: after it the next fitting ship lands and the hold restarts.
            // Run G: a flagship's hold is neither skipped by a fleet emergency nor expires; only defending the home
            // station (above; a critical station is always defended) lands past it.
            int waiterCapacity = _capacityWaiter.FactionData.UnitCapacity;
            bool flagshipHold = EnemyDeploymentRules.IsFlagshipHold(waiterCapacity, _reinforcementData.MaxUnitCapacity);
            if (!flagshipHold && _aiState.TryGetFleetEmergency(out _, out _))
            {
                return true;
            }
            if (!flagshipHold &&
                (now < _capacityWaiterSince || now - _capacityWaiterSince >= EnemyDeploymentRules.STRONGEST_SHIP_HOLD_SECONDS))
            {
                _capacityWaiterSince = now;
                _holdReported = false;
                return true;
            }
            if (!_holdReported)
            {
                int waiterMax = EnemyFieldCapacityRule.GetFieldCapacity(_reinforcementData.MaxUnitCapacity,
                    waiterCapacity, _aiState.IsFightingUnequal);
                _recorder.LandingHeldForStronger(request, _capacityWaiter, max - live, now - _capacityWaiterSince,
                    flagshipHold, Math.Max(0, live + waiterCapacity - waiterMax));
                _holdReported = true;
            }

            return false;
        }

        private void Track(IEntity ship, ShipUnitRequest unitRequest)
        {
            _unitLimitModel.MarkDeployed(unitRequest);
            ship.GetFacade<IUnitDestroyedFacade>().Destroyed += () => ReleaseUnit(unitRequest);
        }

        private void Track(ISquadronFacade squadron, SquadronUnitRequest unitRequest)
        {
            long squadronId = squadron.EntityId;
            Action handler = null;
            handler = () =>
            {
                squadron.Released -= handler;
                _builtSquadrons.Remove(squadronId);
                ReleaseUnit(unitRequest);
            };
            squadron.Released += handler;
            _unitLimitModel.MarkDeployed(unitRequest);
            _builtSquadrons.Add(squadronId);
            _squadronCommander.Command(squadron, unitRequest.Key);
        }

        private void Track(IEntity facility, MiningFacilityUnitRequest unitRequest) =>
            facility.GetFacade<IUnitDestroyedFacade>().Destroyed += () =>
            {
                _enemyStructurePlacementService.RecordDestroyedPosition(
                    facility.GetFacade<IEntityTransformFacade>().Transform.position);
                ReleaseUnit(unitRequest);
            };

        private void Track(IEntity station, SecondStationUnitRequest unitRequest) =>
            station.GetFacade<IUnitDestroyedFacade>().Destroyed += () =>
            {
                _enemyStructurePlacementService.RecordDestroyedPosition(
                    station.GetFacade<IEntityTransformFacade>().Transform.position);
                ReleaseUnit(unitRequest);
            };

        private void Track(IEntity platform, DefendPlatformUnitRequest unitRequest)
        {
            _platforms.Add(platform);
            platform.GetFacade<IUnitDestroyedFacade>().Destroyed += () =>
            {
                _platforms.Remove(platform);
                _enemyStructurePlacementService.RecordDestroyedPosition(
                    platform.GetFacade<IEntityTransformFacade>().Transform.position);
                ReleaseUnit(unitRequest);
            };
        }

        /// <summary>
        /// Places a finished structure at <see cref="TryFindStructurePosition"/>. No point → the paid build stays queued,
        /// keeps its held spot and retries (W69).
        /// </summary>
        private bool TryGetStructurePosition(UnitRequest request, out Vector3 position)
        {
            // The platform's own held spot must not count against itself; it is held again while it waits.
            bool held = _enemyStructurePlacementService.TryReleasePlatformSpot(request, out Vector3 heldAt,
                out bool heldRepair);
            // A paid platform with no spot at its own place goes to the next place the rules allow (W69 retry otherwise).
            if (TryFindStructurePosition(request, true, out position) ||
                request is DefendPlatformUnitRequest && _enemyStructurePlacementService.TryGetPaidPlatformPosition(
                    EnemyPlatformTier.IsBig(request.FactionData), out position))
            {
                _enemyStructurePlacementService.RecordPlacement(request.Id, position);
                return true;
            }

            if (!_productionAccess.CanProduce)
            {
                // No team base: nothing places it, and a held build would keep a defeated faction alive.
                _enemyStructurePlacementService.RecordDeferred(request.Id, request.FactionData.Price);
                _defenseFlags.Remove(request);
                ReleaseUnit(request);
                _wallet.Refund(request);
                return false;
            }

            if (held)
            {
                _enemyStructurePlacementService.HoldPlatformSpot(request, heldAt, heldRepair);
            }

            _enemyStructurePlacementService.RecordDeferred(request.Id, 0f);
            _builds.RetryStructurePlacement(request, EnemyDeploymentRules.STRUCTURE_PLACEMENT_RETRY_SECONDS);
            return false;
        }

        /// <summary>
        /// A paid platform holds the spot its placement would take now (<see cref="TryFindStructurePosition"/>), so later
        /// purchases count it; nothing is held when no spot is free.
        /// </summary>
        internal void HoldPlatformSpot(UnitRequest request)
        {
            if (request is DefendPlatformUnitRequest platform && TryFindStructurePosition(request, false, out Vector3 position))
            {
                _enemyStructurePlacementService.HoldPlatformSpot(request, position,
                    EnemyRepairPlatformRule.IsRepairPlatform(platform.Key));
            }
        }

        /// <summary>
        /// The structure's point: an ally-siege platform behind the besieged allied station (once the siege is over it is
        /// placed as an ordinary platform), a repair platform beside an uncovered armed platform, another platform with
        /// the flags it was bought with (a restored build: extra platforms allowed, as before W50), a miner the structure
        /// search. <paramref name="placing"/> consumes the ally-siege mark.
        /// </summary>
        private bool TryFindStructurePosition(UnitRequest request, bool placing, out Vector3 position)
        {
            if (request is DefendPlatformUnitRequest siegePlatform &&
                (placing ? _allySiegeBuilds.Remove(request) : _allySiegeBuilds.Contains(request)) &&
                _enemyStructurePlacementService.TryGetAllySiegePlatformPosition(
                    EnemyRepairPlatformRule.IsRepairPlatform(siegePlatform.Key), out position))
            {
                return true;
            }

            if (request is DefendPlatformUnitRequest platform && EnemyRepairPlatformRule.IsRepairPlatform(platform.Key))
            {
                return _enemyStructurePlacementService.TryGetRepairPlatformPosition(out position);
            }

            if (request is DefendPlatformUnitRequest)
            {
                (bool allowExtra, bool firstOnly) = _defenseFlags.TryGetValue(request, out var flags) ? flags : (true, false);
                return _enemyStructurePlacementService.TryGetDefensePosition(allowExtra, firstOnly,
                    EnemyPlatformTier.IsBig(request.FactionData), out position);
            }

            return _enemyStructurePlacementService.TryGetPosition(out position);
        }
    }
}
