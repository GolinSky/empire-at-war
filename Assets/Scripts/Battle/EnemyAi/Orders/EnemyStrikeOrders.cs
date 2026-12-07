using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using static EmpireAtWar.Battle.Navigation.FormationConversion;
using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Orders;
using UnityEngine;
using BattleSlots = EmpireAtWar.Battle.EnemyAi.EnemyTaskForceMemory.BattleSlots;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// <see cref="EnemyTaskForceExecutor"/>'s strike orders: attack or hunt with the assembled body, the local fight, the
    /// hit-and-run cycle, focus fire overflow, carrier stand-off and battle-formation slots.
    /// </summary>
    internal sealed class EnemyStrikeOrders
    {
        private const int READY_START_QUARTERS = 3;
        private const int READY_KEEP_QUARTERS = 2;
        private const float ANCHOR_DPS_SWITCH_FACTOR = 1.25f;

        private readonly EnemyTaskForceMemory _memory;
        private readonly EnemyBodyCohesion _cohesion;
        private readonly IUnitOrderService _unitOrderService;
        private readonly IFocusFireSlots _focusFire;
        /// <summary>Strike ships over the focus fire limit; they attack-move to the target instead (approach 5).</summary>
        private readonly List<IShipEntity> _overflowShips = new List<IShipEntity>();
        private readonly List<IShipEntity> _strikeOrder = new List<IShipEntity>();
        private readonly List<IShipEntity> _keptTargetShips = new List<IShipEntity>();
        private readonly List<IShipEntity> _focusPool = new List<IShipEntity>();
        private readonly List<IEntity> _focusReceivers = new List<IEntity>();
        private readonly Dictionary<EnemyRetargetReason, (List<IEntity> Receivers, List<Vector3> Offsets)>
            _retargetReceivers = new Dictionary<EnemyRetargetReason, (List<IEntity>, List<Vector3>)>();
        // Hit-and-run strike ships keep their own battle slots, so a state strike on another target does not re-slot them.
        private readonly BattleSlots _cycleSlots = new BattleSlots();
        private readonly HashSet<IShipEntity> _cycleShips = new HashSet<IShipEntity>();
        private readonly Dictionary<IShipEntity, Vector3> _cycleRetreatPoints = new Dictionary<IShipEntity, Vector3>();
        private readonly List<IShipEntity> _committedShips = new List<IShipEntity>();
        private readonly List<IShipEntity> _pushShips = new List<IShipEntity>();
        private readonly List<IShipEntity> _strikeShips = new List<IShipEntity>();
        private readonly List<FormationPoint> _positions = new List<FormationPoint>();
        private readonly List<float> _radii = new List<float>();
        private readonly List<FormationPoint> _destinations = new List<FormationPoint>();
        private readonly List<IShipEntity> _newSlotShips = new List<IShipEntity>();

        internal EnemyStrikeOrders(EnemyTaskForceMemory memory, EnemyBodyCohesion cohesion,
            IUnitOrderService unitOrderService, IFocusFireSlots focusFire)
        {
            _memory = memory;
            _cohesion = cohesion;
            _unitOrderService = unitOrderService;
            _focusFire = focusFire;
        }

        /// <summary>
        /// Orders the hit-and-run strike ships by the phase of the cycle. Strike: attack the target together. Pull
        /// back: one retreat order per ship to the safe point. Recover: no order; the retreat ended and the ships
        /// wait. A ship that left the strike group is forgotten, so the state places it afresh.
        /// </summary>
        internal void ApplyStrikeCycle(EnemyStrategicContext context)
        {
            _memory.LostShips.Clear();
            foreach (IShipEntity ship in _cycleShips)
            {
                if (!IsStriker(context, ship))
                {
                    _memory.LostShips.Add(ship);
                }
            }

            foreach (IShipEntity ship in _memory.LostShips)
            {
                _cycleShips.Remove(ship);
                _cycleRetreatPoints.Remove(ship);
                _memory.ForgetShip(ship);
            }
            if (context.StrikePhase == EnemyStrikePhase.Idle)
            {
                _cycleSlots.Clear();
                return;
            }
            foreach (IShipEntity ship in context.Strikers)
            {
                if (_cycleShips.Add(ship))
                {
                    _memory.ForgetShip(ship);
                }
            }

            switch (context.StrikePhase)
            {
                case EnemyStrikePhase.Strike:
                    _cycleRetreatPoints.Clear();
                    _strikeShips.Clear();
                    _strikeShips.AddRange(context.Strikers);
                    IssueStrikeAttack(context, context.StrikeTarget, _cycleSlots, path: "path=strike;");
                    break;
                case EnemyStrikePhase.PullBack:
                    Vector3 point = context.StrikeFallbackPoint.Value;
                    List<IEntity> receivers = null;
                    foreach (IShipEntity ship in context.Strikers)
                    {
                        if (_cycleRetreatPoints.TryGetValue(ship, out Vector3 previous) &&
                            EnemyZoneGeometry.PlanarDistance(previous, point) <= EnemyTaskForceExecutor.ORDER_POINT_KEEP_DISTANCE)
                        {
                            continue;
                        }

                        _cycleRetreatPoints[ship] = point;
                        _memory.StrikeTargets.Remove(ship);
                        _memory.OverflowTargets.Remove(ship);
                        (receivers ??= new List<IEntity>()).Add(context.Receivers[ship]);
                    }
                    if (receivers != null)
                    {
                        using (ShipOrderTelemetry.Detail("path=strikePullBack"))
                        {
                            _unitOrderService.IssueRetreat(receivers, point);
                        }
                    }

                    break;
            }
        }

        private static bool IsStriker(EnemyStrategicContext context, IShipEntity ship)
        {
            for (int i = 0; i < context.Strikers.Count; i++)
            {
                if (context.Strikers[i] == ship)
                {
                    return true;
                }
            }

            return false;
        }

        internal void ExecuteLocalEngagement(EnemyStrategicDecision decision, EnemyStrategicContext context)
        {
            IEntity target = context.LocalThreatTarget;
            if (target == null || context.Snapshot.LocalAdvantage >
                EnemyAiDifficultyProfile.Get(context.Snapshot.Difficulty).RetreatAdvantage)
            {
                // X2: the local fight commits every ship; none is sent away to the gather point.
                IssueAttackOrHunt(context, context.Ships.Count, target, allowHunt: false, assemble: false,
                    keepTargets: true);
                return;
            }

            _memory.Body.AddRange(context.Ships);
            _strikeShips.Clear();
            _strikeShips.AddRange(context.Ships);
            IssueStrikeAttack(context, target, _memory.StateSlots, keepTargets: true);
        }

        internal void IssueAttackOrHunt(EnemyStrategicContext context,
            int committed, IEntity target, bool allowHunt = true, bool assemble = true,
            IReadOnlyList<IShipEntity> eligibleShips = null, bool keepTargets = false, IEntity pushTarget = null,
            bool attackNow = false)
        {
            int count = Math.Min(committed, context.Ships.Count);
            if (target == null && !allowHunt)
            {
                _memory.AttackForce.Clear();
                _cohesion.StopRemaining(context, context.Ships, 0);
                return;
            }
            IReadOnlyList<IShipEntity> attackers = context.Ships;
            bool targeted = assemble && target != null;
            if (targeted)
            {
                _memory.AttackForce.Assemble(context, target, count, eligibleShips);
                attackers = _memory.AttackForce.Ships;
                count = attackers.Count;
                if (count == 0)
                {
                    _memory.ActionReason = "No available ship can damage the target or its defenders.";
                    _cohesion.StopRemaining(context, context.Ships, 0);
                    return;
                }
            }
            else
            {
                _memory.AttackForce.Clear();
            }

            IShipEntity anchor = _cohesion.SplitBody(attackers, count);
            // A force that was ready for this target keeps attacking while most of the body stays together.
            int requiredQuarters = _memory.WasReady && _memory.ReadyTarget == target
                ? READY_KEEP_QUARTERS : READY_START_QUARTERS;
            // L7: an attack that goes now does not stop its body to wait for counters (9 ships idled 30 s on Guard).
            bool ready = !targeted || attackNow ||
                _memory.Body.Count * 4 >= count * requiredQuarters && _memory.AttackForce.IsReady(context, _memory.Body);
            _memory.WasReady = ready && targeted;
            _memory.ReadyTarget = target;
            if (targeted && ready)
            {
                float anchorDps = _memory.AttackForce.TargetDps(context, anchor);
                foreach (IShipEntity ship in _memory.Body)
                {
                    float dps = _memory.AttackForce.TargetDps(context, ship);
                    if (dps <= anchorDps * ANCHOR_DPS_SWITCH_FACTOR)
                    {
                        continue;
                    }

                    anchor = ship;
                    anchorDps = dps;
                }
                _memory.HeldAnchor = anchor;
            }
            _cohesion.RallyStragglers(context, anchor, releaseBody: !targeted);
            if (ready)
            {
                bool sameBattleTarget = _memory.StateSlots.Target == target;
                _strikeShips.Clear();
                _memory.SupportShips.Clear();
                if (targeted)
                {
                    _memory.AttackForce.AssignScreens(context, _memory.Body, anchor);
                }
                // A carrier never screens: an attack-move would fly it onto the target, while an attack order
                // keeps it at standoff and hands the target to its guarding bombers.
                foreach (IShipEntity ship in _memory.Body)
                {
                    if (!targeted || !_memory.AttackForce.IsScreen(ship) || IsCarrier(context, ship))
                    {
                        _strikeShips.Add(ship);
                    }
                    else
                    {
                        _memory.SupportShips.Add(ship);
                    }
                }

                foreach (IShipEntity ship in _memory.SupportShips)
                {
                    _memory.StrikeTargets.Remove(ship);
                }

                if (target != null)
                {
                    IssueStrikeAttack(context, target, _memory.StateSlots, keepTargets);
                }
                else
                {
                    _memory.StrikeTargets.Clear();
                    _unitOrderService.IssueHunt(Resolve(context, _strikeShips, _strikeShips.Count));
                }
                if (_memory.SupportShips.Count > 0)
                {
                    List<IEntity> screens = new List<IEntity>();
                    foreach (IShipEntity ship in _memory.SupportShips)
                    {
                        if (!sameBattleTarget || ship.CurrentOrder != UnitOrderType.AttackMove)
                        {
                            screens.Add(context.Receivers[ship]);
                        }
                    }

                    if (screens.Count > 0)
                    {
                        using (ShipOrderTelemetry.Detail("path=screen"))
                        {
                            _unitOrderService.IssueAttackMove(screens,
                                target.GetFacade<IEntityTransformFacade>().Transform.position);
                        }
                    }
                }
            }
            else
            {
                // The anchor waits while required counters assemble instead of attacking piecemeal.
                if (anchor.CurrentOrder != UnitOrderType.None)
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

                _cohesion.GuardSupport(context, _memory.SupportShips, anchor);
            }
            if (targeted)
            {
                int screeningCount = ready ? _memory.SupportShips.Count : 0;
                _memory.SupportShips.Clear();
                _committedShips.Clear();
                _committedShips.AddRange(_memory.AttackForce.Ships);
                // N1: the eligible assault ships the strike does not need push on to the station, fighting on the way.
                // Guarding the center left the strike trading with the station's fresh spawns (2026-11-26: 450 s).
                if (ready && pushTarget != null && pushTarget != target)
                {
                    _pushShips.Clear();
                    foreach (IShipEntity ship in eligibleShips ?? context.Ships)
                    {
                        if (!_memory.AttackForce.Ships.Contains(ship))
                        {
                            _pushShips.Add(ship);
                        }
                    }

                    _cohesion.HoldAtPoint(context, _pushShips, 0,
                        pushTarget.GetFacade<IEntityTransformFacade>().Transform.position, "path=assaultPush");
                    _committedShips.AddRange(_pushShips);
                }
                if (context.Snapshot.HasSecuredCenter && context.GuardPosition.HasValue &&
                    _memory.LastState is (EnemyStrategicState.AssaultBase or EnemyStrategicState.RaidStructures))
                {
                    _cohesion.ExecuteSiteGuard(context, _committedShips);
                }
                else
                {
                    // X1, X8: every ship outside the strike force gets an order: it holds at the gather point, or
                    // guards the anchor when the group has none.
                    foreach (IShipEntity ship in context.Ships)
                    {
                        if (!_committedShips.Contains(ship))
                        {
                            _memory.SupportShips.Add(ship);
                        }
                    }

                    if (context.GuardPosition.HasValue)
                    {
                        _cohesion.HoldAtPoint(context, _memory.SupportShips, 0, context.GuardPosition.Value);
                    }
                    else
                    {
                        _cohesion.GuardSupport(context, _memory.SupportShips, anchor);
                    }
                }
                _memory.ActionReason = ready
                    ? $"Target-specific force: {_strikeShips.Count} strike ships; {screeningCount} active screens; {_memory.Stragglers.Count} rallying; {_memory.SupportShips.Count} reserve."
                    : $"Assembling target counters: {_memory.Body.Count}/{count} ships in the body; {_memory.SupportShips.Count} reserve.";
            }
            else
            {
                _cohesion.StopRemaining(context, context.Ships, count);
            }
        }

        /// <summary>
        /// Attack orders go only to strike ships whose target, slot or active order changed. Re-sending an identical
        /// attack resets the ship's approach and makes its weapons re-sort their candidates. With
        /// <paramref name="keepTargets"/> a ship keeps attacking its own target until that one is destroyed, cloaked or
        /// out of reach (<see cref="EnemyAttackTargetRules.KeepsTarget"/>).
        /// </summary>
        /// <param name="slots">Battle slots of this strike: the state's, or the hit-and-run cycle's.</param>
        /// <param name="path">Telemetry prefix of the orders, for example <c>path=strike;</c>.</param>
        private void IssueStrikeAttack(EnemyStrategicContext context, IEntity target, BattleSlots slots,
            bool keepTargets = false, string path = "")
        {
            SplitStrikeOverflow(context, target, keepTargets);
            if (target == context.LocalThreatTarget)
            {
                IssueOverflowFocus(context, target);
            }

            IssueOverflowAttackMove(context, target);
            List<Vector3> offsets = BattleOffsets(slots, _strikeShips, _strikeShips.Count, target, out bool rebuilt);
            ApplyCarrierStandoff(context, target, offsets);
            _retargetReceivers.Clear();
            for (int i = 0; i < _strikeShips.Count; i++)
            {
                IShipEntity ship = _strikeShips[i];
                IEntity previous = null;
                bool attacking = ship.CurrentOrder == UnitOrderType.Attack &&
                                 _memory.StrikeTargets.TryGetValue(ship, out previous) && previous != null;
                if (attacking && !rebuilt && previous == target)
                {
                    continue;
                }

                if (_keptTargetShips.Contains(ship))
                {
                    continue;
                }

                _memory.StrikeTargets[ship] = target;
                EnemyRetargetReason reason = GetRetargetReason(attacking ? previous : null, target, keepTargets);
                NoteSentTarget(ship, target, reason == EnemyRetargetReason.OutOfReach);
                if (!_retargetReceivers.TryGetValue(reason, out var group))
                {
                    _retargetReceivers[reason] = group = (new List<IEntity>(), new List<Vector3>());
                }

                group.Receivers.Add(context.Receivers[ship]);
                group.Offsets.Add(offsets[i]);
            }
            // One order per reason, so each ai_orders row says why the ship changed target (W20).
            foreach (KeyValuePair<EnemyRetargetReason, (List<IEntity> Receivers, List<Vector3> Offsets)> group in
                     _retargetReceivers)
            {
                using (ShipOrderTelemetry.Detail(path + "retarget=" + EnemyRetargetReasonLabels.ToLabel(group.Key)))
                {
                    _unitOrderService.IssueAttack(group.Value.Receivers, target, group.Value.Offsets);
                }
            }
        }

        /// <inheritdoc cref="EnemyStrikeRules.GetStrikeLimit"/>
        internal int StrikeLimit(EnemyStrategicContext context, IEntity target, IReadOnlyList<IShipEntity> ships,
            int count) => EnemyStrikeRules.GetStrikeLimit(_focusFire, context, target, ships, count);

        /// <summary>
        /// Focus fire (approach 5): strike ships past <see cref="StrikeLimit"/> leave <see cref="_strikeShips"/> for
        /// <see cref="_overflowShips"/>. Carriers stay first (an attack-move would fly them onto the target), then ships
        /// already holding a slot (no churn), then the most damage on the target, or the nearest when the task force is
        /// not assembled for it.
        /// </summary>
        private void SplitStrikeOverflow(EnemyStrategicContext context, IEntity target, bool keepTargets)
        {
            _overflowShips.Clear();
            // A ship that keeps attacking its own target (keepTargets) adds no fire to this target and is never sent to
            // the overflow: the overflow attack-move was refused by the order dwell every tick and then cut its attack
            // (faction sweep 2026-12-05: ~1000 refused overflow orders per battle).
            // A ship also keeps a live target it was sent to less than MIN_TARGET_SECONDS ago (HoldsSentTarget).
            // Review 2026-12-06: the hold reads the last sent target, whatever role the ship had: a role change
            // (overflow ↔ strike) deleted the role's memory and re-sent the ship at once (35 / 56 role-change switches).
            _keptTargetShips.Clear();
            for (int i = _strikeShips.Count - 1; i >= 0; i--)
            {
                IShipEntity ship = _strikeShips[i];
                if (!KeepsOwnTarget(context, ship, target, keepTargets))
                {
                    continue;
                }

                _keptTargetShips.Add(ship);
                _strikeShips.RemoveAt(i);
            }
            // Only anti-strikecraft escorts attack a squadron; the others attack-move to it and leave it to their guns
            // (battle 2026-12-04: Nebulon-Bs turned their hulls 93 times on strike orders against squadrons).
            if (target.Status.ShipClass.IsStrikecraft())
            {
                for (int i = _strikeShips.Count - 1; i >= 0; i--)
                {
                    IShipEntity ship = _strikeShips[i];
                    if (context.Receivers[ship].GetFacade<IAbilityCasterFacade>().PicksStrikecraft)
                    {
                        continue;
                    }
                    _overflowShips.Add(ship);
                    _strikeShips.RemoveAt(i);
                    _memory.StrikeTargets.Remove(ship);
                }
            }
            int limit = StrikeLimit(context, target, _strikeShips, _strikeShips.Count);
            if (_strikeShips.Count > limit)
            {
                _strikeOrder.Clear();
                _strikeOrder.AddRange(_strikeShips);
                Vector3 targetPosition = target.GetFacade<IEntityTransformFacade>().Transform.position;
                bool ratesTarget = _memory.AttackForce.Targets(target);
                _strikeOrder.Sort((first, second) =>
                {
                    int rank = StrikeRank(context, target, first).CompareTo(StrikeRank(context, target, second));
                    if (rank != 0)
                    {
                        return rank;
                    }

                    if (ratesTarget)
                    {
                        return _memory.AttackForce.TargetDps(context, second)
                            .CompareTo(_memory.AttackForce.TargetDps(context, first));
                    }

                    return EnemyZoneGeometry.PlanarDistance(first.WorldPosition, targetPosition)
                        .CompareTo(EnemyZoneGeometry.PlanarDistance(second.WorldPosition, targetPosition));
                });
                for (int i = limit; i < _strikeOrder.Count; i++)
                {
                    _overflowShips.Add(_strikeOrder[i]);
                }

                foreach (IShipEntity ship in _overflowShips)
                {
                    _strikeShips.Remove(ship);
                    _memory.StrikeTargets.Remove(ship);
                }
            }

            _strikeShips.AddRange(_keptTargetShips);
            foreach (IShipEntity ship in _strikeShips)
            {
                _memory.OverflowTargets.Remove(ship);
            }
        }

        internal int StrikeRank(EnemyStrategicContext context, IEntity target, IShipEntity ship) =>
            IsCarrier(context, ship) ? 0 : _focusFire.Holds(context.Receivers[ship], target) ? 1 : 2;

        // Same E9 rule as the screens: an overflow ship already attack-moving on this target is not sent again.
/// <summary>
        /// Multi-target focus fire (user 2026-12-07): the overflow ships of the local fight's strike take the next
        /// targets of <see cref="EnemyStrategicContext.LocalFocusQueue"/> in order, each with as many of the nearest
        /// ships as <see cref="StrikeLimit"/> allows; only the ships left after the queue attack-move. Battle
        /// 20261207_125225: 619 overflow attack-moves against 239 attack orders; the overflow's guns took the nearest
        /// hostile, spread over 3–9 targets or piled onto a full one.
        /// </summary>
        private void IssueOverflowFocus(EnemyStrategicContext context, IEntity target)
        {
            IReadOnlyList<IEntity> queue = context.LocalFocusQueue;
            if (_overflowShips.Count == 0 || queue.Count == 0)
            {
                return;
            }

            _focusPool.Clear();
            foreach (IShipEntity ship in _overflowShips)
            {
                if (!IsCarrier(context, ship))
                {
                    _focusPool.Add(ship);
                }
            }

            foreach (IEntity next in queue)
            {
                if (_focusPool.Count == 0)
                {
                    break;
                }

                if (next == target || next.Status.IsDestroyed)
                {
                    continue;
                }

                Vector3 at = next.GetFacade<IEntityTransformFacade>().Transform.position;
                _focusPool.Sort((first, second) => EnemyZoneGeometry.PlanarDistance(first.WorldPosition, at)
                    .CompareTo(EnemyZoneGeometry.PlanarDistance(second.WorldPosition, at)));
                int take = Math.Min(StrikeLimit(context, next, _focusPool, _focusPool.Count), _focusPool.Count);
                _focusReceivers.Clear();
                for (int i = 0; i < take; i++)
                {
                    IShipEntity ship = _focusPool[i];
                    _overflowShips.Remove(ship);
                    bool kept = ship.CurrentOrder == UnitOrderType.Attack &&
                        _memory.OverflowTargets.TryGetValue(ship, out IEntity previous) &&
                        (previous == next || HoldsSentTarget(ship, previous));
                    if (kept)
                    {
                        continue;
                    }

                    NoteSentTarget(ship, next, false);
                    _memory.OverflowTargets[ship] = next;
                    _focusReceivers.Add(context.Receivers[ship]);
                }
                _focusPool.RemoveRange(0, take);
                if (_focusReceivers.Count > 0)
                {
                    using (ShipOrderTelemetry.Detail("path=focusNext"))
                    {
                        _unitOrderService.IssueAttack(_focusReceivers, next);
                    }
                }
            }
        }

        private void IssueOverflowAttackMove(EnemyStrategicContext context, IEntity target)
        {
            if (_overflowShips.Count == 0)
            {
                return;
            }

            List<IEntity> receivers = new List<IEntity>();
            foreach (IShipEntity ship in _overflowShips)
            {
                // An overflow ship attack-moving on a live target it was sent to less than MIN_TARGET_SECONDS ago
                // keeps it: the group target changing is no reason to turn every ship (strike early switches).
                if (ship.CurrentOrder == UnitOrderType.AttackMove &&
                    _memory.OverflowTargets.TryGetValue(ship, out IEntity previous) &&
                    (previous == target || HoldsSentTarget(ship, previous)))
                {
                    continue;
                }

                NoteSentTarget(ship, target, false);
                _memory.OverflowTargets[ship] = target;
                receivers.Add(context.Receivers[ship]);
            }

            if (receivers.Count > 0)
            {
                using (ShipOrderTelemetry.Detail("path=strikeOverflow"))
                {
                    _unitOrderService.IssueAttackMove(receivers, target.GetFacade<IEntityTransformFacade>().Transform.position);
                }
            }
        }

        // A marker attack fills the focus fire limit with slot holders first, then the nearest ships; the rest
        // attack-move to the target.
        internal void IssueCappedMarkerAttack(EnemyStrategicContext context, List<IEntity> receivers,
            IEntity target)
        {
            _strikeOrder.Clear();
            _overflowShips.Clear();
            // Only anti-strikecraft escorts attack a squadron, as in the strike (battle 20261207_125225: a Venator,
            // Procursator, ISD II and Gladiator were sent after the Millennium Falcon by a marker attack).
            bool strikecraft = target.Status.ShipClass.IsStrikecraft();
            foreach (IShipEntity ship in context.Ships)
            {
                IEntity receiver = context.Receivers[ship];
                if (!receivers.Contains(receiver))
                {
                    continue;
                }

                if (strikecraft && !receiver.GetFacade<IAbilityCasterFacade>().PicksStrikecraft)
                {
                    _overflowShips.Add(ship);
                }
                else
                {
                    _strikeOrder.Add(ship);
                }
            }
            Vector3 targetPosition = target.GetFacade<IEntityTransformFacade>().Transform.position;
            int limit = StrikeLimit(context, target, _strikeOrder, _strikeOrder.Count);
            if (_strikeOrder.Count <= limit && _overflowShips.Count == 0)
            {
                _unitOrderService.IssueAttack(receivers, target);
                return;
            }

            _strikeOrder.Sort((first, second) =>
            {
                int rank = StrikeRank(context, target, first).CompareTo(StrikeRank(context, target, second));
                return rank != 0 ? rank : EnemyZoneGeometry.PlanarDistance(first.WorldPosition, targetPosition)
                    .CompareTo(EnemyZoneGeometry.PlanarDistance(second.WorldPosition, targetPosition));
            });
            List<IEntity> attackers = new List<IEntity>(Math.Min(limit, _strikeOrder.Count));
            for (int i = 0; i < _strikeOrder.Count; i++)
            {
                if (i < limit)
                {
                    attackers.Add(context.Receivers[_strikeOrder[i]]);
                }
                else
                {
                    _overflowShips.Add(_strikeOrder[i]);
                }
            }

            if (attackers.Count > 0)
            {
                _unitOrderService.IssueAttack(attackers, target);
            }
            // Battle 20261207_152659: the ally's marker attacks (pushing with the human) sent 533 overflow
            // attack-moves; the overflow now takes the next local targets first, as in a local strike.
            IssueOverflowFocus(context, target);
            if (_overflowShips.Count == 0)
            {
                return;
            }

            List<IEntity> overflow = new List<IEntity>(_overflowShips.Count);
            foreach (IShipEntity ship in _overflowShips)
            {
                overflow.Add(context.Receivers[ship]);
            }

            using (ShipOrderTelemetry.Detail("path=markerOverflow"))
            {
                _unitOrderService.IssueAttackMove(overflow, targetPosition);
            }
        }

        /// <summary>
        /// dead | cloaked | outOfReach (the kept target was dropped), slot (same target, new formation), new (no target
        /// before, or the state does not keep targets).
        /// </summary>
        private static EnemyRetargetReason GetRetargetReason(IEntity previous, IEntity target, bool keepTargets)
        {
            if (previous == null)
            {
                return EnemyRetargetReason.New;
            }

            if (previous == target)
            {
                return EnemyRetargetReason.Slot;
            }

            if (previous.Status.IsDestroyed)
            {
                return EnemyRetargetReason.Dead;
            }

            if (previous.IsCloaked())
            {
                return EnemyRetargetReason.Cloaked;
            }

            return keepTargets ? EnemyRetargetReason.OutOfReach : EnemyRetargetReason.New;
        }


        /// <summary>
        /// P0 telemetry (2026-12-05): a strike or overflow ship sent at another target than its last one adds a
        /// <c>domain=strike</c> row. No score or commitment applies here yet, so those fields read <c>na</c>.
        /// </summary>
        private void NoteSentTarget(IShipEntity ship, IEntity target, bool outOfReach)
        {
            float now = BattleClock.CurrentElapsed;
            bool known = _memory.SentTargets.TryGetValue(ship, out (IEntity Target, float Since) sent);
            if (known && sent.Target == target)
            {
                return;
            }

            _memory.SentTargets[ship] = (target, now);
            if (!known)
            {
                return;
            }

            string cause = sent.Target.Status.IsDestroyed ? "invalid:dead" : sent.Target.IsCloaked() ? "invalid:cloaked" :
                outOfReach ? "invalid:outOfReach" : "better";
            _memory.TargetSwitches.Add(FormattableString.Invariant(
                $"domain=strike; ship={ship.EntityId}; fromId={sent.Target.Id}; toId={target.Id}; fromScore=na; toScore=na; margin=na; heldSeconds={now - sent.Since:F1}; cause={cause}"));
        }

        /// <summary>
        /// The ship was sent at <paramref name="previous"/> less than <see cref="EnemyTargetCommitment.MIN_TARGET_SECONDS"/>
        /// ago and that target still stands and is visible: the per-ship form of the group commitment (battles
        /// 2026-12-05: 39–444 strike switches within 10 s per AI, most when the group target changed).
        /// </summary>
        private bool HoldsSentTarget(IShipEntity ship, IEntity previous) =>
            _memory.SentTargets.TryGetValue(ship, out (IEntity Target, float Since) sent) && sent.Target == previous &&
            !previous.Status.IsDestroyed && !previous.IsCloaked() &&
            BattleClock.CurrentElapsed - sent.Since < EnemyTargetCommitment.MIN_TARGET_SECONDS;

        /// <summary>
        /// The ship stays on its own target instead of <paramref name="target"/>: an attacking ship whose state keeps
        /// targets (<paramref name="keepTargets"/>) and whose target is in reach, or any ship sent at a live target less
        /// than <see cref="EnemyTargetCommitment.MIN_TARGET_SECONDS"/> ago (an attacker only while it still reaches it).
        /// </summary>
        private bool KeepsOwnTarget(EnemyStrategicContext context, IShipEntity ship, IEntity target, bool keepTargets)
        {
            if (!_memory.SentTargets.TryGetValue(ship, out (IEntity Target, float Since) sent) ||
                sent.Target == null || sent.Target == target)
            {
                return false;
            }

            bool attacking = ship.CurrentOrder == UnitOrderType.Attack;
            if (attacking && keepTargets && KeepsTarget(context, ship, sent.Target))
            {
                return true;
            }

            return HoldsSentTarget(ship, sent.Target) && (!attacking || KeepsTarget(context, ship, sent.Target));
        }

        /// <summary>
        /// Carriers attack from the gun line's side of the target at their own weapon range, behind the gun ships,
        /// instead of a close battle-formation slot. The attack order keeps the target for their guarding bombers.
        /// </summary>
        private void ApplyCarrierStandoff(EnemyStrategicContext context, IEntity target, List<Vector3> offsets)
        {
            Vector3 targetPosition = target.GetFacade<IEntityTransformFacade>().Transform.position;
            Vector3 gunLine = Vector3.zero;
            int gunShips = 0;
            foreach (IShipEntity ship in _strikeShips)
            {
                if (IsCarrier(context, ship))
                {
                    continue;
                }

                gunLine += ship.WorldPosition;
                gunShips++;
            }
            for (int i = 0; i < _strikeShips.Count; i++)
            {
                IShipEntity ship = _strikeShips[i];
                if (!IsCarrier(context, ship))
                {
                    continue;
                }

                float weaponRange = context.Receivers[ship].GetFacade<IUnitCombatObserverFacade>().WeaponRange;
                // Without guns the attack state cannot judge range; the carrier keeps its formation slot.
                if (weaponRange <= 0f)
                {
                    continue;
                }

                Vector3 side = (gunShips > 0 ? gunLine / gunShips : ship.WorldPosition) - targetPosition;
                side.y = 0f;
                if (side.sqrMagnitude <= Mathf.Epsilon)
                {
                    continue;
                }

                float targetRadius = target.TryGetFacade(out INavigationFootprintFacade footprint)
                    ? footprint.NavigationRadius : 0f;
                offsets[i] = side.normalized * (targetRadius + ship.NavigationRadius + weaponRange);
            }
        }

        private static bool KeepsTarget(EnemyStrategicContext context, IShipEntity ship, IEntity target)
        {
            // A destroyed or cloaked target is dropped before its position is read.
            if (target.Status.IsDestroyed || target.IsCloaked())
            {
                return false;
            }

            float weaponRange = context.Receivers[ship].GetFacade<IUnitCombatObserverFacade>().WeaponRange;
            float targetRadius = target.TryGetFacade(out INavigationFootprintFacade footprint)
                ? footprint.NavigationRadius : 0f;
            return EnemyAttackTargetRules.KeepsTarget(false, false, ship.WorldPosition,
                target.GetFacade<IEntityTransformFacade>().Transform.position, weaponRange + targetRadius);
        }

        /// <summary>A ship whose hangar can still launch or still has squadrons out.</summary>
        private static bool IsCarrier(EnemyStrategicContext context, IShipEntity ship) =>
            context.Receivers[ship].TryGetFacade(out IHangarAirWingFacade airWing) &&
            (airWing.CanLaunch || airWing.LaunchedCount > 0);

        internal List<Vector3> BattleOffsets(BattleSlots slots, IReadOnlyList<IShipEntity> ships,
            int count, IEntity target) => BattleOffsets(slots, ships, count, target, out _);

        private List<Vector3> BattleOffsets(BattleSlots slots, IReadOnlyList<IShipEntity> ships,
            int count, IEntity target, out bool rebuilt)
        {
            Dictionary<IShipEntity, FormationPoint> battleOffsets = slots.Offsets;
            bool rebuild = slots.Target != target;
            if (rebuild)
            {
                battleOffsets.Clear();
            }
            // A new target re-slots everyone; ships joining the same target only get slots of their own, so
            // ships already engaged keep their orders.
            _positions.Clear();
            _radii.Clear();
            _newSlotShips.Clear();
            for (int i = 0; i < count; i++)
            {
                if (battleOffsets.ContainsKey(ships[i]))
                {
                    continue;
                }

                _newSlotShips.Add(ships[i]);
                _positions.Add(ToPoint(ships[i].WorldPosition));
                _radii.Add(ships[i].NavigationRadius);
            }
            if (_newSlotShips.Count > 0)
            {
                SurroundFormation.CalculateDestinations(_positions, _radii,
                    default, _destinations,
                    target.TryGetFacade(out INavigationFootprintFacade footprint)
                        ? footprint.NavigationRadius : 0f);
                for (int i = 0; i < _newSlotShips.Count; i++)
                {
                    battleOffsets.Add(_newSlotShips[i], _destinations[i]);
                }
            }
            rebuilt = rebuild;
            slots.Target = target;
            List<Vector3> offsets = new List<Vector3>(count);
            for (int i = 0; i < count; i++)
            {
                FormationPoint offset = battleOffsets[ships[i]];
                offsets.Add(ToVector(offset));
            }
            return offsets;
        }

        private static List<IEntity> Resolve(EnemyStrategicContext context,
            IReadOnlyList<IShipEntity> ships, int count)
        {
            List<IEntity> receivers = new List<IEntity>(count);
            for (int i = 0; i < count; i++)
            {
                receivers.Add(context.Receivers[ships[i]]);
            }

            return receivers;
        }

    }
}
