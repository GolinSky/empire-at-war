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
        private readonly IEnemyForwardSpawnAnchors _forwardAnchors;
        private readonly PlacementThreatSnapshot _defenseDeploymentThreats = new PlacementThreatSnapshot();
        private readonly Dictionary<ShipUnitRequest, (Vector3 Position, string Tier, bool Forced, bool Emergency)> _defenseLandings =
            new Dictionary<ShipUnitRequest, (Vector3, string, bool, bool)>();
        private readonly HashSet<long> _builtSquadrons = new HashSet<long>();
        // Placement flags each platform was bought with; read when its build completes (W50).
        private readonly Dictionary<UnitRequest, (bool AllowExtra, bool FirstOnly)> _defenseFlags =
            new Dictionary<UnitRequest, (bool, bool)>();
        private readonly HashSet<UnitRequest> _allySiegeBuilds = new HashSet<UnitRequest>();
        private readonly HashSet<IEntity> _platforms = new HashSet<IEntity>();
        private readonly List<ForwardSpawnAnchor> _anchors = new List<ForwardSpawnAnchor>();
        private readonly List<Vector3> _anchorPositions = new List<Vector3>();
        private readonly List<Vector3> _flankFighters = new List<Vector3>();
        private int _waveShips;
        private Vector3? _flankWavePoint;
        private Vector3 _flankEnemyCenter;
        private readonly ForceComposition _flankWaveForce = new ForceComposition();
        private readonly ForceComposition _defenseWaveForce = new ForceComposition();
        // Ships placed this tick are anchors for the next ship before the world snapshot sees them.
        private readonly List<Vector3> _landedShips = new List<Vector3>();
        private readonly HashSet<ShipUnitRequest> _capacityHeld = new HashSet<ShipUnitRequest>();
        // D3: while set, the ship being built lands beside a group ship fighting on its way.
        private Vector3? _dropPoint;
        private int _capitalRefundsSinceReport;
        /// <summary>The oldest completed unit waiting for live fleet capacity; freed slots are kept for it.</summary>
        private UnitRequest _capacityWaiter;
        private float _nextCapitalRefundReport = float.NegativeInfinity;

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
            _forwardAnchors = forwardAnchors;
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

        /// <summary>
        /// Starts a deployment tick: no ship landed yet and no flank point chosen; <paramref name="readyShips"/> may land
        /// in it and make up this tick's flank wave (<see cref="TryFlankWave"/>).
        /// </summary>
        internal void BeginDeploymentTick(IReadOnlyList<ShipUnitRequest> readyShips)
        {
            _landedShips.Clear();
            _waveShips = readyShips.Count;
            _flankWaveForce.Clear();
            for (int i = 0; i < readyShips.Count; i++)
            {
                _flankWaveForce.AddNew(_profiles.Get(UnitTypeId.Ship(readyShips[i].Key)), true);
            }

            _flankWavePoint = null;
        }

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

        internal void DeployDefenseWave(IReadOnlyList<UnitRequest> wave)
        {
            if (!_productionAccess.CanProduce || !_aiState.TryGetReinforcementRally(out Vector3 rally, out bool defense) ||
                !defense)
            {
                foreach (UnitRequest request in wave)
                {
                    Execute(request);
                }

                return;
            }

            PlayerId home = GetDeploymentHost();
            _aiState.FillDefenseDeploymentThreats(_defenseDeploymentThreats);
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
                    bool found = TryFindShipSpawnPosition(home, ship.Key, hasRally: true, defendHome: true, rally,
                        heldSeconds, out Vector3 position, out string tier,
                        out bool forced, out bool emergency);
                    if (!found)
                    {
                        EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "deploymentBlocked",
                            FormattableString.Invariant(
                                $"unit={ship.Id};homeDefense=True;rally={rally};tier={tier};heldSeconds={heldSeconds:F1}"));
                        continue;
                    }

                    _shipSpawnPoints.ReserveDefenseLanding(ship, home, ship.Key, position);
                    _defenseLandings.Add(ship, (position, tier, forced, emergency));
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
                    EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "defenseWaveHeld", FormattableString.Invariant(
                        $"ships={_defenseLandings.Count};rating={rating:F2};critical={_aiState.IsStationCritical}"));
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
                        Execute(request);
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

        private bool TryFindShipSpawnPosition(
            PlayerId home,
            ShipType shipType,
            bool hasRally,
            bool defendHome,
            Vector3 rally,
            float heldSeconds,
            out Vector3 position,
            out string tier,
            out bool forced,
            out bool emergency)
        {
            // Rear mode only for a defended station or one under pressure; otherwise the forward search ran first.
            bool useRearAnchor = hasRally && defendHome;
            Vector3 anchor = rally;
            forced = false;
            emergency = false;

            if (heldSeconds >= EnemyDeploymentRules.DEPLOYMENT_EMERGENCY_SECONDS && _productionAccess.CanProduce)
            {
                tier = "D";
                forced = true;
                emergency = true;
                if (TryTierDSpawn(home, shipType, out position))
                {
                    return true;
                }
                // No clear point anywhere on the map: retry next second rather than spawn into a hull or the enemy.
                tier = "E";
                forced = false;
                emergency = false;
                return false;
            }

            // Tier A: full safety filter (rear ring search with IsSafe + CanSpawnShip, or normal rally/default).
            tier = "A";
            // User 2026-12-07: anchors and line ships land in front of the besieged station, between it and the
            // attackers; carriers, artillery and other weak ships land behind it, beside a repair source if one stands.
            if (useRearAnchor)
            {
                bool backLine = IsBackLine(shipType);
                if (!backLine && _shipSpawnPoints.TryGetFrontDefenseSpawnPosition(home, shipType, anchor,
                        _defenseDeploymentThreats, out position))
                {
                    tier = "A-front";
                    return true;
                }
                if (backLine && _shipSpawnPoints.TryGetRepairCoverSpawnPosition(home, shipType, anchor,
                        _defenseDeploymentThreats, out position))
                {
                    tier = "A-repair";
                    return true;
                }
            }
            bool found = useRearAnchor
                ? _shipSpawnPoints.TryGetRearSpawnPosition(home, shipType, anchor, _defenseDeploymentThreats,
                    requireThreatSafety: true, out position)
                : hasRally
                    ? _shipSpawnPoints.TryGetSpawnPositionNear(home, shipType, rally, out position)
                    : TryTierDSpawn(home, shipType, out position);
            if (found)
            {
                return true;
            }

            // Tier B (after 4 s): ignore remembered threats, keep CanSpawnShip clearance on rear rings.
            if (heldSeconds >= EnemyDeploymentRules.DEPLOYMENT_TIER_B_SECONDS && useRearAnchor)
            {
                tier = "B";
                if (_shipSpawnPoints.TryGetRearSpawnPosition(home, shipType, anchor, _defenseDeploymentThreats,
                        requireThreatSafety: false, out position))
                {
                    return true;
                }
            }

            // Tier C (after 8 s): station-defense rule on the widest ring (or rally/default fallback).
            if (heldSeconds >= EnemyDeploymentRules.MAX_DEPLOYMENT_HOLD_SECONDS && _productionAccess.CanProduce)
            {
                tier = "C";
                forced = true;
                found = useRearAnchor
                    ? _shipSpawnPoints.TryGetWideDefenseSpawnPosition(home, shipType, anchor,
                        _defenseDeploymentThreats, out position)
                    : hasRally && _shipSpawnPoints.TryGetSpawnPositionNear(home, shipType, rally, out position) ||
                      TryTierDSpawn(home, shipType, out position);
                if (found)
                {
                    return true;
                }
            }

            // Tier D (after 12 s): station -> home zone -> any held zone -> random fallback.
            if (heldSeconds >= EnemyDeploymentRules.DEPLOYMENT_TIER_D_SECONDS && _productionAccess.CanProduce)
            {
                tier = "D";
                forced = true;
                if (TryTierDSpawn(home, shipType, out position))
                {
                    return true;
                }
            }

            position = default;
            forced = false;
            return false;
        }

        /// <summary>
        /// Forward mode: beside the spawn beacon, wings, ships or structures nearest the ship's task. A planned attack
        /// wave (W68) uses <see cref="IEnemyForwardSpawnAnchors.CollectPlannedWave"/>: the human spawn rule, no escort filter.
        /// </summary>
        private bool TryForwardSpawn(PlayerId home, ShipUnitRequest ship, Vector3 task, bool plannedWave,
            out Vector3 position, out string anchor)
        {
            position = default;
            anchor = "none";
            if (!plannedWave && TryFlankWave(home, ship, task, out position))
            {
                anchor = "flank";
                return true;
            }
            Vector3 awayFrom;
            bool collected = plannedWave
                ? _forwardAnchors.CollectPlannedWave(task, _landedShips, _anchors, out awayFrom)
                : _forwardAnchors.Collect(task, _landedShips, IsAssaultCapital(ship), _anchors, out awayFrom);
            if (!collected)
            {
                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "spawnAttempt",
                    $"unit={ship.Id};units=0;points=0;notOpen=0;notClear=0;found=False");
                return false;
            }
            _anchorPositions.Clear();
            foreach (ForwardSpawnAnchor candidate in _anchors)
            {
                _anchorPositions.Add(candidate.Position);
            }

            bool found = _shipSpawnPoints.TryGetSpawnPositionNearUnits(home, ship.Key, _anchorPositions, awayFrom,
                out position, out ForwardSpawnAttempt attempt);
            if (found)
            {
                anchor = _anchors[attempt.UnitIndex].Kind;
            }

            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "spawnAttempt",
                $"unit={ship.Id};units={_anchors.Count};points={attempt.Points};notOpen={attempt.NotOpen};notClear={attempt.NotClear};found={found};anchor={anchor}");
            return found;
        }


        /// <summary>
        /// Flank landing (user 2026-12-07): with the team fighting near the task, new ships land on the enemy's side at
        /// the fighters' range. A flank is a small armada, not one ship behind the enemy: only a wave of
        /// at least <see cref="EnemyDeploymentRules.FLANK_MIN_WAVE"/> ships landing this tick that the hostiles there need
        /// <see cref="EnemyDeploymentRules.FLANK_HOLD_SECONDS"/> to destroy flanks, only while the local fight is not
        /// lost (battle 20261207_125225: losing Rebels lost 10 of 16 single flank landings within 60 s), and every later
        /// ship of the wave lands beside the first one's flank point.
        /// </summary>
        private bool TryFlankWave(PlayerId home, ShipUnitRequest ship, Vector3 task, out Vector3 position)
        {
            position = default;
            if (_waveShips < EnemyDeploymentRules.FLANK_MIN_WAVE || _aiState.IsLocalFightLost)
            {
                return false;
            }

            bool found;
            if (_flankWavePoint is Vector3 first)
            {
                _anchorPositions.Clear();
                _anchorPositions.Add(first);
                found = _shipSpawnPoints.TryGetSpawnPositionNearUnits(home, ship.Key, _anchorPositions,
                    _flankEnemyCenter, out position, out _);
            }
            else
            {
                if (!_forwardAnchors.CollectFlank(task, _flankFighters, out _flankEnemyCenter))
                {
                    return false;
                }
                // User 2026-12-07: the wave is sized against the fleet it flanks, not by a fixed count: it must
                // outlast the known hostiles there for FLANK_HOLD_SECONDS while the front engages them.
                float hold = _aiState.GetFlankWaveHoldSeconds(_flankWaveForce, _flankEnemyCenter);
                if (hold < EnemyDeploymentRules.FLANK_HOLD_SECONDS)
                {
                    _waveShips = 0;
                    EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "flankRejected", FormattableString.Invariant(
                        $"wave={_flankWaveForce.UnitCount};holdSeconds={hold:F1};enemyAt=({_flankEnemyCenter.x:F0} {_flankEnemyCenter.z:F0})"));
                    return false;
                }
                found = _shipSpawnPoints.TryGetFlankSpawnPosition(home, ship.Key, _flankFighters, _flankEnemyCenter,
                    out position);
                if (found)
                {
                    _flankWavePoint = position;
                }
            }
            if (!found)
            {
                return false;
            }

            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "spawnAttempt", FormattableString.Invariant(
                $"unit={ship.Id};units={_flankFighters.Count};wave={_waveShips};found=True;anchor=flank;enemyAt=({_flankEnemyCenter.x:F0} {_flankEnemyCenter.z:F0})"));
            return true;
        }

        private const UnitRole BACK_LINE_ROLES = UnitRole.Carrier | UnitRole.Artillery | UnitRole.Fragile | UnitRole.Support;

        /// <summary>Carriers, artillery, fragile and support ships fight from behind a defended station.</summary>
        private bool IsBackLine(ShipType shipType) =>
            (_profiles.Get(UnitTypeId.Ship(shipType)).Roles & BACK_LINE_ROLES) != 0;

        // Assault capitals unlock at level 4; the class is read only for those.
        private bool IsAssaultCapital(ShipUnitRequest ship) => ship.FactionData.AvailableLevel >= 4 &&
            _model.IsAssaultCapital(ship.Key, _profiles.Get(UnitTypeId.Ship(ship.Key)).ShipClass);

        private bool TryTierDSpawn(PlayerId home, ShipType shipType, out Vector3 position) =>
            _shipSpawnPoints.TryGetStationSpawnPosition(home, shipType, out position) ||
            _shipSpawnPoints.TryGetDefaultZoneSpawnPosition(home, shipType, out position) ||
            _shipSpawnPoints.TryGetRandomSpawnPosition(home, shipType, out position);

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
                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "buildCompleted", $"unit={unitRequest.Id}");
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
            bool bodyOnlyCapital = !rally.DefendHome && !HasOwnLivingStation && IsAssaultCapital(ship);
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

            RecordShipLanding(ship, rally, landing, heldSeconds);
            _builds.ClearDeploymentBlock(ship);
            Track(_shipFactory.Create(Owner, ship.Key, landing.Position), ship);
            _landedShips.Add(landing.Position);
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
                    reserved.Emergency);
            }
            if (rally.AllyDefenseLanding && TryFlankWave(rally.Home, ship, rally.Point, out Vector3 flank))
            {
                return EnemyShipLanding.At(flank, "F", "flank");
            }
            if ((rally.HasRally || bodyOnlyCapital) && !rally.DefendHome &&
                TryForwardSpawn(rally.Home, ship, rally.Point, rally.PlannedWave, out Vector3 forward, out string anchor))
            {
                return EnemyShipLanding.At(forward, "F", anchor);
            }
            if (bodyOnlyCapital)
            {
                return EnemyShipLanding.BodyWait();
            }
            return FindRelayOrHomeLanding(ship, rally, heldSeconds);
        }

        private EnemyShipLanding FindRelayOrHomeLanding(ShipUnitRequest ship, EnemyShipRally rally, float heldSeconds)
        {
            if (rally.HasRally && rally.DefendHome)
            {
                _aiState.FillDefenseDeploymentThreats(_defenseDeploymentThreats);
            }
            bool contested = rally.HasRally && !rally.DefendHome && !_aiState.IsCapitalRallySafe(rally.Point);
            bool capitalHome = contested && IsAssaultCapital(ship);
            bool found = TryFindShipSpawnPosition(rally.Home, ship.Key, rally.HasRally && !capitalHome,
                rally.DefendHome, rally.Point, heldSeconds, out Vector3 position, out string tier, out bool forced,
                out bool emergency);
            string anchor = rally.DefendHome ? "rear" : capitalHome ? "homeCapital" : "relayOrStation";
            return new EnemyShipLanding(found, position, tier, anchor, forced, emergency, contested);
        }

        private bool GivesUpBodyWait(float heldSeconds) =>
            heldSeconds >= EnemyDeploymentRules.DEPLOYMENT_EMERGENCY_SECONDS || !_productionAccess.CanProduce;

        private void RefundBodyOnlyCapital(ShipUnitRequest ship, float heldSeconds)
        {
            RecordCapitalRefund(ship, heldSeconds);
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
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "deploymentBlocked",
                FormattableString.Invariant(
                    $"unit={ship.Id};homeDefense={rally.DefendHome};rally={rally.Point};tier={landing.Tier};heldSeconds={heldSeconds:F1}"));
            _builds.RetryShipDeployment(ship, EnemyDeploymentRules.DEPLOYMENT_RETRY_INTERVAL);
        }

        private void RecordShipLanding(ShipUnitRequest ship, EnemyShipRally rally, EnemyShipLanding landing,
            float heldSeconds)
        {
            if (landing.Emergency)
            {
                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "deploymentEmergency",
                    FormattableString.Invariant(
                        $"unit={ship.Id};rally={rally.Point};spawn={landing.Position};tier={landing.Tier};heldSeconds={heldSeconds:F1}"));
            }
            else if (landing.Forced)
            {
                EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "deploymentForced",
                    FormattableString.Invariant(
                        $"unit={ship.Id};rally={rally.Point};spawn={landing.Position};tier={landing.Tier};heldSeconds={heldSeconds:F1}"));
            }
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "deployment",
                FormattableString.Invariant(
                    $"unit={ship.Id};homeDefense={rally.DefendHome};rally={rally.Point};spawn={landing.Position};tier={landing.Tier};anchor={landing.Anchor};anchorContested={landing.AnchorContested};heldSeconds={heldSeconds:F1};plannedWave={rally.PlannedWave};drop={_dropPoint.HasValue}"));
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

            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "deployment",
                $"unit={request.Id};source=station");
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
        /// A reserve unit lands only into live fleet capacity. Freed capacity goes first-come to the oldest unit that
        /// waits for it (an Executor after the next losses): others land meanwhile only when both fit. A station defense
        /// skips that order, never the cap. G4: outside a station defense or a losing fight only the field share of the
        /// cap is fielded; a flagship may use the room above it.
        /// </summary>
        private bool CanDeployByCapacity(UnitRequest request, bool defendHome)
        {
            int max = EnemyFieldCapacityRule.GetFieldCapacity(_reinforcementData.MaxUnitCapacity,
                request.FactionData.UnitCapacity, defendHome || _aiState.IsFightingUnequal);
            int live = _unitLimitModel.DeployedUnitCapacity;
            int capacity = request.FactionData.UnitCapacity;
            if (live + capacity > max)
            {
                _capacityWaiter ??= request;
                return false;
            }
            if (_capacityWaiter == request)
            {
                _capacityWaiter = null;
                return true;
            }
            return _capacityWaiter == null || defendHome ||
                   live + capacity + _capacityWaiter.FactionData.UnitCapacity <= max;
        }

        /// <summary>
        /// Reports stationless-capital refunds at most once per
        /// <see cref="EnemyDeploymentRules.CAPITAL_REFUND_REPORT_SECONDS"/>; the row counts every refund since the
        /// previous row.
        /// </summary>
        private void RecordCapitalRefund(ShipUnitRequest shipUnitRequest, float heldSeconds)
        {
            _capitalRefundsSinceReport++;
            if (BattleClock.CurrentElapsed < _nextCapitalRefundReport)
            {
                return;
            }

            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "capitalRefunded",
                FormattableString.Invariant(
                    $"unit={shipUnitRequest.Id};reason=noStationNoBody;heldSeconds={heldSeconds:F1};refunds={_capitalRefundsSinceReport}"));
            _capitalRefundsSinceReport = 0;
            _nextCapitalRefundReport = BattleClock.CurrentElapsed + EnemyDeploymentRules.CAPITAL_REFUND_REPORT_SECONDS;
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
        /// A repair platform stands beside an uncovered armed platform.
        /// Another platform uses the flags it was bought with (a restored build: extra platforms allowed, as before W50);
        /// a miner the structure search. No point → the paid build stays queued and retries (W69).
        /// </summary>
        private bool TryGetStructurePosition(UnitRequest request, out Vector3 position)
        {
            bool found;
            // G5.4: an ally-siege platform goes behind the besieged allied station; once the siege is over it is placed
            // as an ordinary platform.
            if (request is DefendPlatformUnitRequest siegePlatform && _allySiegeBuilds.Remove(request) &&
                _enemyStructurePlacementService.TryGetAllySiegePlatformPosition(
                    EnemyRepairPlatformRule.IsRepairPlatform(siegePlatform.Key), out position))
            {
                found = true;
            }
            else if (request is DefendPlatformUnitRequest platform && EnemyRepairPlatformRule.IsRepairPlatform(platform.Key))
            {
                found = _enemyStructurePlacementService.TryGetRepairPlatformPosition(out position);
            }
            else if (request is DefendPlatformUnitRequest)
            {
                (bool allowExtra, bool firstOnly) = _defenseFlags.TryGetValue(request, out var flags) ? flags : (true, false);
                found = _enemyStructurePlacementService.TryGetDefensePosition(allowExtra, firstOnly,
                    EnemyPlatformTier.IsBig(request.FactionData), out position);
            }
            else
            {
                found = _enemyStructurePlacementService.TryGetPosition(out position);
            }

            if (found)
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

            _enemyStructurePlacementService.RecordDeferred(request.Id, 0f);
            _builds.RetryStructurePlacement(request, EnemyDeploymentRules.STRUCTURE_PLACEMENT_RETRY_SECONDS);
            return false;
        }
    }
}
