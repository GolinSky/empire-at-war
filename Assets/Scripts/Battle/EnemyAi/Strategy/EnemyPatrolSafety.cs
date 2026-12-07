using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Players;
using UnityEngine;
using static EmpireAtWar.Battle.Navigation.FormationConversion;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>A lone patrol avoids known weapon reach instead of borrowing the main fleet's combat strength.</summary>
    public sealed class EnemyPatrolSafety
    {
        private const float UNKNOWN_REACH = 500f;
        private const float REACH_MARGIN = 100f;
        private readonly HostileIntelModel _intel;
        private readonly EnemyPatrolMemory _memory;
        private readonly IEntityLocator _entities;
        private readonly IPlayerRoster _players;
        private readonly PlayerSlot _owner;
        private readonly IShipNavigationService _navigation;
        private readonly IMapModelObserver _map;
        private readonly IBattleAreaService _areas;
        private readonly ForceCompositionBuilder _forces;
        private readonly ForceComposition _ownForce = new ForceComposition();
        private readonly ForceComposition _threatForce = new ForceComposition();

        public EnemyPatrolSafety(TeamIntelRegistry registry, IEntityLocator entities, IPlayerRoster players,
            PlayerSlot owner, IShipNavigationService navigation, IMapModelObserver map, IBattleAreaService areas,
            ForceCompositionBuilder forces)
        {
            _intel = registry.Get(owner.Team);
            _memory = registry.GetPatrol(owner.Team);
            _entities = entities;
            _players = players;
            _owner = owner;
            _navigation = navigation;
            _map = map;
            _areas = areas;
            _forces = forces;
        }

        /// <summary>No hostile spawn block circle (station, relay or structure) covers the point.</summary>
        public bool IsOutsideHostileBlock(Vector3 point) => !_areas.IsBlocked(_owner.Id, point);

        /// <summary>A ship can reach <paramref name="destination"/> and may stand there; no threat check.</summary>
        public bool IsReachable(Vector3 origin, Vector3 destination, float clearance) =>
            !_areas.IsBlocked(_owner.Id, destination) &&
            _navigation.IsPositionClear(destination, clearance, includeReservations: false) &&
            _navigation.IsReachable(origin, destination, clearance, ShipHullSpan.Unbounded, _map.SizeRange);

        public bool IsObjectiveSafe(long unitId, Vector3 origin, Vector3 destination, float clearance, bool ship,
            bool raiding = false)
        {
            if (!raiding && _areas.IsBlocked(_owner.Id, destination))
            {
                return false;
            }

            if (ship && (!_navigation.IsPositionClear(destination, clearance, includeReservations: false) ||
                !_navigation.IsReachable(origin, destination, clearance, ShipHullSpan.Unbounded, _map.SizeRange)))
            {
                return false;
            }

            _forces.BuildKnown(_threatForce, _intel, BattleClock.CurrentElapsed, sighting =>
            {
                if (!_players.IsHostile(_owner.Id, sighting.Owner))
                {
                    return false;
                }

                float reach = UNKNOWN_REACH;
                if (_entities.TryGetEntity(sighting.EntityId, out IEntity entity) &&
                    entity.TryGetFacade(out IUnitCombatObserverFacade combat))
                {
                    reach = combat.WeaponRange;
                }

                return DistanceToSegment(ToVector(sighting.Position), origin, destination) < reach + REACH_MARGIN;
            });
            if (!_threatForce.IsEmpty)
            {
                _ownForce.Clear();
                _forces.AddUnit(_ownForce, _entities.GetEntity(unitId));
                if (CombatMatchup.Advantage(_ownForce, _threatForce) <=
                    EnemyAiDifficultyProfile.Get(_owner.Difficulty).RetreatAdvantage)
                {
                    return false;
                }
            }
            foreach (EnemyPatrolPoint point in _memory.Entries)
            {
                if (!point.Id.StartsWith("structure:"))
                {
                    continue;
                }

                long id = long.Parse(point.Id.Substring("structure:".Length));
                if (raiding && _intel.TryGetMine(id, out _))
                {
                    continue;
                }

                float reach = _entities.TryGetEntity(id, out IEntity entity) &&
                    entity.TryGetFacade(out IUnitCombatObserverFacade combat) ? combat.WeaponRange : UNKNOWN_REACH;
                if (DistanceToSegment(ToVector(point.Position), origin, destination) < reach + REACH_MARGIN)
                {
                    return false;
                }
            }
            // Station locations are public map knowledge, including under fog.
            foreach (IEntity entity in _entities.Entities)
            {
                if (!entity.IsPlayerBase() || entity.Status.IsDestroyed ||
                    !_players.IsHostile(_owner.Id, entity.Owner))
                {
                    continue;
                }

                float reach = entity.TryGetFacade(out IUnitCombatObserverFacade combat) ? combat.WeaponRange : UNKNOWN_REACH;
                if (DistanceToSegment(entity.GetFacade<IEntityTransformFacade>().Transform.position,
                        origin, destination) < reach + REACH_MARGIN)
                {
                    return false;
                }
            }
            return true;
        }

        private static float DistanceToSegment(Vector3 point, Vector3 from, Vector3 to)
        {
            Vector3 segment = to - from;
            segment.y = 0f;
            Vector3 offset = point - from;
            offset.y = 0f;
            float t = segment.sqrMagnitude > 0f ? Mathf.Clamp01(Vector3.Dot(offset, segment) / segment.sqrMagnitude) : 0f;
            return (offset - segment * t).magnitude;
        }
    }
}
