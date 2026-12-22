using static EmpireAtWar.Battle.Navigation.FormationConversion;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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
        private readonly List<IShipEntity> _holdOrders = new List<IShipEntity>();
        private readonly List<IShipEntity> _newHolds = new List<IShipEntity>();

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
        /// and arrives (W49). A long way past a known hostile fleet goes through a waypoint beside it first
        /// (<see cref="PickHoldVia"/>); each ship keeps that waypoint until it has passed it.
        /// </summary>
        internal void HoldAtPoint(EnemyStrategicContext context, IReadOnlyList<IShipEntity> ships, int start, Vector3 point,
            string path = "path=hold")
        {
            _holdOrders.Clear();
            _newHolds.Clear();
            for (int i = start; i < ships.Count; i++)
            {
                IShipEntity ship = ships[i];
                _memory.RallyAnchors.Remove(ship);
                bool sameHold = _memory.HoldPoints.TryGetValue(ship, out (Vector3 Point, Vector3? Via) hold) &&
                    EnemyZoneGeometry.PlanarDistance(hold.Point, point) <= EnemyTaskForceExecutor.ORDER_POINT_KEEP_DISTANCE;
                bool passedVia = sameHold && hold.Via.HasValue && HasPassedVia(context, ship, hold.Via.Value);
                bool holding = sameHold && !passedVia &&
                    (ship.CurrentOrder == UnitOrderType.AttackMove && _orderFilter.WasLastSent(context.Receivers[ship],
                         UnitOrderType.AttackMove, hold.Via ?? hold.Point, AiOrderDeduplicator.SAME_POINT_DISTANCE) ||
                     ship.CurrentOrder is UnitOrderType.None or UnitOrderType.Attack && IsAtPoint(ship, point));
                if (holding)
                {
                    continue;
                }
                // The point a ship was last sent to stays its hold point until it is sent again.
                _memory.HoldPoints[ship] = (point, sameHold && !passedVia ? hold.Via : null);
                _holdOrders.Add(ship);
                if (!sameHold && !IsFighting(context.Receivers[ship]))
                {
                    _newHolds.Add(ship);
                }
            }

            if (_holdOrders.Count == 0)
            {
                return;
            }

            if (_newHolds.Count > 0)
            {
                PickHoldVia(context, point);
            }

            foreach (IGrouping<Vector3?, IShipEntity> leg in _holdOrders.GroupBy(ship => _memory.HoldPoints[ship].Via))
            {
                using (ShipOrderTelemetry.Detail(path + ViaDetail(leg.Key)))
                {
                    _unitOrderService.IssueAttackMove(leg.Select(ship => context.Receivers[ship]).ToList(),
                        leg.Key ?? point, MovePace.Transit);
                }
            }
        }

        /// <summary>
        /// Ships newly sent to the hold point share one detour from their center. A ship already past the middle of
        /// that way, where the waypoint stands, flies straight.
        /// </summary>
        private void PickHoldVia(EnemyStrategicContext context, Vector3 point)
        {
            Vector3 center = Vector3.zero;
            foreach (IShipEntity ship in _newHolds)
            {
                center += ship.WorldPosition;
            }

            center /= _newHolds.Count;
            Vector3? via = PickVia(context, center, point);
            if (!via.HasValue)
            {
                return;
            }

            float middle = EnemyZoneGeometry.PlanarDistance(center, point) * 0.5f;
            foreach (IShipEntity ship in _newHolds)
            {
                if (EnemyZoneGeometry.PlanarDistance(ship.WorldPosition, point) > middle)
                {
                    _memory.HoldPoints[ship] = (point, via);
                }
            }
        }

        /// <summary>
        /// The ship flies through the waypoint: within reach of it, it goes on by itself and never waits for the others.
        /// One whose formation slot lies farther out has passed once its order there ended.
        /// </summary>
        private bool HasPassedVia(EnemyStrategicContext context, IShipEntity ship, Vector3 via) =>
            IsAtPoint(ship, via) || ship.CurrentOrder == UnitOrderType.None && _orderFilter.WasLastSent(
                context.Receivers[ship], UnitOrderType.AttackMove, via, AiOrderDeduplicator.SAME_POINT_DISTANCE);

        private static bool IsAtPoint(IShipEntity ship, Vector3 point) =>
            EnemyZoneGeometry.PlanarDistance(ship.WorldPosition, point) <= FleetCohesion.RADIUS + ship.NavigationRadius;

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
            Vector3? via = KeepTransitVia(context, center / located, destination);
            _unitOrderService.IssueAttackMove(receivers, via ?? destination, MovePace.Transit);
        }

        /// <summary>
        /// The ships fly round a known hostile fleet before they strike <paramref name="target"/>. False when they
        /// strike now: the way is open or short, the waypoint is behind them, or all of them fight already. A fighting
        /// ship keeps its order.
        /// </summary>
        internal bool TryIssueStrikeDetour(EnemyStrategicContext context, IReadOnlyList<IShipEntity> ships, IEntity target)
        {
            Vector3 center = Vector3.zero;
            List<IEntity> receivers = new List<IEntity>(ships.Count);
            foreach (IShipEntity ship in ships)
            {
                IEntity receiver = context.Receivers[ship];
                if (IsFighting(receiver))
                {
                    continue;
                }

                center += ship.WorldPosition;
                receivers.Add(receiver);
            }
            if (receivers.Count == 0)
            {
                return false;
            }

            Vector3? via = KeepTransitVia(context, center / receivers.Count,
                target.GetFacade<IEntityTransformFacade>().Transform.position, target);
            if (!via.HasValue)
            {
                return false;
            }

            // An attack-move to the waypoint is not one to the target: the strike after it orders every ship afresh.
            _memory.StateSlots.Clear();
            foreach (IShipEntity ship in ships)
            {
                _memory.OverflowTargets.Remove(ship);
            }

            using (ShipOrderTelemetry.Detail("path=strikeApproach" + ViaDetail(via)))
            {
                _unitOrderService.IssueAttackMove(receivers, via.Value, MovePace.Transit);
            }

            return true;
        }

        /// <summary>
        /// The waypoint of the running leg to the target (or the destination), else a new one; null to fly straight. A
        /// detour keeps its waypoint until the group reaches it: a new one each cycle would re-send the order.
        /// </summary>
        private Vector3? KeepTransitVia(EnemyStrategicContext context, Vector3 center, Vector3 destination,
            IEntity target = null)
        {
            bool sameLeg = _memory.TransitLeg is { } leg && leg.Target == target &&
                (target != null || EnemyZoneGeometry.PlanarDistance(leg.Destination, destination) <=
                    EnemyTaskForceExecutor.ORDER_POINT_KEEP_DISTANCE) &&
                EnemyZoneGeometry.PlanarDistance(center, leg.Via) > FleetCohesion.RADIUS;
            if (!sameLeg)
            {
                Vector3? via = PickVia(context, center, destination);
                _memory.TransitLeg = via.HasValue ? (via.Value, destination, target) : null;
            }

            return _memory.TransitLeg?.Via;
        }

        private static Vector3? PickVia(EnemyStrategicContext context, Vector3 center, Vector3 destination)
        {
            Vector3 via = context.RouteVia(center, destination);
            return EnemyZoneGeometry.PlanarDistance(via, destination) > EnemyTaskForceExecutor.ORDER_POINT_KEEP_DISTANCE
                ? via : (Vector3?)null;
        }

        private static bool IsFighting(IEntity receiver) =>
            receiver.TryGetFacade(out IShipEngagementFacade fight) && fight.TryGetNearestEnemyInHeldReach(out _);

        /// <summary>End of an order's telemetry detail; no comma, the detail is an unquoted CSV field.</summary>
        private static string ViaDetail(Vector3? via) => via.HasValue
            ? string.Format(CultureInfo.InvariantCulture, "; via=({0:F0} {1:F0})", via.Value.x, via.Value.z) : "";

    }
}
