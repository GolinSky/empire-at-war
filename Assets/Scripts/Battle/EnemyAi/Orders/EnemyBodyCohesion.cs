using static EmpireAtWar.Battle.Navigation.FormationConversion;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Orders;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// <see cref="EnemyTaskForceExecutor"/>'s body cohesion: splits the ships into the main body around its anchor and
    /// the stragglers, rallies stragglers and support ships to the anchor, holds uncommitted ships at the gather point
    /// and flies transfers as a convoy.
    /// </summary>
    internal sealed class EnemyBodyCohesion
    {
        private readonly EnemyTaskForceMemory _memory;
        private readonly IUnitOrderService _unitOrderService;
        private readonly AiOrderDeduplicator _orderFilter;
        private readonly List<FormationPoint> _cohesionPoints = new List<FormationPoint>();
        private readonly List<float> _cohesionRadii = new List<float>();
        private readonly List<IShipEntity> _anchorHold = new List<IShipEntity>(1);
        private readonly List<IShipEntity> _guardShips = new List<IShipEntity>();
        private Vector3? _transitVia;
        private Vector3 _transitDestination;

        internal EnemyBodyCohesion(EnemyTaskForceMemory memory, IUnitOrderService unitOrderService,
            AiOrderDeduplicator orderFilter)
        {
            _memory = memory;
            _unitOrderService = unitOrderService;
            _orderFilter = orderFilter;
        }

        /// <summary>
        /// Splits the first <paramref name="count"/> ships into the main body around the anchor and the stragglers.
        /// Returns the anchor ship: the memory's leader (P4 flagship) when it is among them, else the ship with the most
        /// mates.
        /// </summary>
        internal IShipEntity SplitBody(IReadOnlyList<IShipEntity> ships, int count)
        {
            _memory.Body.Clear();
            _memory.Stragglers.Clear();
            _cohesionPoints.Clear();
            _cohesionRadii.Clear();
            for (int i = 0; i < count; i++)
            {
                _cohesionPoints.Add(ToPoint(ships[i].WorldPosition));
                _cohesionRadii.Add(ships[i].NavigationRadius);
            }
            int heldIndex = -1;
            int leaderIndex = -1;
            for (int i = 0; i < count; i++)
            {
                if (ships[i] == _memory.HeldAnchor)
                {
                    heldIndex = i;
                }

                if (ships[i] == _memory.Leader)
                {
                    leaderIndex = i;
                }
            }

            // P4: the leader (the main force's flagship) is the anchor the others gather on and move with.
            int anchorIndex = leaderIndex >= 0 ? leaderIndex
                : FleetCohesion.FindAnchor(_cohesionPoints, _cohesionRadii, FleetCohesion.RADIUS, heldIndex);
            _memory.HeldAnchor = ships[anchorIndex];
            FormationPoint anchorPoint = _cohesionPoints[anchorIndex];
            for (int i = 0; i < count; i++)
            {
                IShipEntity ship = ships[i];
                bool inBody = FleetCohesion.IsInBody(anchorPoint, _cohesionRadii[anchorIndex], _cohesionPoints[i],
                    _cohesionRadii[i], FleetCohesion.RADIUS, _memory.BodyMembers.Contains(ship));
                (inBody ? _memory.Body : _memory.Stragglers).Add(ship);
            }
            _memory.BodyMembers.Clear();
            _memory.BodyMembers.UnionWith(_memory.Body);
            return ships[anchorIndex];
        }

        internal void RallyBody(EnemyStrategicContext context, IShipEntity anchor, Vector3? gatherPoint = null)
        {
            if (gatherPoint.HasValue)
            {
                _anchorHold.Clear();
                _anchorHold.Add(anchor);
                HoldAtPoint(context, _anchorHold, 0, gatherPoint.Value);
            }
            else if (anchor.CurrentOrder != UnitOrderType.None)
            {
                _unitOrderService.IssueStop(new[] { context.Receivers[anchor] });
            }

            _memory.SupportShips.Clear();
            foreach (IShipEntity ship in _memory.Body)
            {
                if (ship != anchor)
                {
                    _memory.SupportShips.Add(ship);
                }
            }

            GuardSupport(context, _memory.SupportShips, anchor);
            RallyStragglers(context, anchor, releaseBody: false);
        }

        /// <summary>Stragglers guard the anchor; a guard order is re-issued only when the anchor changes.</summary>
        internal void RallyStragglers(EnemyStrategicContext context, IShipEntity anchor, bool releaseBody = true)
        {
            if (releaseBody)
            {
                foreach (IShipEntity ship in _memory.Body)
                {
                    _memory.RallyAnchors.Remove(ship);
                }
            }

            List<IEntity> receivers = new List<IEntity>();
            foreach (IShipEntity ship in _memory.Stragglers)
            {
                if (_memory.RallyAnchors.TryGetValue(ship, out IShipEntity current) && current == anchor &&
                    ship.CurrentOrder == UnitOrderType.Guard)
                {
                    continue;
                }

                _memory.RallyAnchors[ship] = anchor;
                receivers.Add(context.Receivers[ship]);
            }
            if (receivers.Count > 0)
            {
                _unitOrderService.IssueGuard(receivers, context.Receivers[anchor]);
            }
        }

        internal void GuardSupport(EnemyStrategicContext context, IReadOnlyList<IShipEntity> ships, IShipEntity anchor)
        {
            List<IEntity> receivers = new List<IEntity>();
            foreach (IShipEntity ship in ships)
            {
                if (_memory.RallyAnchors.TryGetValue(ship, out IShipEntity current) && current == anchor &&
                    ship.CurrentOrder == UnitOrderType.Guard)
                {
                    continue;
                }

                _memory.RallyAnchors[ship] = anchor;
                receivers.Add(context.Receivers[ship]);
            }
            if (receivers.Count > 0)
            {
                _unitOrderService.IssueGuard(receivers, context.Receivers[anchor]);
            }
        }

        // Guarding and holding share one bookkeeping: a ship sent to the point by Hold keeps it under GuardSite (W49).
        internal void ExecuteSiteGuard(EnemyStrategicContext context, List<IShipEntity> excluded = null)
        {
            _guardShips.Clear();
            foreach (IShipEntity ship in context.Ships)
            {
                if (excluded != null && excluded.Contains(ship))
                {
                    continue;
                }

                _memory.Body.Add(ship);
                _guardShips.Add(ship);
            }
            HoldAtPoint(context, _guardShips, 0, context.GuardPosition.Value);
            context.OrderDestination = context.GuardPosition;
        }

        /// <summary>
        /// Main-force ships outside the committed share hold at the group's gather point (attack-move), or guard the
        /// body's anchor when the group has none: never order <c>None</c> away from a hold point (W31).
        /// </summary>
        internal void HoldUncommitted(EnemyStrategicContext context, IReadOnlyList<IShipEntity> ships, int start,
            IShipEntity anchor)
        {
            _memory.LostShips.Clear();
            foreach (IShipEntity ship in _memory.HoldPoints.Keys)
            {
                if (!context.Receivers.ContainsKey(ship))
                {
                    _memory.LostShips.Add(ship);
                }
            }

            foreach (IShipEntity ship in _memory.LostShips)
            {
                _memory.HoldPoints.Remove(ship);
            }

            for (int i = 0; i < start; i++)
            {
                _memory.HoldPoints.Remove(ships[i]);
            }

            if (start >= ships.Count)
            {
                return;
            }

            if (!context.GuardPosition.HasValue)
            {
                _memory.SupportShips.Clear();
                for (int i = start; i < ships.Count; i++)
                {
                    _memory.HoldPoints.Remove(ships[i]);
                    _memory.SupportShips.Add(ships[i]);
                }
                GuardSupport(context, _memory.SupportShips, anchor);
                return;
            }
            HoldAtPoint(context, ships, start, context.GuardPosition.Value);
        }

        /// <summary>
        /// Ships from <paramref name="start"/> on attack-move to <paramref name="point"/>; one that holds there already
        /// (on its way there, or arrived and idle or fighting) is left alone (W31, W55). A point moved less than
        /// <see cref="EnemyTaskForceExecutor.ORDER_POINT_KEEP_DISTANCE"/> counts as the same, so a ship keeps its order
        /// and arrives (W49).
        /// </summary>
        internal void HoldAtPoint(EnemyStrategicContext context, IReadOnlyList<IShipEntity> ships, int start, Vector3 point,
            string path = "path=hold")
        {
            List<IEntity> receivers = null;
            for (int i = start; i < ships.Count; i++)
            {
                IShipEntity ship = ships[i];
                _memory.RallyAnchors.Remove(ship);
                bool holding = _memory.HoldPoints.TryGetValue(ship, out Vector3 previous) &&
                    EnemyZoneGeometry.PlanarDistance(previous, point) <= EnemyTaskForceExecutor.ORDER_POINT_KEEP_DISTANCE &&
                    (ship.CurrentOrder == UnitOrderType.AttackMove && _orderFilter.WasLastSent(context.Receivers[ship],
                         UnitOrderType.AttackMove, previous, AiOrderDeduplicator.SAME_POINT_DISTANCE) ||
                     ship.CurrentOrder is UnitOrderType.None or UnitOrderType.Attack &&
                     EnemyZoneGeometry.PlanarDistance(ship.WorldPosition, point) <= FleetCohesion.RADIUS + ship.NavigationRadius);
                if (holding)
                {
                    continue;
                }
                // The point a ship was last sent to stays its hold point until it is sent again.
                _memory.HoldPoints[ship] = point;
                (receivers ??= new List<IEntity>()).Add(context.Receivers[ship]);
            }
            if (receivers != null)
            {
                using (ShipOrderTelemetry.Detail(path))
                {
                    _unitOrderService.IssueAttackMove(receivers, point, MovePace.Transit);
                }
            }
        }

        /// <summary>
        /// Ships from <paramref name="start"/> on with no task attack-move to the group's gather point and hold there:
        /// never order <c>None</c> away from a hold point (W55). Only a group without a gather point stops them.
        /// </summary>
        internal void StopRemaining(EnemyStrategicContext context,
            IReadOnlyList<IShipEntity> ships, int start)
        {
            if (context.GuardPosition.HasValue)
            {
                HoldAtPoint(context, ships, start, context.GuardPosition.Value);
                return;
            }
            List<IEntity> idleCandidates = new List<IEntity>();
            for (int i = start; i < ships.Count; i++)
            {
                if (ships[i].CurrentOrder != UnitOrderType.None)
                {
                    idleCandidates.Add(context.Receivers[ships[i]]);
                }
            }

            if (idleCandidates.Count > 0)
            {
                _unitOrderService.IssueStop(idleCandidates);
            }
        }

        /// <summary>
        /// G6: a transfer flies as a convoy (formation pace) that fires in passing and stops only for a blocking force.
        /// The first leg goes round known hostiles when the straight route is unsafe; the next order from the waypoint
        /// takes the rest of the way.
        /// </summary>
        internal void IssueTransit(EnemyStrategicContext context, IReadOnlyList<IEntity> receivers, Vector3 destination)
        {
            if (receivers.Count == 0)
            {
                return;
            }

            Vector3 center = Vector3.zero;
            int located = 0;
            for (int i = 0; i < receivers.Count; i++)
            {
                if (!receivers[i].TryGetFacade(out IEntityTransformFacade transform))
                {
                    continue;
                }

                center += transform.Transform.position;
                located++;
            }
            if (located == 0)
            {
                _unitOrderService.IssueAttackMove(receivers, destination, MovePace.Transit);
                return;
            }
            center /= located;
            // A detour keeps its waypoint until the group reaches it: a new one each cycle would re-send the order.
            bool sameLeg = _transitVia.HasValue &&
                EnemyZoneGeometry.PlanarDistance(_transitDestination, destination) <= EnemyTaskForceExecutor.ORDER_POINT_KEEP_DISTANCE &&
                EnemyZoneGeometry.PlanarDistance(center, _transitVia.Value) > FleetCohesion.RADIUS;
            if (!sameLeg)
            {
                Vector3 via = context.RouteVia(center, destination);
                _transitVia = EnemyZoneGeometry.PlanarDistance(via, destination) > EnemyTaskForceExecutor.ORDER_POINT_KEEP_DISTANCE
                    ? via : (Vector3?)null;
                _transitDestination = destination;
            }
            _unitOrderService.IssueAttackMove(receivers, _transitVia ?? destination, MovePace.Transit);
        }

    }
}
