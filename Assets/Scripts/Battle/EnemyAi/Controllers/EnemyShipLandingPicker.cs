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

        public bool TryFindShipSpawnPosition(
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

            if (heldSeconds >= EnemyDeploymentRules.DEPLOYMENT_TIER_B_SECONDS && useRearAnchor)
            {
                tier = "B";
                if (_shipSpawnPoints.TryGetRearSpawnPosition(home, shipType, anchor, _defenseDeploymentThreats,
                        requireThreatSafety: false, out position))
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
                        _defenseDeploymentThreats, out position)
                    : hasRally && _shipSpawnPoints.TryGetSpawnPositionNear(home, shipType, rally, out position) ||
                      TryTierDSpawn(home, shipType, out position);
                if (found)
                {
                    return true;
                }
            }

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

        private EnemyShipLanding FindRelayOrHomeLanding(ShipUnitRequest ship, EnemyShipRally rally, float heldSeconds)
        {
            if (rally.HasRally && rally.DefendHome)
            {
                FillDefenseThreats();
            }
            bool contested = rally.HasRally && !rally.DefendHome && !_aiState.IsCapitalRallySafe(rally.Point);
            bool capitalHome = contested && IsAssaultCapital(ship);
            bool found = TryFindShipSpawnPosition(rally.Home, ship.Key, rally.HasRally && !capitalHome,
                rally.DefendHome, rally.Point, heldSeconds, out Vector3 position, out string tier, out bool forced,
                out bool emergency);
            string anchor = rally.DefendHome ? "rear" : capitalHome ? "homeCapital" : "relayOrStation";
            return new EnemyShipLanding(found, position, tier, anchor, forced, emergency, contested);
        }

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

        private bool IsBackLine(ShipType shipType) =>
            (_profiles.Get(UnitTypeId.Ship(shipType)).Roles & BACK_LINE_ROLES) != 0;

        private bool TryTierDSpawn(PlayerId home, ShipType shipType, out Vector3 position) =>
            _shipSpawnPoints.TryGetStationSpawnPosition(home, shipType, out position) ||
            _shipSpawnPoints.TryGetDefaultZoneSpawnPosition(home, shipType, out position) ||
            _shipSpawnPoints.TryGetRandomSpawnPosition(home, shipType, out position);
    }
}
