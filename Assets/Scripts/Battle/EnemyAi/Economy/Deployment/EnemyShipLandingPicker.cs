using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    internal sealed class EnemyShipLandingPicker
    {
        private const UnitRole BACK_LINE_ROLES = UnitRole.Carrier | UnitRole.Artillery | UnitRole.Fragile | UnitRole.Support;
        private const int ASSAULT_CAPITAL_LEVEL = 4;

        private readonly EnemyFactionModel _model;
        private readonly IShipSpawnPoints _shipSpawnPoints;
        private readonly IProductionAccess _productionAccess;
        private readonly IEnemyAiStateProvider _aiState;
        private readonly UnitCombatProfileCatalog _profiles;
        private readonly IEnemyForwardSpawnAnchors _forwardAnchors;
        private readonly PlayerSlot _owner;
        private readonly EnemyDeploymentRecorder _recorder;
        private readonly PlacementThreatSnapshot _defenseDeploymentThreats = new PlacementThreatSnapshot();
        private readonly List<ForwardSpawnAnchor> _anchors = new List<ForwardSpawnAnchor>();
        private readonly List<Vector3> _anchorPositions = new List<Vector3>();
        private readonly List<Vector3> _flankFighters = new List<Vector3>();
        private readonly List<Vector3> _landedShips = new List<Vector3>();
        private readonly ForceComposition _flankWaveForce = new ForceComposition();
        private int _waveShips;
        private Vector3? _flankWavePoint;
        private Vector3 _flankEnemyCenter;

        public EnemyShipLandingPicker(EnemyFactionModel model, IShipSpawnPoints shipSpawnPoints,
            IProductionAccess productionAccess, IEnemyAiStateProvider aiState, UnitCombatProfileCatalog profiles,
            IEnemyForwardSpawnAnchors forwardAnchors, PlayerSlot owner)
        {
            _model = model;
            _shipSpawnPoints = shipSpawnPoints;
            _productionAccess = productionAccess;
            _aiState = aiState;
            _profiles = profiles;
            _forwardAnchors = forwardAnchors;
            _owner = owner;
            _recorder = new EnemyDeploymentRecorder(owner);
        }

        public void BeginTick(IReadOnlyList<ShipUnitRequest> readyShips)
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

        public void RecordLanded(Vector3 position) => _landedShips.Add(position);

        public void FillDefenseThreats() => _aiState.FillDefenseDeploymentThreats(_defenseDeploymentThreats);

        public bool IsAssaultCapital(ShipUnitRequest ship) => ship.FactionData.AvailableLevel >= ASSAULT_CAPITAL_LEVEL &&
            _model.IsAssaultCapital(ship.Key, _profiles.Get(UnitTypeId.Ship(ship.Key)).ShipClass);

        public EnemyShipLanding Choose(ShipUnitRequest ship, EnemyShipRally rally, bool bodyOnlyCapital,
            float heldSeconds)
        {
            if (rally.AllyDefenseLanding && TryFlankWave(rally.Home, ship, rally.Point, out Vector3 flank))
            {
                return EnemyShipLanding.At(flank, "F", "flank", FlankFacing);
            }
            if ((rally.HasRally || bodyOnlyCapital) && !rally.DefendHome &&
                TryForwardSpawn(rally.Home, ship, rally.Point, rally.PlannedWave, GetRallyFacing(rally),
                    out Vector3 forward, out string anchor, out ShipLandingFacing forwardFacing))
            {
                return EnemyShipLanding.At(forward, "F", anchor, forwardFacing);
            }
            if (bodyOnlyCapital)
            {
                return EnemyShipLanding.BodyWait();
            }
            return FindRelayOrHomeLanding(ship, rally, heldSeconds);
        }

        /// <summary>
        /// A rally or planned-wave landing (a home or ally defense included) faces the visible hostile ships near its
        /// point, else its rally point; a reinforcement drop and a landing with no rally take the shared landing rule
        /// (the threat beside the point, else the enemy spawn).
        /// </summary>
        private static ShipLandingFacing GetRallyFacing(EnemyShipRally rally) =>
            rally.HasRally && !rally.HasDropPoint
                ? ShipLandingFacing.HostilesOr(rally.Point)
                : ShipLandingFacing.LandingRule;

        /// <summary>A flank landing faces the enemy it flanks.</summary>
        private ShipLandingFacing FlankFacing => ShipLandingFacing.Toward(_flankEnemyCenter);

        public bool TryFindShipSpawnPosition(
            PlayerId home,
            ShipType shipType,
            bool hasRally,
            bool defendHome,
            Vector3 rally,
            float heldSeconds,
            ShipLandingFacing facing,
            out Vector3 position,
            out string tier,
            out bool forced,
            out bool emergency)
        {
            bool useRearAnchor = hasRally && defendHome;
            Vector3 anchor = rally;
            forced = false;
            emergency = false;

            if (heldSeconds >= EnemyDeploymentRules.DEPLOYMENT_EMERGENCY_SECONDS && _productionAccess.CanProduce)
            {
                tier = "D";
                forced = true;
                emergency = true;
                if (TryTierDSpawn(home, shipType, facing, out position))
                {
                    return true;
                }
                tier = "E";
                forced = false;
                emergency = false;
                return false;
            }

            tier = "A";
            if (useRearAnchor)
            {
                bool backLine = IsBackLine(shipType);
                if (!backLine && _shipSpawnPoints.TryGetFrontDefenseSpawnPosition(home, shipType, anchor,
                        _defenseDeploymentThreats, facing, out position))
                {
                    tier = "A-front";
                    return true;
                }
                if (backLine && _shipSpawnPoints.TryGetRepairCoverSpawnPosition(home, shipType, anchor,
                        _defenseDeploymentThreats, facing, out position))
                {
                    tier = "A-repair";
                    return true;
                }
            }
            bool found = useRearAnchor
                ? _shipSpawnPoints.TryGetRearSpawnPosition(home, shipType, anchor, _defenseDeploymentThreats,
                    requireThreatSafety: true, facing, out position)
                : hasRally
                    ? _shipSpawnPoints.TryGetSpawnPositionNear(home, shipType, rally, facing, out position)
                    : TryTierDSpawn(home, shipType, facing, out position);
            if (found)
            {
                return true;
            }

            if (heldSeconds >= EnemyDeploymentRules.DEPLOYMENT_TIER_B_SECONDS && useRearAnchor)
            {
                tier = "B";
                if (_shipSpawnPoints.TryGetRearSpawnPosition(home, shipType, anchor, _defenseDeploymentThreats,
                        requireThreatSafety: false, facing, out position))
                {
                    return true;
                }
            }

            if (heldSeconds >= EnemyDeploymentRules.MAX_DEPLOYMENT_HOLD_SECONDS && _productionAccess.CanProduce)
            {
                tier = "C";
                forced = true;
                found = useRearAnchor
                    ? _shipSpawnPoints.TryGetWideDefenseSpawnPosition(home, shipType, anchor,
                        _defenseDeploymentThreats, facing, out position)
                    : hasRally && _shipSpawnPoints.TryGetSpawnPositionNear(home, shipType, rally, facing,
                          out position) ||
                      TryTierDSpawn(home, shipType, facing, out position);
                if (found)
                {
                    return true;
                }
            }

            if (heldSeconds >= EnemyDeploymentRules.DEPLOYMENT_TIER_D_SECONDS && _productionAccess.CanProduce)
            {
                tier = "D";
                forced = true;
                if (TryTierDSpawn(home, shipType, facing, out position))
                {
                    return true;
                }
            }

            position = default;
            forced = false;
            return false;
        }

        private EnemyShipLanding FindRelayOrHomeLanding(ShipUnitRequest ship, EnemyShipRally rally, float heldSeconds)
        {
            if (rally.HasRally && rally.DefendHome)
            {
                FillDefenseThreats();
            }
            bool contested = rally.HasRally && !rally.DefendHome && !_aiState.IsCapitalRallySafe(rally.Point);
            bool capitalHome = contested && IsAssaultCapital(ship);
            ShipLandingFacing facing = GetRallyFacing(rally);
            bool found = TryFindShipSpawnPosition(rally.Home, ship.Key, rally.HasRally && !capitalHome,
                rally.DefendHome, rally.Point, heldSeconds, facing, out Vector3 position, out string tier,
                out bool forced, out bool emergency);
            string anchor = rally.DefendHome ? "rear" : capitalHome ? "homeCapital" : "relayOrStation";
            return new EnemyShipLanding(found, position, tier, anchor, forced, emergency, facing, contested);
        }

        private bool TryForwardSpawn(PlayerId home, ShipUnitRequest ship, Vector3 task, bool plannedWave,
            ShipLandingFacing rallyFacing, out Vector3 position, out string anchor, out ShipLandingFacing facing)
        {
            position = default;
            anchor = "none";
            facing = rallyFacing;
            if (!plannedWave && TryFlankWave(home, ship, task, out position))
            {
                anchor = "flank";
                facing = FlankFacing;
                return true;
            }
            Vector3 awayFrom;
            bool collected = plannedWave
                ? _forwardAnchors.CollectPlannedWave(task, _landedShips, _anchors, out awayFrom)
                : _forwardAnchors.Collect(task, _landedShips, IsAssaultCapital(ship), _anchors, out awayFrom);
            if (!collected)
            {
                _recorder.NoForwardAnchor(ship);
                return false;
            }
            _anchorPositions.Clear();
            foreach (ForwardSpawnAnchor candidate in _anchors)
            {
                _anchorPositions.Add(candidate.Position);
            }

            bool found = _shipSpawnPoints.TryGetSpawnPositionNearUnits(home, ship.Key, _anchorPositions, awayFrom,
                rallyFacing, out position, out ForwardSpawnAttempt attempt);
            if (found)
            {
                anchor = _anchors[attempt.UnitIndex].Kind;
            }

            _recorder.ForwardSpawnAttempt(ship, _anchors.Count, attempt.Points, attempt.NotOpen, attempt.NotClear, found,
                anchor);
            return found;
        }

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
                    _flankEnemyCenter, FlankFacing, out position, out _);
            }
            else
            {
                if (!_forwardAnchors.CollectFlank(task, _flankFighters, out _flankEnemyCenter))
                {
                    return false;
                }
                float hold = _aiState.GetFlankWaveHoldSeconds(_flankWaveForce, _flankEnemyCenter);
                if (hold < EnemyDeploymentRules.FLANK_HOLD_SECONDS)
                {
                    _waveShips = 0;
                    _recorder.FlankRejected(_flankWaveForce.UnitCount, hold, _flankEnemyCenter);
                    return false;
                }
                found = _shipSpawnPoints.TryGetFlankSpawnPosition(home, ship.Key, _flankFighters, _flankEnemyCenter,
                    FlankFacing, out position);
                if (found)
                {
                    _flankWavePoint = position;
                }
            }
            if (!found)
            {
                return false;
            }

            _recorder.FlankSpawn(ship, _flankFighters.Count, _waveShips, _flankEnemyCenter);
            return true;
        }

        private bool IsBackLine(ShipType shipType) =>
            (_profiles.Get(UnitTypeId.Ship(shipType)).Roles & BACK_LINE_ROLES) != 0;

        private bool TryTierDSpawn(PlayerId home, ShipType shipType, ShipLandingFacing facing, out Vector3 position) =>
            _shipSpawnPoints.TryGetStationSpawnPosition(home, shipType, facing, out position) ||
            _shipSpawnPoints.TryGetDefaultZoneSpawnPosition(home, shipType, facing, out position) ||
            _shipSpawnPoints.TryGetRandomSpawnPosition(home, shipType, facing, out position);
    }
}
