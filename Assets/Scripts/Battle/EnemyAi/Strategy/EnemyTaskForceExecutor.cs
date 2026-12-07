using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Combat;
using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Orders;
using UnityEngine;
using GameEntity = EmpireAtWar.Battle.Entities.IEntity;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Global strategy chooses the objective and task-force receivers; ship states and
    /// the tactical brain execute it. Capture routes retain their engagements, and
    /// station defense intercepts the visible attacker.
    /// Ships already retreating are not re-ordered, so their slots stay stable.
    /// Offensive orders go only to the task force's main body; stragglers (new builds, slow ships) guard its
    /// anchor ship until they have joined it, so the fleet arrives together instead of one ship at a time.
    /// While a hit-and-run cycle runs, its strike ships take the cycle's orders (attack, pull back, recover) and the
    /// state orders only the remaining ships.
    /// </summary>
    public sealed class EnemyTaskForceExecutor
    {
        /// <summary>
        /// A state change keeps the ships' assignments when the new order point lies this close to the last one (W49):
        /// ships keep their order and arrive instead of being sent to the same place again.
        /// </summary>
        public const float ORDER_POINT_KEEP_DISTANCE = 200f;

        private readonly IUnitOrderService _unitOrderService;
        private readonly AiOrderDeduplicator _orderFilter;
        private readonly EnemyTaskForceMemory _memory = new EnemyTaskForceMemory();
        private readonly EnemyBodyCohesion _cohesion;
        private readonly EnemyStrikeOrders _strike;
        private readonly EnemyDefenseOrders _defense;
        private readonly EnemyCaptureOrders _capture;
        private Vector3? _retreatAnchor;
        public string ActionReason => _memory.ActionReason;
        private long _markerId = -1;
        private Vector3 _markerPoint;
        private GameEntity _markerTarget;
        private readonly HashSet<IShipEntity> _markerShips = new HashSet<IShipEntity>();
        private Vector3? _lastOrderPoint;

        // Orders pass a filter: the same order to the same target or point is not sent again (E9 churn), and a ship
        // fighting on its way keeps that fight (W66).
        public EnemyTaskForceExecutor(IUnitOrderService unitOrderService, IFocusFireSlots focusFire)
        {
            _orderFilter = new AiOrderDeduplicator(unitOrderService);
            _unitOrderService = _orderFilter;
            _cohesion = new EnemyBodyCohesion(_memory, _unitOrderService, _orderFilter);
            _strike = new EnemyStrikeOrders(_memory, _cohesion, _unitOrderService, focusFire);
            _defense = new EnemyDefenseOrders(_memory, _cohesion, _strike, _unitOrderService);
            _capture = new EnemyCaptureOrders(_memory, _cohesion, _unitOrderService);
        }

        /// <summary>P0 telemetry: strike target switches since the owning group last logged and cleared them.</summary>
        internal List<string> TargetSwitches => _memory.TargetSwitches;

        /// <summary>Orders this executor passed on since it was created, counted per ship (W57).</summary>
        public int IssuedOrderCount => _orderFilter.PassedOrders;

        /// <summary>
        /// The last Hold, RebuildFleet or rally sent the ships to the group's gather point: they leave the spawn zone on
        /// that order, so nothing else moves them out (W55).
        /// </summary>
        public bool HoldsAtGatherPoint => _memory.HoldsAtGatherPoint;

        /// <summary>Ships committed with the main body by the last offensive order; 0 for other states.</summary>
        public int BodyCount => _memory.Body.Count;
        /// <summary>
        /// X9: the last capture pass held the force while its body assembled; the capture stall clock does not run
        /// meanwhile.
        /// </summary>
        public bool IsAssemblingCapture => _memory.IsAssemblingCapture;

        /// <summary>Ships committed with the main body by the last order (W32 local rating origin).</summary>
        public IReadOnlyList<IShipEntity> Body => _memory.Body;

        /// <summary>Committed ships still rallying to the main body after the last offensive order.</summary>
        public int RallyingCount => _memory.Stragglers.Count;

        public bool CanAssemble(EnemyStrategicDecision decision, EnemyStrategicContext context)
        {
            // L2 (2026-11-30 battle): a joined allied siege needs no force that beats the station alone (the allied
            // ships are the strike), and a must-spend attack accepts losses. Both attack with what they have.
            if (AttacksNow(decision.State, context))
            {
                return true;
            }

            GameEntity target;
            switch (decision.State)
            {
                case EnemyStrategicState.HuntFleet: target = context.EnemyFleetTarget; break;
                case EnemyStrategicState.AssaultBase: target = context.EnemyBaseTarget; break;
                case EnemyStrategicState.RaidStructures: target = context.RaidTarget; break;
                default: return true;
            }
            // S6: joining an allied assault needs no capital strike group; the allied ships are the strike. S4: the end
            // game sends the whole fleet too (Execute), so it is assembled from the whole fleet: the capitals may still
            // wait in the build queue at the field cap (2026-11-27 online match: 0 landed, offense stayed off).
            IReadOnlyList<IShipEntity> capitals = decision.State == EnemyStrategicState.AssaultBase &&
                !IsWholeFleetAssault(context) ? context.AssaultCapitals : null;
            if (target == null)
            {
                return true;
            }

            return _memory.AttackForce.Assemble(context, target, decision.CommittedShipCount, capitals) &&
                (capitals == null || _memory.AttackForce.Ships.Count >= EnemyFactionModel.MINIMUM_ASSAULT_CAPITALS);
        }

        public void Execute(EnemyStrategicDecision decision, EnemyStrategicContext context, float? now = null)
        {
            _markerId = -1;
            _markerShips.Clear();
            _memory.HoldsAtGatherPoint = false;
            _memory.IsAssemblingCapture = false;
            // W49: a new state that sends the ships to the point they already hold or head for keeps their assignments.
            Vector3? orderPoint = GetOrderPoint(decision.State, context);
            bool samePoint = orderPoint.HasValue && _lastOrderPoint.HasValue &&
                EnemyZoneGeometry.PlanarDistance(orderPoint.Value, _lastOrderPoint.Value) <= ORDER_POINT_KEEP_DISTANCE;
            _lastOrderPoint = orderPoint;
            if (_memory.LastState != decision.State && !samePoint)
            {
                _memory.AssignedShips.Clear();
                _memory.RallyAnchors.Clear();
                _memory.CaptureApproaches.Clear();
                _memory.CaptureEntered.Clear();
                _memory.HoldPoints.Clear();
                _memory.HasCaptureTarget = false;
                _memory.DefenseStation = null;
                _memory.DefensePoints.Clear();
                _memory.DefenseTargets.Clear();
                _memory.NoFiringSince = -1f;
                _memory.DefenseAdvance = 0f;
                _memory.AttackForce.Clear();
                _memory.StrikeTargets.Clear();
                // X3: a strike that ended keeps no readiness, anchor or battle slots for the next one.
                _memory.WasReady = false;
                _memory.ReadyTarget = null;
                _memory.HeldAnchor = null;
                _memory.StateSlots.Clear();
            }
            _memory.LastState = decision.State;
            _memory.ActionReason = decision.Reason;
            _memory.Body.Clear();
            _memory.Stragglers.Clear();
            _memory.AssignedShips.RemoveWhere(ship => !context.Receivers.ContainsKey(ship));
            _memory.BodyMembers.RemoveWhere(ship => !context.Receivers.ContainsKey(ship));
            ForgetLostRallies(context);
            _memory.LostShips.Clear();
            foreach (IShipEntity ship in _memory.CaptureApproaches.Keys)
            {
                if (!context.Receivers.ContainsKey(ship))
                {
                    _memory.LostShips.Add(ship);
                }
            }

            foreach (IShipEntity ship in _memory.LostShips)
            {
                _memory.CaptureApproaches.Remove(ship);
            }

            _memory.CaptureEntered.RemoveWhere(ship => !context.Receivers.ContainsKey(ship));
            _memory.LostShips.Clear();
            foreach (IShipEntity ship in _memory.StrikeTargets.Keys)
            {
                if (!context.Receivers.ContainsKey(ship))
                {
                    _memory.LostShips.Add(ship);
                }
            }

            foreach (IShipEntity ship in _memory.LostShips)
            {
                _memory.StrikeTargets.Remove(ship);
            }

            _memory.LostShips.Clear();
            foreach (IShipEntity ship in _memory.SentTargets.Keys)
            {
                if (!context.Receivers.ContainsKey(ship))
                {
                    _memory.LostShips.Add(ship);
                }
            }

            foreach (IShipEntity ship in _memory.LostShips)
            {
                _memory.SentTargets.Remove(ship);
            }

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
            // X5: a ship that left the group keeps no order memory: back in the group, its orders are not dropped.
            _orderFilter.RetainOnly(context.Receivers.Values);
            // The strike ships take their focus fire slots before the state orders the other ships.
            _strike.ApplyStrikeCycle(context);
            if (context.Ships.Count == 0)
            {
                return;
            }

            switch (decision.State)
            {
                case EnemyStrategicState.CaptureZone:
                    _capture.ExecuteCapture(decision, context, now ?? BattleClock.CurrentElapsed);
                    return;
                case EnemyStrategicState.HuntFleet when context.EnemyFleetTarget == null && context.HuntPoint.HasValue:
                    // P3: the enemy fleet is out of sight; the group attack-moves to its last known center.
                    _cohesion.HoldAtPoint(context, context.Ships, 0, context.HuntPoint.Value, "path=huntMemory");
                    context.OrderDestination = context.HuntPoint;
                    _memory.ActionReason = "Hunting the enemy fleet at its last known position.";
                    return;
                case EnemyStrategicState.HuntFleet:
                    _strike.IssueAttackOrHunt(context, decision.CommittedShipCount, context.EnemyFleetTarget,
                        attackNow: AttacksNow(decision.State, context));
                    return;
                case EnemyStrategicState.AssaultBase:
                    // G5: a team assault gathers each side at its staging point; the final leg starts together.
                    if (context.AssaultStaging.HasValue)
                    {
                        _cohesion.HoldAtPoint(context, context.Ships, 0, context.AssaultStaging.Value, "path=assaultStage");
                        context.OrderDestination = context.AssaultStaging;
                        _memory.ActionReason = "Team assault: staging until the other side is in place.";
                        return;
                    }
                    // S1a / S1b: clear the station's surroundings and fight on the way; S4 / S6: the end game and an
                    // allied assault send every ship, not only the capitals.
                    _strike.IssueAttackOrHunt(context, decision.CommittedShipCount,
                        context.AssaultTarget ?? context.EnemyBaseTarget,
                        allowHunt: false, eligibleShips: IsWholeFleetAssault(context) ? null : context.AssaultCapitals,
                        keepTargets: true, pushTarget: context.EnemyBaseTarget,
                        attackNow: AttacksNow(decision.State, context));
                    return;
                case EnemyStrategicState.EngageLocal:
                    _strike.ExecuteLocalEngagement(decision, context);
                    return;
                case EnemyStrategicState.GuardSite:
                case EnemyStrategicState.Consolidate:
                    _cohesion.ExecuteSiteGuard(context);
                    return;
                case EnemyStrategicState.RaidStructures:
                    _strike.IssueAttackOrHunt(context, decision.CommittedShipCount, context.RaidTarget, allowHunt: false,
                        attackNow: AttacksNow(decision.State, context));
                    return;
                case EnemyStrategicState.DefendBase:
                    _defense.ExecuteDefense(decision, context);
                    return;
                case EnemyStrategicState.RetreatValue:
                    ExecuteRetreat(context);
                    return;
                case EnemyStrategicState.Hold:
                case EnemyStrategicState.RebuildFleet:
                    _memory.HoldsAtGatherPoint = context.GuardPosition.HasValue;
                    if (_memory.HoldsAtGatherPoint)
                    {
                        context.OrderDestination = context.GuardPosition;
                    }

                    _cohesion.StopRemaining(context, context.Ships, 0);
                    return;
                default:
                    throw new ArgumentOutOfRangeException(nameof(decision.State));
            }
        }

        /// <summary>G5.3: the rear point lies this far beyond the attacker's own weapon reach.</summary>
        private const float REAR_APPROACH_MARGIN = 400f;
        private long _rearMarkerId = long.MinValue;
        private Vector3 _rearPoint;
        private bool _rearReached;

        /// <summary>
        /// G5.3: true while the force still flies to the point behind the attackers (on the far side from the allied
        /// station); false once it got there, is within the attacker's reach, or is already in a fight. N1 (2026-11-30
        /// battle): the point is fixed once per request, not per nearest attacker (it jumped 3000+ as the nearest
        /// attacker changed), and a force already fighting never starts or keeps flanking (21 of 24 ships died).
        /// </summary>
        private bool NeedsRearApproach(EnemyStrategicContext context, TacticalMarker marker, GameEntity attacker,
            out Vector3 rear)
        {
            rear = default;
            if (context.Ships.Count == 0 || !attacker.TryGetFacade(out IEntityTransformFacade transform))
            {
                return false;
            }

            Vector3 attackerPosition = transform.Transform.position;
            float standOff = (attacker.TryGetFacade(out IUnitCombatObserverFacade combat) ? combat.WeaponRange : 0f) +
                REAR_APPROACH_MARGIN;
            if (_rearMarkerId != marker.Id)
            {
                _rearMarkerId = marker.Id;
                _rearReached = context.Snapshot.HasLocalThreat;
                Vector3 away = attackerPosition - marker.Point;
                away.y = 0f;
                if (away.sqrMagnitude < 1f)
                {
                    _rearReached = true;
                }
                else
                {
                    _rearPoint = attackerPosition + away.normalized * standOff;
                }
            }
            if (_rearReached)
            {
                return false;
            }

            if (context.Snapshot.HasLocalThreat)
            {
                _rearReached = true;
                return false;
            }
            Vector3 center = Vector3.zero;
            foreach (IShipEntity ship in context.Ships)
            {
                center += ship.WorldPosition;
            }

            center /= context.Ships.Count;
            if (EnemyZoneGeometry.PlanarDistance(center, _rearPoint) <= FleetCohesion.RADIUS ||
                EnemyZoneGeometry.PlanarDistance(center, attackerPosition) <= standOff)
            {
                _rearReached = true;
                return false;
            }
            rear = _rearPoint;
            return true;
        }

        /// <summary>L2 / L7: a joined allied siege or a must-spend offense attacks without the solo-strength gate.</summary>
        private static bool AttacksNow(EnemyStrategicState state, EnemyStrategicContext context) =>
            state == EnemyStrategicState.AssaultBase && context.Snapshot.JoinsAllyAssault ||
            context.Snapshot.MustSpend && state is EnemyStrategicState.AssaultBase or EnemyStrategicState.HuntFleet or
                EnemyStrategicState.RaidStructures;

        private static bool IsWholeFleetAssault(EnemyStrategicContext context) =>
            context.Snapshot.IsEndGame || context.Snapshot.JoinsAllyAssault || context.Snapshot.MustSpend;

        /// <summary>
        /// Where a point-based state sends the ships: the capture target, the gather or guard point, or the retreat
        /// anchor. Target-based states (attack, hunt, defense, engage) have none.
        /// </summary>
        private static Vector3? GetOrderPoint(EnemyStrategicState state, EnemyStrategicContext context) => state switch
        {
            EnemyStrategicState.CaptureZone => context.CaptureTarget,
            EnemyStrategicState.GuardSite or EnemyStrategicState.Consolidate or EnemyStrategicState.Hold or
                EnemyStrategicState.RebuildFleet => context.GuardPosition,
            EnemyStrategicState.RetreatValue => context.RetreatAnchor,
            _ => null
        };

        /// <param name="attackTarget">Hostile unit of an Attack marker; null attacks-moves to the point.</param>
        /// <param name="reason">Action reason; null for a marker an ally placed.</param>
        public void ExecuteMarker(TacticalMarker marker,
            GameEntity attackTarget, EnemyStrategicContext context, string reason = null)
        {
            // A unit target is chased by its own order, so its movement does not need fresh orders; a new target does.
            if (_markerId != marker.Id || !ReferenceEquals(_markerTarget, attackTarget) ||
                attackTarget == null && (_markerPoint - marker.Point).sqrMagnitude > 1f)
            {
                _markerShips.Clear();
            }

            _markerId = marker.Id;
            _markerPoint = marker.Point;
            _markerTarget = attackTarget;
            _memory.Body.Clear();
            _memory.Stragglers.Clear();
            // G5.3: the station's owner defends at the station; an answering ally comes in behind the attackers.
            if (marker.Type == TacticalMarkerType.Defend && attackTarget != null &&
                NeedsRearApproach(context, marker, attackTarget, out Vector3 rear))
            {
                _markerShips.Clear();
                var all = new List<GameEntity>(context.Ships.Count);
                foreach (IShipEntity ship in context.Ships)
                {
                    all.Add(context.Receivers[ship]);
                }

                _memory.ActionReason = "Ally defense: flanking the attackers' rear.";
                context.OrderDestination = rear;
                using (ShipOrderTelemetry.Detail("path=defenseRear"))
                {
                    _cohesion.IssueTransit(context, all, rear);
                }

                return;
            }
            var receivers = new List<GameEntity>();
            foreach (IShipEntity ship in context.Ships)
            {
                if (marker.Type == TacticalMarkerType.Retreat &&
                    !AllyAiMarkerRange.Near(ship.WorldPosition, marker.Point))
                {
                    continue;
                }

                if (!_markerShips.Add(ship))
                {
                    continue;
                }

                _memory.ForgetShip(ship);
                receivers.Add(context.Receivers[ship]);
            }
            if (receivers.Count == 0)
            {
                return;
            }

            _memory.ActionReason = reason ?? $"Accepted allied {marker.Type} request.";
            context.OrderDestination = marker.Point;
            switch (marker.Type)
            {
                case TacticalMarkerType.Retreat:
                    _unitOrderService.IssueRetreat(receivers, context.RetreatAnchor.Value);
                    break;
                // S5: an allied station's defence attacks the known attacker instead of parking at the station.
                case TacticalMarkerType.Attack when attackTarget != null:
                case TacticalMarkerType.Defend when attackTarget != null:
                    _strike.IssueCappedMarkerAttack(context, receivers, attackTarget);
                    break;
                case TacticalMarkerType.Attack:
                case TacticalMarkerType.Defend:
                    using (ShipOrderTelemetry.Detail("path=marker"))
                    {
                        _cohesion.IssueTransit(context, receivers, marker.Point);
                    }

                    break;
                default:
                    _unitOrderService.IssueMove(receivers, marker.Point);
                    break;
            }
        }

        /// <summary>
        /// The main force gathers around its anchor ship. With a gather point the anchor attack-moves there and the rest
        /// guards it, so the force arrives together; it never stops away from the point (W55).
        /// </summary>
        public void Rally(EnemyStrategicContext context)
        {
            _markerId = -1;
            _markerShips.Clear();
            _memory.HoldsAtGatherPoint = context.GuardPosition.HasValue;
            if (context.Ships.Count == 0)
            {
                return;
            }

            foreach (IShipEntity ship in context.Ships)
            {
                _memory.ForgetShip(ship, keepGathering: true);
            }

            IShipEntity anchor = _cohesion.SplitBody(context.Ships, context.Ships.Count);
            _cohesion.RallyBody(context, anchor, context.GuardPosition);
            _memory.ActionReason = $"Assembling main force: {_memory.Body.Count}/{context.Ships.Count} ships in the body.";
        }

        private void ExecuteRetreat(EnemyStrategicContext context)
        {
            _memory.ActionReason = context.RecoveryReason;
            if (!context.Snapshot.HasSafeRetreat)
            {
                _cohesion.StopRemaining(context, context.Ships, 0);
                return;
            }
            bool anchorChanged = _retreatAnchor != context.RetreatAnchor;
            _retreatAnchor = context.RetreatAnchor;
            List<GameEntity> receivers = new List<GameEntity>();
            foreach (IShipEntity ship in context.Ships)
            {
                bool arrived = _memory.AssignedShips.Contains(ship) && ship.CurrentOrder == UnitOrderType.None &&
                    (!context.RetreatAnchor.HasValue ||
                     EnemyZoneGeometry.PlanarDistance(ship.WorldPosition, context.RetreatAnchor.Value) <=
                     FleetCohesion.RADIUS + ship.NavigationRadius);
                if (!anchorChanged && (ship.CurrentOrder == UnitOrderType.Retreat || arrived))
                {
                    continue;
                }

                receivers.Add(context.Receivers[ship]);
            }
            if (receivers.Count > 0)
            {
                if (context.RetreatAnchor.HasValue)
                {
                    _unitOrderService.IssueRetreat(receivers, context.RetreatAnchor.Value);
                }
                else
                {
                    _unitOrderService.IssueRetreat(receivers);
                }
            }
            foreach (IShipEntity ship in context.Ships)
            {
                _memory.AssignedShips.Add(ship);
            }
        }


        private void ForgetLostRallies(EnemyStrategicContext context)
        {
            _memory.LostShips.Clear();
            foreach (KeyValuePair<IShipEntity, IShipEntity> rally in _memory.RallyAnchors)
            {
                if (!context.Receivers.ContainsKey(rally.Key) || !context.Receivers.ContainsKey(rally.Value))
                {
                    _memory.LostShips.Add(rally.Key);
                }
            }

            foreach (IShipEntity ship in _memory.LostShips)
            {
                _memory.RallyAnchors.Remove(ship);
            }
        }
    }
}
