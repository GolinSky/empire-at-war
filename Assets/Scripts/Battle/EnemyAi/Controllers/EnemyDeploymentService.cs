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
            switch (unitRequest)
            {
                case LevelUnitRequest levelUnitRequest:
                    _model.CompleteLevelUpgrade();
                    // Frees the slot a restored upgrade adopted; a purchased upgrade holds none.
                    ReleaseUnit(levelUnitRequest);
                    break;
                case ResearchUnitRequest researchUnitRequest:
                    _research.Complete(researchUnitRequest.Key);
                    ReleaseUnit(researchUnitRequest);
                    break;
                case SecondStationLevelUnitRequest secondLevelRequest:
                    _secondStation.CompleteLevelUpgrade();
                    // Frees the slot a restored upgrade adopted; a purchased upgrade holds none.
                    ReleaseUnit(secondLevelRequest);
                    break;
                case ShipUnitRequest shipUnitRequest:
                    bool hasRally = _aiState.TryGetReinforcementRally(out Vector3 rally, out bool defendHome);
                    if (defendHome && !_productionAccess.CanProduce)
                    {
                        // The strategic snapshot can still name a defense rally after its station falls.
                        hasRally = false;
                        defendHome = false;
                    }
                    if (!CanDeployByCapacity(shipUnitRequest, defendHome))
                    {
                        _builds.HoldForCapacity(shipUnitRequest, EnemyDeploymentRules.DEPLOYMENT_RETRY_INTERVAL);
                        return;
                    }
                    bool plannedWave = false;
                    bool hasDropPoint = _dropPoint.HasValue;
                    if (_dropPoint is Vector3 drop)
                    {
                        // D3: beside the group ship that fights on its way.
                        rally = drop;
                        hasRally = true;
                        defendHome = false;
                    }
                    else if (!defendHome && _aiState.TryGetPlannedWave(out Vector3 wave))
                    {
                        // W68: the planned attack wave drops beside the scout or nearest own unit at the target.
                        rally = wave;
                        hasRally = true;
                        plannedWave = true;
                    }
                    // Ships arrive at the home of whichever team base builds them, borrowed from an ally or not.
                    PlayerId home = GetDeploymentHost();
                    // D2 (2026-11-29 F3): answering an allied station, a finished ship lands on that ally's rear rings
                    // instead of flying 3000+ from its own station.
                    bool allyDefenseLanding = false;
                    if (!defendHome && !hasDropPoint && !plannedWave && _productionAccess.CanProduce &&
                        _aiState.TryGetAllyDefenseLanding(out PlayerId allyHost, out Vector3 allyStation))
                    {
                        home = allyHost;
                        rally = allyStation;
                        hasRally = true;
                        defendHome = true;
                        allyDefenseLanding = true;
                    }
                    float heldSeconds = _builds.GetDeploymentBlockedSeconds(shipUnitRequest);
                    Vector3 position;
                    bool foundPosition;
                    string tier;
                    bool forced;
                    bool emergency;
                    string anchor;
                    bool anchorContested = false;
                    // W56: with no living own station an assault capital lands beside the group body or not at all.
                    bool bodyOnlyCapital = !defendHome && !HasOwnLivingStation && IsAssaultCapital(shipUnitRequest);
                    if (_defenseLandings.Remove(shipUnitRequest, out var landing))
                    {
                        _shipSpawnPoints.ReleaseDefenseLanding(shipUnitRequest);
                        position = landing.Position;
                        tier = landing.Tier;
                        forced = landing.Forced;
                        emergency = landing.Emergency;
                        foundPosition = true;
                        anchor = "rear";
                    }
                    else if (allyDefenseLanding && TryFlankWave(home, shipUnitRequest, rally, out position))
                    {
                        // User 2026-12-07: a wave answering an allied station lands behind the armada that sieges it.
                        tier = "F";
                        anchor = "flank";
                        forced = false;
                        emergency = false;
                        foundPosition = true;
                    }
                    else if ((hasRally || bodyOnlyCapital) && !defendHome &&
                             TryForwardSpawn(home, shipUnitRequest, rally, plannedWave, out position, out anchor))
                    {
                        tier = "F";
                        forced = false;
                        emergency = false;
                        foundPosition = true;
                    }
                    else if (bodyOnlyCapital)
                    {
                        // No escorted body to join: held, then refunded instead of landing alone at a relay or ally base.
                        tier = "body";
                        anchor = "none";
                        forced = false;
                        emergency = false;
                        foundPosition = false;
                        position = default;
                        if (heldSeconds >= EnemyDeploymentRules.DEPLOYMENT_EMERGENCY_SECONDS || !_productionAccess.CanProduce)
                        {
                            RecordCapitalRefund(shipUnitRequest, heldSeconds);
                            _builds.ClearDeploymentBlock(shipUnitRequest);
                            _unitLimitModel.CancelShipOrder();
                            ReleaseUnit(shipUnitRequest);
                            _wallet.Refund(shipUnitRequest);
                            return;
                        }
                    }
                    else
                    {
                        if (hasRally && defendHome)
                        {
                            _aiState.FillDefenseDeploymentThreats(_defenseDeploymentThreats);
                        }
                        // No forward point: the held relay or station search runs in the same tick.
                        // An assault capital lands at a relay only when it is held, uncontested and clear of hostile
                        // ships; else at home (the forward search beside the body already ran) (W38).
                        anchorContested = hasRally && !defendHome && !_aiState.IsCapitalRallySafe(rally);
                        bool capitalHome = anchorContested && IsAssaultCapital(shipUnitRequest);
                        foundPosition = TryFindShipSpawnPosition(home, shipUnitRequest.Key, hasRally && !capitalHome,
                            defendHome, rally, heldSeconds, out position, out tier, out forced, out emergency);
                        anchor = defendHome ? "rear" : capitalHome ? "homeCapital" : "relayOrStation";
                    }
                    if (!foundPosition)
                    {
                        if (_productionAccess.CanProduce)
                        {
                            // Keep the completed ship paid and reserved while its arrival area is blocked.
                            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "deploymentBlocked",
                                FormattableString.Invariant(
                                    $"unit={shipUnitRequest.Id};homeDefense={defendHome};rally={rally};tier={tier};heldSeconds={heldSeconds:F1}"));
                            _builds.RetryShipDeployment(shipUnitRequest, EnemyDeploymentRules.DEPLOYMENT_RETRY_INTERVAL);
                            return;
                        }

                        // An impossible arrival must not keep a defeated faction alive indefinitely.
                        throw new InvalidOperationException(
                            $"No open enemy spawn position is available near a held relay or home for {shipUnitRequest.Key}.");
                    }

                    if (emergency)
                    {
                        EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "deploymentEmergency",
                            FormattableString.Invariant(
                                $"unit={shipUnitRequest.Id};rally={rally};spawn={position};tier={tier};heldSeconds={heldSeconds:F1}"));
                    }
                    else if (forced)
                    {
                        EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "deploymentForced",
                            FormattableString.Invariant(
                                $"unit={shipUnitRequest.Id};rally={rally};spawn={position};tier={tier};heldSeconds={heldSeconds:F1}"));
                    }

                    EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "deployment",
                        FormattableString.Invariant(
                            $"unit={shipUnitRequest.Id};homeDefense={defendHome};rally={rally};spawn={position};tier={tier};anchor={anchor};anchorContested={anchorContested};heldSeconds={heldSeconds:F1};plannedWave={plannedWave};drop={_dropPoint.HasValue}"));
                    _builds.ClearDeploymentBlock(shipUnitRequest);
                    Track(_shipFactory.Create(Owner, shipUnitRequest.Key, position), shipUnitRequest);
                    _landedShips.Add(position);
                    break;
                case SquadronUnitRequest squadronUnitRequest:
                    if (!CanDeployByCapacity(squadronUnitRequest, false))
                    {
                        _builds.HoldForCapacity(squadronUnitRequest, EnemyDeploymentRules.DEPLOYMENT_RETRY_INTERVAL);
                        return;
                    }
                    if (!_squadronLauncher.TryLaunchFromStation(Owner, squadronUnitRequest.Key, out ISquadronFacade squadron))
                    {
                        // Every team base fell during the build, so nothing can launch the squadron.
                        ReleaseUnit(squadronUnitRequest);
                        _wallet.Refund(squadronUnitRequest);
                        if (DiagnosticsSwitches.DetailedConsoleLogs)
                        {
                            Debug.Log(
                            $"[EnemyAI:Production] {squadronUnitRequest.Id} not launched: " +
                            "no living station. Purchase refunded.");
                        }

                        return;
                    }

                    EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "deployment",
                        $"unit={squadronUnitRequest.Id};source=station");
                    Track(squadron, squadronUnitRequest);
                    break;
                case SecondStationUnitRequest stationRequest:
                    if (!_enemyStructurePlacementService.TryGetSecondStationPosition(out Vector3 stationPosition))
                    {
                        // The paid station waits for a point instead of a refund-and-rebuy loop.
                        _enemyStructurePlacementService.RecordDeferred(stationRequest.Id, 0f);
                        _builds.RetryStructurePlacement(stationRequest, EnemyDeploymentRules.STATION_PLACEMENT_RETRY_SECONDS);
                        return;
                    }
                    Track(_stationFactory.CreateSecond(Owner, _owner.Faction, stationPosition), stationRequest);
                    _model.AdditionalStationsBuilt++;
                    _enemyStructurePlacementService.RecordPlacement(stationRequest.Id, stationPosition);
                    break;
                case MiningFacilityUnitRequest miningFacilityUnitRequest:
                    if (!TryGetStructurePosition(unitRequest, out Vector3 minerPosition))
                    {
                        return;
                    }

                    Track(_miningFacilityFactory.Create(Owner, miningFacilityUnitRequest.Key, minerPosition),
                        miningFacilityUnitRequest);
                    break;
                case DefendPlatformUnitRequest defendPlatformUnitRequest:
                    if (!TryGetStructurePosition(unitRequest, out Vector3 platformPosition))
                    {
                        return;
                    }

                    _defenseFlags.Remove(unitRequest);
                    Track(_defendPlatformFactory.Create(Owner, defendPlatformUnitRequest.Key, platformPosition),
                        defendPlatformUnitRequest);
                    break;
            }
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "buildCompleted", $"unit={unitRequest.Id}");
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
