using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using static EmpireAtWar.Battle.Navigation.FormationConversion;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Watches the allied human players for the team: asks the team to defend their pressured stations (L4) and finds
    /// the hostile station they siege (G2). The only writer of <see cref="TeamHumanAllies"/>.
    /// </summary>
    internal sealed class EnemyHumanAllyWatch
    {
        private const float LOCAL_ENGAGEMENT_RADIUS = EnemyStrategicContextBuilder.LOCAL_ENGAGEMENT_RADIUS;

        private readonly PlayerSlot _owner;
        private readonly IPlayerRoster _playerRoster;
        private readonly AiWorldSnapshot _worldSnapshot;
        private readonly TeamAiPicture _teamPicture;
        private readonly ForceCompositionBuilder _forceBuilder;
        private readonly HostileIntelModel _intel;
        private readonly EnemyNearbyForces _nearby;
        private readonly EnemyTargetFinder _targets;
        private readonly TeamHumanAllies _humanAllies;
        private readonly Dictionary<PlayerId, EnemyStationPressureTracker> _humanStationPressure =
            new Dictionary<PlayerId, EnemyStationPressureTracker>();
        private readonly ForceComposition _humanStationAttackers = new ForceComposition();
        private readonly ForceComposition _humanStationDefenders = new ForceComposition();
        private readonly EnemyAllySiegeLatch _siegeLatch = new EnemyAllySiegeLatch();
        private Vector3 _humanStationCenter;
        private Predicate<HostileSighting> _includeHumanStationThreat;

        public EnemyHumanAllyWatch(PlayerSlot owner, IPlayerRoster playerRoster, AiWorldSnapshot worldSnapshot,
            TeamAiPicture teamPicture, ForceCompositionBuilder forceBuilder, HostileIntelModel intel,
            EnemyNearbyForces nearby, EnemyTargetFinder targets, TeamHumanAllies humanAllies)
        {
            _owner = owner;
            _playerRoster = playerRoster;
            _worldSnapshot = worldSnapshot;
            _teamPicture = teamPicture;
            _forceBuilder = forceBuilder;
            _intel = intel;
            _nearby = nearby;
            _targets = targets;
            _humanAllies = humanAllies;
        }

        /// <summary>G2 telemetry: <c>siege=orders|damage|fight;humanShips=n;siegeStation=id</c>.</summary>
        internal string SiegeTelemetry => _siegeLatch.StationId == 0 ? "siege=none" :
            FormattableString.Invariant(
                $"siege={_siegeLatch.Evidence.ToString().Replace(", ", "|").ToLowerInvariant()};humanShips={_siegeLatch.HumanShips};siegeStation={_siegeLatch.StationId}");

        /// <summary>
        /// L4 (2026-11-30 battle): human allies never ask for help, so each AI asks the team on their behalf. A human
        /// ally's station under pressure (losing durability or a visible attacker at it) gets a team defense request
        /// keyed by its owner; the free AI main forces answer it like an AI ally's request.
        /// </summary>
        internal void AssessHumanAllyStations(float now)
        {
            IReadOnlyList<AiWorldSnapshot.Entry> bases = _worldSnapshot.Bases;
            for (int i = 0; i < bases.Count; i++)
            {
                AiWorldSnapshot.Entry station = bases[i];
                if (station.Owner == _owner.Id || !_playerRoster.IsAllied(_owner.Id, station.Owner) ||
                    _playerRoster.Get(station.Owner).IsAi)
                {
                    continue;
                }

                IHealthModelObserver health = station.Entity.Health();
                if (health.IsDestroyed)
                {
                    _teamPicture.Cooperation.ClearDefense(station.Owner);
                    continue;
                }
                if (!_humanStationPressure.TryGetValue(station.Owner, out EnemyStationPressureTracker pressure))
                {
                    _humanStationPressure.Add(station.Owner, pressure = new EnemyStationPressureTracker());
                }

                float maximum = (health.HullPercentage > 0f ? health.Hull / health.HullPercentage : 0f) +
                    (health.ShieldPercentage > 0f ? health.Shields / health.ShieldPercentage : 0f);
                IEntity attacker = _targets.FindStationAttacker(station.Position, now, out _);
                pressure.Update(station.Id, health.Hull + health.Shields, Mathf.Max(maximum, 1f), now,
                    attacker == null ? 0L : attacker.Id);
                // P2: no clear here. This tracker is one AI's view; clearing deleted the request another AI had just
                // written. The request lapses after TeamAiCooperation.STALE_SECONDS once no AI renews it.
                if (!pressure.HasPressure)
                {
                    continue;
                }
                _humanStationCenter = station.Position;
                _includeHumanStationThreat ??= sighting => _playerRoster.IsHostile(_owner.Id, sighting.Owner) &&
                    EnemyZoneGeometry.PlanarDistance(ToVector(sighting.Position), _humanStationCenter) <= LOCAL_ENGAGEMENT_RADIUS;
                _forceBuilder.BuildKnown(_humanStationAttackers, _intel, now, _includeHumanStationThreat);
                _nearby.BuildOwnNear(_humanStationDefenders, station.Position, LOCAL_ENGAGEMENT_RADIUS);
                _teamPicture.Cooperation.RequestDefense(station.Owner, station.Position, now, _humanStationAttackers,
                    _humanStationDefenders);
            }
        }

        /// <summary>
        /// G2 (2026-11-30): the hostile station allied human ships siege, nearest <paramref name="origin"/> first; null
        /// when none. Evidence: attack orders on the station, its platforms or its defenders; fire on the station or a
        /// platform; a sustained fight with defenders in front of it. Reach comes from weapon ranges, not a constant.
        /// Refreshes <see cref="TeamHumanAllies"/>.
        /// </summary>
        internal IEntity FindAllyAssaultStation(Vector3 origin, float now)
        {
            IEntity station = FindSiegedStation(origin, now);
            _humanAllies.SetSiegeStation(_siegeLatch.StationId, _siegeLatch.Evidence);
            return station;
        }

        private IEntity FindSiegedStation(Vector3 origin, float now)
        {
            _humanAllies.ClearShips();
            IReadOnlyList<AiWorldSnapshot.Entry> units = _worldSnapshot.LivingUnits;
            for (int i = 0; i < units.Count; i++)
            {
                AiWorldSnapshot.Entry unit = units[i];
                if (unit.Owner != _owner.Id && unit.UnitTypeId.IsShip && _playerRoster.IsAllied(_owner.Id, unit.Owner) &&
                    !_playerRoster.Get(unit.Owner).IsAi)
                {
                    _humanAllies.AddShip(unit.Entity);
                }
            }
            IEntity latched = null;
            IReadOnlyList<AiWorldSnapshot.Entry> bases = _worldSnapshot.Bases;
            for (int i = 0; i < bases.Count && _humanAllies.Ships.Count > 0; i++)
            {
                AiWorldSnapshot.Entry station = bases[i];
                if (!_playerRoster.IsHostile(_owner.Id, station.Owner) || station.Entity.Status.IsDestroyed)
                {
                    continue;
                }

                AllySiegeEvidence evidence = GetSiegeEvidence(station, out int humanShips);
                _siegeLatch.Observe(station.Id, evidence, humanShips, EnemyZoneGeometry.PlanarDistance(origin, station.Position), now);
                if (station.Id == _siegeLatch.StationId)
                {
                    latched = station.Entity;
                }
            }
            long siegeId = _siegeLatch.Resolve(now);
            if (siegeId == 0)
            {
                return null;
            }

            if (latched != null && latched.Id == siegeId)
            {
                return latched;
            }

            for (int i = 0; i < bases.Count; i++)
            {
                if (bases[i].Id == siegeId)
                {
                    return bases[i].Entity;
                }
            }

            return null;
        }

        private AllySiegeEvidence GetSiegeEvidence(AiWorldSnapshot.Entry station, out int humanShips)
        {
            AllySiegeEvidence evidence = AllySiegeEvidence.None;
            humanShips = 0;
            float hullRadius = station.Entity.TryGetFacade(out IStationHullFacade hull)
                ? hull.GetHullRadius(station.Position) : 0f;
            float stationReach = EnemyTeamAssaultStaging.GetWeaponRange(station.Entity);
            IReadOnlyList<IEntity> ships = _humanAllies.Ships;
            for (int i = 0; i < ships.Count; i++)
            {
                IEntity human = ships[i];
                AllySiegeEvidence shipEvidence = AllySiegeEvidence.None;
                bool hasCombat = human.TryGetFacade(out IUnitCombatObserverFacade combat);
                if (hasCombat && HasStationAttackOrderInRadar(human, combat, station, hullRadius, stationReach))
                {
                    shipEvidence |= AllySiegeEvidence.Orders;
                }

                if (hasCombat && combat.Target != null &&
                    IsStationSide(combat.Target, station, hullRadius, stationReach, out float targetDistance))
                {
                    if (IsStationOrPlatform(combat.Target, station))
                    {
                        shipEvidence |= AllySiegeEvidence.Damage;
                    }
                    else if (EnemyZoneGeometry.PlanarDistance(human.GetFacade<IEntityTransformFacade>().Transform.position,
                                 station.Position) >= targetDistance)
                    {
                        shipEvidence |= AllySiegeEvidence.Fight;
                    }
                }
                if (shipEvidence == AllySiegeEvidence.None)
                {
                    continue;
                }

                evidence |= shipEvidence;
                humanShips++;
            }
            return evidence;
        }

        /// <summary>
        /// The station itself, or a hostile unit of its owner's team inside its own or the station's weapon reach of the
        /// station hull (a platform or a defender).
        /// </summary>
        private bool HasStationAttackOrderInRadar(IEntity human, IUnitCombatObserverFacade combat,
            AiWorldSnapshot.Entry station, float hullRadius, float stationReach)
        {
            if (!human.TryGetFacade(out IUnitOrderObserverFacade orders) ||
                orders.CurrentOrder != UnitOrderType.Attack || orders.AttackTarget == null)
            {
                return false;
            }
            float distance = EnemyZoneGeometry.PlanarDistance(
                human.GetFacade<IEntityTransformFacade>().Transform.position, station.Position);
            return distance <= hullRadius + stationReach + combat.RadarRange &&
                IsStationSide(orders.AttackTarget, station, hullRadius, stationReach, out _);
        }

        private static bool IsStationOrPlatform(IEntity target, AiWorldSnapshot.Entry station) =>
            target == station.Entity ||
            target.TryGetFacade(out IStructureKindFacade kind) && kind.Kind == StructureKind.DefendPlatform;

        private bool IsStationSide(IEntity target, AiWorldSnapshot.Entry station, float hullRadius, float stationReach,
            out float distance)
        {
            distance = 0f;
            if (target == station.Entity)
            {
                return true;
            }

            if (target.Status.IsDestroyed || !_playerRoster.IsHostile(_owner.Id, target.Owner) ||
                !_playerRoster.IsAllied(station.Owner, target.Owner) ||
                !target.TryGetFacade(out IEntityTransformFacade transform))
            {
                return false;
            }

            distance = EnemyZoneGeometry.PlanarDistance(transform.Transform.position, station.Position);
            return distance <= hullRadius + Mathf.Max(stationReach, EnemyTeamAssaultStaging.GetWeaponRange(target));
        }
    }
}
