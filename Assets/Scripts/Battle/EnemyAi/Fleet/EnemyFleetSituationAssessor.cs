using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using static EmpireAtWar.Battle.Navigation.FormationConversion;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// The player-wide situation at the start of each AI cycle: own station pressure and the defense request to allies,
    /// the late-game, end-game and press flags, the fleet's assault capitals and the armada that outmatches the whole
    /// fleet (kept for production). Answers the deployment questions that read it: a pressured station's defense with a
    /// wave, a flank wave's hold time. Runs on the player's main builder, whose group forces it prepares for recovery.
    /// </summary>
    internal sealed class EnemyFleetSituationAssessor
    {
        private static readonly ProfilerMarker TEAM_PICTURE_MARKER = new ProfilerMarker("EnemyAI.Situation.TeamPicture");
        private static readonly ProfilerMarker STATION_MARKER = new ProfilerMarker("EnemyAI.Situation.Station");
        private static readonly ProfilerMarker HUMAN_ALLIES_MARKER = new ProfilerMarker("EnemyAI.Situation.HumanAllies");
        private static readonly ProfilerMarker ARMADA_MARKER = new ProfilerMarker("EnemyAI.Situation.Armada");
        private static readonly ProfilerMarker TEAM_FORCES_MARKER = new ProfilerMarker("EnemyAI.Situation.TeamForces");
        private static readonly ProfilerMarker NEARBY_MARKER = new ProfilerMarker("EnemyAI.Situation.Nearby");
        private static readonly ProfilerMarker RECOVERY_MARKER = new ProfilerMarker("EnemyAI.Situation.Recovery");

        private readonly PlayerSlot _owner;
        private readonly IPlayerRoster _playerRoster;
        private readonly IEntityLocator _entityLocator;
        private readonly ForceCompositionBuilder _forceBuilder;
        private readonly HostileIntelModel _intel;
        private readonly IEnemyEconomyObserver _faction;
        private readonly TeamAiPicture _teamPicture;
        private readonly EnemyStationPressureTracker _stationPressure;
        private readonly EnemyFleetSituation _fleet;
        private readonly EnemyGroupForces _group;
        private readonly EnemyNearbyForces _nearby;
        private readonly EnemyTargetFinder _targets;
        private readonly EnemyBaseThreatBuilder _baseThreat;
        private readonly EnemyHumanAllyWatch _humanAllyWatch;
        private readonly EnemyHomeFinder _homeFinder;
        private readonly EnemyRecoveryAssessor _recoveryAssessor;
        private readonly EnemyGroupRecorder _recorder;
        private readonly ForceComposition _stationDefenders = new ForceComposition();
        private readonly ForceComposition _flankHostiles = new ForceComposition();
        private readonly ForceComposition _defenseWithWave = new ForceComposition();
        private readonly ForceComposition _fleetForce = new ForceComposition();
        private readonly ForceComposition _outmatchingArmada = new ForceComposition();

        public EnemyFleetSituationAssessor(PlayerSlot owner, IPlayerRoster playerRoster, IEntityLocator entityLocator,
            ForceCompositionBuilder forceBuilder, HostileIntelModel intel, IEnemyEconomyObserver faction,
            TeamAiPicture teamPicture, EnemyStationPressureTracker stationPressure, EnemyFleetSituation fleet,
            EnemyGroupForces group, EnemyNearbyForces nearby, EnemyTargetFinder targets, EnemyBaseThreatBuilder baseThreat,
            EnemyHumanAllyWatch humanAllyWatch, EnemyHomeFinder homeFinder, EnemyRecoveryAssessor recoveryAssessor)
        {
            _owner = owner;
            _playerRoster = playerRoster;
            _entityLocator = entityLocator;
            _forceBuilder = forceBuilder;
            _intel = intel;
            _faction = faction;
            _teamPicture = teamPicture;
            _stationPressure = stationPressure;
            _fleet = fleet;
            _group = group;
            _nearby = nearby;
            _targets = targets;
            _baseThreat = baseThreat;
            _humanAllyWatch = humanAllyWatch;
            _homeFinder = homeFinder;
            _recoveryAssessor = recoveryAssessor;
            _recorder = new EnemyGroupRecorder(owner);
        }

        /// <summary>
        /// Rates the own station and the fleet situation for this cycle and updates recovery; true while the own station
        /// is under pressure.
        /// </summary>
        public bool AssessStation(IReadOnlyList<IShipEntity> ships)
        {
            float now = BattleClock.CurrentElapsed;
            using (TEAM_PICTURE_MARKER.Auto())
            {
                _teamPicture.EnsureRefreshed(now);
            }
            Vector3 origin = ToVector(EnemyStrategicContextBuilder.CalculateFleetCenter(ships));
            IEntity ownBase;
            using (STATION_MARKER.Auto())
            {
                ownBase = _homeFinder.FindOwnBase(origin);
                _baseThreat.Build(ownBase);
                // Allies are asked from the first station pressure on: stations fall too fast to wait until critical.
                if (ownBase != null && _stationPressure.HasPressure)
                {
                    Vector3 station = ownBase.GetFacade<IEntityTransformFacade>().Transform.position;
                    _baseThreat.BuildThreatForce(now);
                    _nearby.BuildOwnNear(_stationDefenders, station, EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS);
                    _stationPressure.DefenseAdvantage = CombatMatchup.Advantage(_stationDefenders, _baseThreat.ThreatForce);
                    _teamPicture.Cooperation.RequestDefense(_owner.Id, station, now, _baseThreat.ThreatForce, _stationDefenders);
                }
                else
                {
                    _stationPressure.DefenseAdvantage = float.PositiveInfinity;
                    _teamPicture.Cooperation.ClearDefense(_owner.Id);
                }
                _stationPressure.NoteDefense(now);
                if (_stationPressure.TryTakePressureRow(now))
                {
                    _recorder.StationPressure(_stationPressure, _baseThreat);
                }
            }
            using (HUMAN_ALLIES_MARKER.Auto())
            {
                _humanAllyWatch.AssessHumanAllyStations(now);
            }
            using (ARMADA_MARKER.Auto())
            {
                UpdateArmadaSituation(ships, origin, now);
            }
            _group.GroupScoped = false;
            _group.OwnShips.Clear();
            _group.OwnShips.AddRange(ships);
            using (TEAM_FORCES_MARKER.Auto())
            {
                _forceBuilder.Build(_group.OwnTeamForce, entity => _playerRoster.IsAllied(_owner.Id, entity.Owner));
                _forceBuilder.BuildKnown(_group.FocusTeamForce, _intel, BattleClock.CurrentElapsed,
                    sighting => _playerRoster.IsHostile(_owner.Id, sighting.Owner));
            }
            using (NEARBY_MARKER.Auto())
            {
                _nearby.BuildOwnNear(_group.LocalOwnForce, origin, EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS);
                _nearby.BuildHostilesNear(_group.LocalThreatForce, origin, EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS);
            }
            using (RECOVERY_MARKER.Auto())
            {
                _recoveryAssessor.Update(origin, ownBase, now);
            }
            return _stationPressure.HasPressure;
        }

        /// <summary>
        /// Seconds the known hostiles within <see cref="EnemyForwardSpawnAnchors.FLANK_FIGHT_RADIUS"/> of
        /// <paramref name="enemyCenter"/> (ships, structures, stations) need to destroy <paramref name="wave"/>.
        /// </summary>
        public float GetFlankWaveHoldSeconds(ForceComposition wave, Vector3 enemyCenter)
        {
            _teamPicture.EnsureRefreshed(BattleClock.CurrentElapsed);
            _nearby.BuildHostilesNear(_flankHostiles, enemyCenter, EnemyForwardSpawnAnchors.FLANK_FIGHT_RADIUS);
            return _flankHostiles.IsEmpty ? float.PositiveInfinity : CombatMatchup.TimeToDestroy(_flankHostiles, wave);
        }

        /// <summary>
        /// The pressured station's defense with <paramref name="wave"/> added, against its known attackers (last
        /// <see cref="AssessStation"/> or main-builder Build); infinity without pressure or a known attacker.
        /// </summary>
        public float RateStationDefenseWith(ForceComposition wave)
        {
            if (!_stationPressure.HasPressure || _baseThreat.ThreatForce.IsEmpty)
            {
                return float.PositiveInfinity;
            }

            _defenseWithWave.CopyFrom(_stationDefenders);
            _defenseWithWave.Add(wave);
            return CombatMatchup.Advantage(_defenseWithWave, _baseThreat.ThreatForce);
        }

        /// <summary>
        /// Copies the armada that threatens a team asset and outmatches the whole own fleet with the available allied
        /// main forces, while no team station is under pressure; false when there is none. Production answers it.
        /// </summary>
        public bool TryCopyOutmatchingArmada(ForceComposition armada)
        {
            if (_outmatchingArmada.IsEmpty)
            {
                return false;
            }

            armada.CopyFrom(_outmatchingArmada);
            return true;
        }

        /// <summary>
        /// Late-game situation for this cycle: team station pressure, or an armada threatening a team asset. The
        /// armada the whole own fleet and the team cannot hold at the asset is kept for production.
        /// </summary>
        private void UpdateArmadaSituation(IReadOnlyList<IShipEntity> ships, Vector3 origin, float now)
        {
            bool teamPressure = _stationPressure.HasPressure || _teamPicture.Cooperation.HasDefenseRequest(now);
            _fleet.TeamStationPressure = teamPressure;
            _fleetForce.Clear();
            float fleetValue = 0f;
            int fleetCapitals = 0;
            _group.ReachExcluded.Clear();
            foreach (IShipEntity ship in ships)
            {
                if (!_entityLocator.TryGetEntity(ship.EntityId, out IEntity entity) || entity.Status.IsDestroyed ||
                    !entity.Status.HasUnits)
                {
                    continue;
                }

                _forceBuilder.AddUnit(_fleetForce, entity);
                UnitTypeId unitType = entity.GetFacade<IUnitTypeFacade>().UnitTypeId;
                fleetValue += _forceBuilder.GetProfile(unitType).Price;
                _group.ReachExcluded.Add(entity.Id);
                if (_faction.CurrentLevel >= 4 && unitType.IsShip &&
                    _faction.IsAssaultCapital(unitType.ShipType, entity.Status.ShipClass))
                {
                    fleetCapitals++;
                }
            }
            _fleet.FleetAssaultCapitals = fleetCapitals;
            PlayerId focusEnemy = _targets.FindFocusEnemy(origin);
            // Updates the group's own and hostile income estimates the reach ratings below read.
            _group.GetHostileEconomyPressure(focusEnemy);
            _group.UpdateReinforcementCredits(_fleet.OwnReinforcement);
            // S3 / S4: production has nothing left to spend on but the fleet; whether the fleet goes is its strength.
            bool spendsOnFleet = _faction.IsAtUnitCap || _faction.HasAssaultSurplus;
            _fleet.EndGameSituation = spendsOnFleet && _faction.IsAtTopLevel;
            IEntity hostileBase = spendsOnFleet
                ? _targets.FindClosestEntity(SpaceStationRoles.IsPlayerBase, owner => owner == focusEnemy, origin) : null;
            _fleet.PressSituation = hostileBase != null && !_fleetForce.IsEmpty &&
                EnemyStrategicContextBuilder.ClampAdvantage(_fleet.GetTradeCorrection(focusEnemy, _playerRoster, now) *
                    _group.RateReachAt(_fleetForce, fleetValue,
                        hostileBase.GetFacade<IEntityTransformFacade>().Transform.position, false)) >=
                EnemyAiDifficultyProfile.Get(_owner.Difficulty).RequiredAttackRatio;
            HostileArmada worst = null;
            float advantage = float.PositiveInfinity;
            foreach (HostileArmada armada in _teamPicture.Armadas)
            {
                if (!armada.ThreatensHeldAsset ||
                    !EnemyStrikeRules.IsArmada(armada, CombatMatchup.Advantage(_fleetForce, armada.Strength)))
                {
                    continue;
                }

                float value = _group.RateReachAt(_fleetForce, fleetValue, armada.AssetPosition, true);
                if (value >= advantage)
                {
                    continue;
                }

                worst = armada;
                advantage = value;
            }
            _fleet.LateGameSituation = teamPressure || worst != null;
            _outmatchingArmada.Clear();
            if (!teamPressure && worst != null &&
                advantage < EnemyAiDifficultyProfile.Get(_owner.Difficulty).RetreatAdvantage)
            {
                _outmatchingArmada.CopyFrom(worst.Strength);
            }
        }
    }
}
