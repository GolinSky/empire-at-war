#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Game.DevBattles
{
    /// <summary>
    /// Gives the orders of a scripted battle: the human's through the HUD's order path; an AI player's line-up moves
    /// through the order service its own AI uses, because the HUD path drops units of other players.
    /// </summary>
    public sealed class ScenarioOrders
    {
        private const string MOVE_API = "IPlayerUnitOrders.IssueMove(receivers, point, MovePace.Formation)";
        private const string ATTACK_MOVE_API = "IPlayerUnitOrders.IssueAttackMove(receivers, point, MovePace.Formation)";
        private const string ATTACK_API = "IPlayerUnitOrders.IssueAttack(receivers, target, MovePace.Formation)";
        private const string STOP_API = "IPlayerUnitOrders.IssueStop(receivers)";
        private const string LINEUP_API = "IPlayerUnitOrders.IssueWaypointMove([one ship], [approach, slot])";
        private const string AI_LINEUP_API = "IUnitOrderService.IssueWaypointMove([one ship], [approach, slot])";
        private const string NO_RECEIVER = "skipped: no ordered ship is alive";
        private const string NO_TARGET = "skipped: the target is destroyed";

        private readonly IEntityLocator _locator;
        private readonly IBattleAreaService _areas;
        private readonly IPlayerUnitOrders _orders;
        private readonly IUnitOrderService _unitOrders;
        private readonly ILocalPlayer _localPlayer;
        private readonly IPlayerRoster _players;

        public ScenarioOrders(IEntityLocator locator, IBattleAreaService areas, IPlayerUnitOrders orders,
            IUnitOrderService unitOrders, ILocalPlayer localPlayer, IPlayerRoster players)
        {
            _locator = locator;
            _areas = areas;
            _orders = orders;
            _unitOrders = unitOrders;
            _localPlayer = localPlayer;
            _players = players;
        }

        /// <summary>Sends one ship of any player through the waypoints; returns the API used.</summary>
        public string MoveAlone(IEntity ship, Vector3[] waypoints)
        {
            var receivers = new[] { ship };
            if (_localPlayer.IsLocal(ship.Owner))
            {
                _orders.IssueWaypointMove(receivers, waypoints);
                return LINEUP_API;
            }

            _unitOrders.IssueWaypointMove(receivers, waypoints);
            return AI_LINEUP_API;
        }

        /// <summary>
        /// Gives one order to all its ships in one call. Without a living receiver or target nothing is ordered: the
        /// record then has no entity ids and its api says why.
        /// </summary>
        public ScenarioManifest.OrderRecord Give(ScenarioFile.OrderSetup order, ScenarioManifest manifest)
        {
            var record = new ScenarioManifest.OrderRecord { kind = order.OrderKind, time = Time.time };
            List<IEntity> receivers = Receivers(order, manifest);
            if (receivers.Count == 0)
            {
                record.api = NO_RECEIVER;
                return record;
            }

            switch (order.OrderKind)
            {
                case ScenarioFile.OrderSetup.MOVE:
                    _orders.IssueMove(receivers, OrderPoint(order, receivers, record), MovePace.Formation);
                    record.api = MOVE_API;
                    break;
                case ScenarioFile.OrderSetup.ATTACK_MOVE:
                    _orders.IssueAttackMove(receivers, OrderPoint(order, receivers, record), MovePace.Formation);
                    record.api = ATTACK_MOVE_API;
                    break;
                case ScenarioFile.OrderSetup.ATTACK:
                    if (!TryFindTarget(order, manifest, out IEntity target))
                    {
                        record.api = NO_TARGET;
                        return record;
                    }

                    Vector3 at = target.GetFacade<IEntityTransformFacade>().Transform.position;
                    record.targetEntityId = target.Id;
                    record.destination = new[] { at.x, at.z };
                    _orders.IssueAttack(receivers, target, MovePace.Formation);
                    record.api = ATTACK_API;
                    break;
                case ScenarioFile.OrderSetup.STOP:
                    _orders.IssueStop(receivers);
                    record.api = STOP_API;
                    break;
                default:
                    throw new ArgumentException("Unknown order kind: " + order.kind);
            }

            record.entityIds = receivers.Select(ship => ship.Id).ToArray();
            return record;
        }

        private List<IEntity> Receivers(ScenarioFile.OrderSetup order, ScenarioManifest manifest)
        {
            var receivers = new List<IEntity>();
            foreach (long id in manifest.Ids(order.ships))
            {
                if (!_locator.TryGetEntity(id, out IEntity ship))
                {
                    continue;
                }

                if (!_localPlayer.IsLocal(ship.Owner))
                {
                    throw new ArgumentException($"Only the human's ships take step orders: {order.ships}");
                }

                receivers.Add(ship);
            }

            return receivers;
        }

        // Mirrors PlayerOrderInputHandler.TryIssueMove: order snap, y = the first receiver's height.
        private Vector3 OrderPoint(ScenarioFile.OrderSetup order, List<IEntity> receivers,
            ScenarioManifest.OrderRecord record)
        {
            var point = new Vector3(order.to[0], 0f, order.to[1]);
            record.snapped = _areas.TryGetOrderSnap(point, out Vector3 center);
            if (record.snapped)
            {
                point = center;
            }

            point.y = receivers[0].GetFacade<IMoveFacade>().WorldPosition.y;
            record.destination = new[] { point.x, point.z };
            return point;
        }

        private bool TryFindTarget(ScenarioFile.OrderSetup order, ScenarioManifest manifest, out IEntity target)
        {
            if (order.target == ScenarioFile.OrderSetup.ENEMY_STATION)
            {
                PlayerId owner = order.targetOwner == 0
                    ? _players.Players.First(player => _localPlayer.IsHostile(player.Id)).Id
                    : new PlayerId(order.targetOwner);
                target = _locator.Entities.FirstOrDefault(entity => entity.Owner == owner && entity.IsPlayerBase() &&
                    !entity.TryGetFacade(out ISecondStationFacade _));
            }
            else
            {
                _locator.TryGetEntity(manifest.Ids(order.target).Single(), out target);
            }

            if (target == null || !OrderEntityStatus.IsAlive(target))
            {
                return false;
            }

            // The HUD attacks enemies only.
            if (!_localPlayer.IsHostile(target.Owner))
            {
                throw new ArgumentException("Not an enemy: " + order.target);
            }

            return true;
        }
    }
}
#endif
