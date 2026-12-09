using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// P6 (user 2026-12-09: "can be used for scouting if a lot of enemies there - it has invisibility"): the faction's
    /// cloaked scout ship (<see cref="IEnemyStealthScoutShip"/>) belongs to no fleet group. It flies to the hostile-held
    /// zone where the most hostile ships were last seen long ago (<see cref="EnemyPatrolService.TryGetStealthScoutTarget"/>),
    /// then to the next once it has seen it. It moves and never attacks; the AI's ability decider keeps it cloaked while
    /// hostiles are near (<see cref="IEnemyHiddenShips"/>). Hit with its cloak down, it keeps to the points the patrol
    /// safety calls safe for <see cref="FLEE_HOLD_SECONDS"/>, as the patrol corvette does.
    /// </summary>
    public sealed class EnemyStealthScout : IEnemyHiddenShips
    {
        /// <summary>Rule 8: a scout that fled keeps to safe points this long before it scouts again.</summary>
        public const float FLEE_HOLD_SECONDS = 20f;

        private readonly EnemyPatrolService _patrol;
        private readonly EnemyPatrolSafety _safety;
        private readonly IEnemyStealthScoutShip _scoutShip;
        private readonly IEntityLocator _entities;
        private readonly IUnitOrderService _orders;
        private readonly PlayerSlot _owner;
        private IShipEntity _ship;
        private string _unitKey;
        private string _targetId;
        private Vector3 _ordered;
        private bool _hasOrdered;
        private float _lastHealth;
        private float _fleeUntil = float.NegativeInfinity;

        public EnemyStealthScout(EnemyPatrolService patrol, EnemyPatrolSafety safety, IEnemyStealthScoutShip scoutShip,
            IEntityLocator entities, IUnitOrderService orders, PlayerSlot owner)
        {
            _patrol = patrol;
            _safety = safety;
            _scoutShip = scoutShip;
            _entities = entities;
            _orders = orders;
            _owner = owner;
        }

        public bool StaysHidden(long entityId) => _ship != null && _ship.EntityId == entityId;

        /// <summary>Picks and orders the scout for this cycle.</summary>
        /// <returns>The scout ship, kept out of every group; null when the faction has none or none is alive.</returns>
        public IShipEntity Select(IReadOnlyList<IShipEntity> ships)
        {
            if (!_scoutShip.TryGetStealthScout(out ShipType scoutType))
            {
                return null;
            }

            IShipEntity found = null;
            bool kept = false;
            for (int i = 0; i < ships.Count; i++)
            {
                kept |= ships[i] == _ship;
                if (found == null && IsScout(ships[i], scoutType))
                {
                    found = ships[i];
                }
            }

            if (_ship != null && !kept)
            {
                Log("lost", _targetId, 0, "gone");
                _patrol.Release(_unitKey);
                _ship = null;
            }

            if (_ship == null)
            {
                if (found == null)
                {
                    return null;
                }

                Assign(found);
            }

            Act(_entities.GetEntity(_ship.EntityId));
            return _ship;
        }

        private void Assign(IShipEntity ship)
        {
            _ship = ship;
            _unitKey = $"stealthScout:{ship.EntityId}";
            _targetId = null;
            _hasOrdered = false;
            _lastHealth = float.MaxValue;
            _fleeUntil = float.NegativeInfinity;
            Log("assigned", null, 0, "stealthScout");
        }

        private void Act(IEntity entity)
        {
            float now = BattleClock.CurrentElapsed;
            IHealthModelObserver health = entity.Health();
            float points = health.Hull + health.Shields;
            bool underFire = points < _lastHealth && !entity.IsCloaked();
            _lastHealth = points;
            Vector3 origin = _ship.WorldPosition;
            float clearance = _ship.NavigationRadius;
            if (underFire && now >= _fleeUntil)
            {
                _fleeUntil = now + FLEE_HOLD_SECONDS;
                Log("fled", _targetId, 0, "hitUncloaked");
                _targetId = null;
            }

            if (now < _fleeUntil)
            {
                // The patrol corvette's way out: the stalest point the patrol safety calls safe.
                if (_patrol.TryGetTarget(_unitKey, origin,
                        point => _safety.IsObjectiveSafe(_ship.EntityId, origin, point, clearance, true), out Vector3 safe))
                {
                    Order(entity, safe);
                }

                return;
            }

            if (!_patrol.TryGetStealthScoutTarget(_targetId, point => _safety.IsReachable(origin, point, clearance),
                    out string targetId, out Vector3 target, out int staleShips))
            {
                if (_targetId != null)
                {
                    Log(_patrol.WasJustSeen(_targetId) ? "arrived" : "released", _targetId, 0, "noHostileZone");
                    _targetId = null;
                }

                return;
            }

            if (targetId != _targetId)
            {
                if (_targetId != null)
                {
                    Log(_patrol.WasJustSeen(_targetId) ? "arrived" : "released", _targetId, 0, "next");
                }

                _targetId = targetId;
                Log("target", targetId, staleShips, staleShips > 0 ? "staleHostileShips" : "stalestHostileZone");
            }

            Order(entity, target);
        }

        // Re-issuing the same move every decision rebuilt the route and braked the ship each time (patrol corvette).
        private void Order(IEntity entity, Vector3 point)
        {
            if (_hasOrdered && _ordered == point && _ship.CurrentOrder == UnitOrderType.Move)
            {
                return;
            }

            using (ShipOrderTelemetry.Issue("stealthScout"))
            {
                _orders.IssueMove(new[] { entity }, point);
            }

            _ordered = point;
            _hasOrdered = true;
        }

        private bool IsScout(IShipEntity ship, ShipType scoutType) =>
            _entities.TryGetEntity(ship.EntityId, out IEntity entity) &&
            entity.TryGetFacade(out IUnitTypeFacade unit) && unit.UnitTypeId.IsShip &&
            unit.UnitTypeId.ShipType == scoutType;

        private void Log(string change, string target, int staleShips, string reason) =>
            EnemyAiTelemetry.RecordEvent(_owner.Id, _owner.Faction, "stealthScout", FormattableString.Invariant(
                $"event={change};ship={_ship.EntityId};target={target ?? "none"};staleShips={staleShips};reason={reason}"));
    }
}
