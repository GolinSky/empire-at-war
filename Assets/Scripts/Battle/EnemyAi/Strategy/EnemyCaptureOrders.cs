using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Orders;
using UnityEngine;
using GameEntity = EmpireAtWar.Battle.Entities.IEntity;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// <see cref="EnemyTaskForceExecutor"/>'s capture orders: the body assembles, routes round a hostile-held center,
    /// destroys a blocking structure, then enters the capture circle with a bounded combat diversion.
    /// </summary>
    internal sealed class EnemyCaptureOrders
    {
        private const float CAPTURE_TARGET_EPSILON_SQUARED = 1f;
        private const float CAPTURE_APPROACH_STALL_SECONDS = 5f;
        private const float CAPTURE_EDGE_FRACTION = 0.9f;
        private const float PAD_ENTRY_FRACTION = 0.7f;

        private readonly EnemyTaskForceMemory _memory;
        private readonly EnemyBodyCohesion _cohesion;
        private readonly IUnitOrderService _unitOrderService;
        private readonly List<IShipEntity> _captureShips = new List<IShipEntity>();
        private Vector3 _captureTarget;
        private EnemyCaptureObjective _captureObjective;

        internal EnemyCaptureOrders(EnemyTaskForceMemory memory, EnemyBodyCohesion cohesion,
            IUnitOrderService unitOrderService)
        {
            _memory = memory;
            _cohesion = cohesion;
            _unitOrderService = unitOrderService;
        }

        internal void ExecuteCapture(EnemyStrategicDecision decision, EnemyStrategicContext context, float now)
        {
            _captureShips.Clear();
            _captureShips.AddRange(context.Ships);
            _captureShips.Sort((a, b) => a.NavigationRadius != b.NavigationRadius
                ? a.NavigationRadius.CompareTo(b.NavigationRadius)
                : b.NavigationSpeed.CompareTo(a.NavigationSpeed));
            // A zone force was sized by the allocator; trimming it again by the commit ratio left ships idle (W31).
            int count = context.IsZoneForce ? _captureShips.Count :
                Math.Min(decision.CommittedShipCount, _captureShips.Count);
            EnemyCaptureObjective objective = context.CaptureObjective;
            bool sameObjective = objective == null ? _captureObjective == null :
                _captureObjective != null && objective.Id == _captureObjective.Id &&
                objective.Kind == _captureObjective.Kind && objective.Owner == _captureObjective.Owner &&
                objective.BlockingFacilityId == _captureObjective.BlockingFacilityId;
            bool sameTarget = _memory.HasCaptureTarget && sameObjective &&
                (_captureTarget - context.CaptureTarget).sqrMagnitude <= CAPTURE_TARGET_EPSILON_SQUARED;
            if (!sameTarget)
            {
                _memory.AssignedShips.Clear();
                _memory.CaptureApproaches.Clear();
                _memory.CaptureEntered.Clear();
                _memory.CaptureEscortPoints.Clear();
            }
            _captureTarget = context.CaptureTarget;
            _captureObjective = objective;
            _memory.HasCaptureTarget = true;
            IShipEntity anchor = _cohesion.SplitBody(_captureShips, count);
            if (count >= 6 && _memory.Body.Count * 4 < count * 3)
            {
                _memory.IsAssemblingCapture = true;
                _cohesion.RallyBody(context, anchor);
                _cohesion.HoldUncommitted(context, _captureShips, count, anchor);
                _memory.ActionReason = $"Assembling capture force: {_memory.Body.Count}/{count} ships in the body.";
                return;
            }
            if (context.CaptureBlockingFacility is GameEntity routed && !routed.Status.IsDestroyed &&
                objective != null &&
                (context.CaptureTarget - objective.Position).sqrMagnitude > CAPTURE_TARGET_EPSILON_SQUARED)
            {
                // The straight line to the facility passes a hostile-held center: go round it first.
                var movers = new List<GameEntity>();
                foreach (IShipEntity ship in _memory.Body)
                {
                    movers.Add(context.Receivers[ship]);
                }

                using (ShipOrderTelemetry.Detail("path=captureRoute"))
                {
                    _cohesion.IssueTransit(context, movers, context.CaptureTarget);
                }

                _memory.ActionReason = "Route around the hostile-held center before attacking the blocking structure.";
                FinishCaptureAssignments(context, anchor, count);
                return;
            }
            if (context.CaptureBlockingFacility is GameEntity facility && !facility.Status.IsDestroyed)
            {
                var attackers = new List<GameEntity>();
                foreach (IShipEntity ship in _memory.Body)
                {
                    GameEntity receiver = context.Receivers[ship];
                    if (!sameTarget || !_memory.AssignedShips.Contains(ship) || ship.CurrentOrder != UnitOrderType.Attack ||
                        receiver.GetFacade<IUnitOrderObserverFacade>().AttackTarget != facility)
                    {
                        attackers.Add(receiver);
                    }
                }
                if (attackers.Count > 0)
                {
                    _unitOrderService.IssueAttack(attackers, facility);
                }

                _memory.ActionReason = "Destroy the hostile mine or satellite before capturing the site.";
                FinishCaptureAssignments(context, anchor, count);
                return;
            }
            var captureGroups = new Dictionary<Vector3, List<GameEntity>>();
            var changedPoints = new HashSet<Vector3>();
            float radius = context.CaptureObjective == null ? 1f : context.CaptureObjective.Radius;
            // A satellite pad is captured by presence in its capture range, not by reaching its center: the force
            // stops just inside the circle on the side it arrives from, next to the pad's guns.
            Vector3 approachPoint = _captureTarget;
            if (objective != null && objective.Kind == EnemyCaptureObjectiveType.Facility && !objective.IsMine)
            {
                Vector3 fromPad = anchor.WorldPosition - _captureTarget;
                fromPad.y = 0f;
                if (fromPad.sqrMagnitude > Mathf.Epsilon)
                {
                    approachPoint = _captureTarget + fromPad.normalized * radius * PAD_ENTRY_FRACTION;
                }
            }
            int escortIndex = 0;
            GameEntity prey = context.ZoneStrikecraftTarget;
            foreach (IShipEntity ship in _memory.Body)
            {
                // Zone macro (user 2026-12-07): anti-strikecraft corvettes and frigates take the zone's hostile
                // squadrons first, those attacking own wings before the rest; the other ships capture.
                GameEntity receiver = context.Receivers[ship];
                if (prey != null && receiver.TryGetFacade(out IAbilityCasterFacade caster) && caster.PicksStrikecraft)
                {
                    if (ship.CurrentOrder != UnitOrderType.Attack ||
                        receiver.GetFacade<IUnitOrderObserverFacade>().AttackTarget != prey)
                    {
                        using (ShipOrderTelemetry.Detail("path=zoneHunt"))
                        {
                            _unitOrderService.IssueAttack(new[] { receiver }, prey);
                        }
                    }

                    _memory.CaptureEscortPoints.Remove(ship);
                    continue;
                }
                Vector3 capturePoint = approachPoint;
                bool fits = context.IsDefensePointClear(capturePoint, ship.NavigationRadius);
                for (int sample = 0; !fits && sample < 4; sample++)
                {
                    float angle = sample * Mathf.PI * 0.5f;
                    capturePoint = _captureTarget + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius * 0.5f;
                    fits = context.IsDefensePointClear(capturePoint, ship.NavigationRadius);
                }
                if (!fits)
                {
                    float angle = escortIndex++ * Mathf.PI * 0.5f;
                    Vector3 point = _captureTarget + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) *
                        (radius + ship.NavigationRadius);
                    bool retain = sameTarget && _memory.CaptureEscortPoints.TryGetValue(ship, out Vector3 previous) &&
                        (previous - point).sqrMagnitude <= CAPTURE_TARGET_EPSILON_SQUARED &&
                        (ship.CurrentOrder == UnitOrderType.AttackMove ||
                         ship.CurrentOrder == UnitOrderType.None && (ship.WorldPosition - point).sqrMagnitude <=
                         ship.NavigationRadius * ship.NavigationRadius);
                    if (!retain)
                    {
                        using (ShipOrderTelemetry.Detail("path=captureEscort"))
                        {
                            _unitOrderService.IssueAttackMove(new[] { context.Receivers[ship] }, point);
                        }
                    }

                    _memory.CaptureEscortPoints[ship] = point;
                    continue;
                }
                bool wasEscort = _memory.CaptureEscortPoints.Remove(ship);
                Vector3 offset = ship.WorldPosition - _captureTarget;
                offset.y = 0f;
                float distance = offset.magnitude;
                if (!sameTarget || wasEscort || !_memory.AssignedShips.Contains(ship) || distance <= radius ||
                    !_memory.CaptureApproaches.TryGetValue(ship, out var approach) || distance + 1f < approach.Distance)
                {
                    approach = (distance, now);
                    _memory.CaptureApproaches[ship] = approach;
                }
                if (distance <= radius)
                {
                    _memory.CaptureEntered.Add(ship);
                }

                float leash = Math.Max(FleetCohesion.RADIUS, radius + ship.NavigationRadius * 2f);
                bool diverted = distance > approach.Distance + leash;
                // Only a ship that never reached the circle is stalled; one that arrived and went out to fight is
                // bounded by the leash alone.
                bool stalled = !_memory.CaptureEntered.Contains(ship) && distance > radius &&
                               now - approach.ImprovedAt >= CAPTURE_APPROACH_STALL_SECONDS;
                if (sameTarget && !wasEscort && ship.CurrentOrder == UnitOrderType.AttackMove && (diverted || stalled))
                {
                    // Stay in combat posture: an attack-move to the circle edge, never a Move that ignores hostiles.
                    Vector3 edgeDirection = offset.sqrMagnitude > Mathf.Epsilon ? offset.normalized : Vector3.right;
                    using (ShipOrderTelemetry.Detail("path=captureEdge"))
                    {
                        _unitOrderService.IssueAttackMove(new[] { context.Receivers[ship] },
                            _captureTarget + edgeDirection * radius * CAPTURE_EDGE_FRACTION);
                    }

                    _memory.ActionReason = stalled ? "Capture approach stalled outside the objective; move into the circle." :
                        "Capture diversion exceeded its leash; return to the objective.";
                    continue;
                }
                if (!captureGroups.TryGetValue(capturePoint, out List<GameEntity> receivers))
                {
                    receivers = new List<GameEntity>();
                    captureGroups.Add(capturePoint, receivers);
                }
                receivers.Add(context.Receivers[ship]);
                bool arrived = ship.CurrentOrder == UnitOrderType.None && distance <= radius;
                if (sameTarget && !wasEscort && _memory.AssignedShips.Contains(ship) &&
                    (arrived || ship.CurrentOrder == UnitOrderType.AttackMove))
                {
                    continue;
                }

                changedPoints.Add(capturePoint);
            }
            foreach (Vector3 point in changedPoints)
            {
                using (ShipOrderTelemetry.Detail("path=capture"))
                {
                    _cohesion.IssueTransit(context, captureGroups[point], point);
                }
            }

            if (changedPoints.Count > 0)
            {
                _memory.ActionReason = sameTarget ? "Recovering idle or newly available ships outside the capture area." :
                    "New capture objective; approach with a bounded combat diversion.";
            }
            else if (_memory.ActionReason == decision.Reason)
            {
                _memory.ActionReason = "Retain capture assignment and active engagement; arrived ships remain in the circle.";
            }

            FinishCaptureAssignments(context, anchor, count);
        }

        private void FinishCaptureAssignments(EnemyStrategicContext context, IShipEntity anchor, int count)
        {
            _memory.AssignedShips.Clear();
            _memory.AssignedShips.UnionWith(_memory.Body);
            _cohesion.RallyStragglers(context, anchor);
            _cohesion.HoldUncommitted(context, _captureShips, count, anchor);
        }
    }
}
