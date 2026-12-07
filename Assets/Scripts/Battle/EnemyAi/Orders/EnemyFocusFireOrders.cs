using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Orders;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Focus fire (approach 5): how many ships one target takes (<see cref="StrikeLimit"/>), which strike ships go over
    /// the limit, where the overflow goes (the next local targets, else an attack-move), and the capped marker attack.
    /// One per <see cref="EnemyStrikeOrders"/>; its lists are scratch, refilled by each strike.
    /// </summary>
    internal sealed class EnemyFocusFireOrders
    {
        private readonly EnemyTaskForceMemory _memory;
        private readonly EnemyShipTargetCommitment _commitment;
        private readonly IUnitOrderService _unitOrderService;
        private readonly IFocusFireSlots _focusFire;
        /// <summary>Strike ships over the focus fire limit; they attack-move to the target instead (approach 5).</summary>
        private readonly List<IShipEntity> _overflowShips = new List<IShipEntity>();
        private readonly List<IShipEntity> _strikeOrder = new List<IShipEntity>();
        private readonly List<IShipEntity> _keptTargetShips = new List<IShipEntity>();
        private readonly List<IShipEntity> _focusPool = new List<IShipEntity>();
        private readonly List<IEntity> _focusReceivers = new List<IEntity>();

        internal EnemyFocusFireOrders(EnemyTaskForceMemory memory, EnemyShipTargetCommitment commitment,
            IUnitOrderService unitOrderService, IFocusFireSlots focusFire)
        {
            _memory = memory;
            _commitment = commitment;
            _unitOrderService = unitOrderService;
            _focusFire = focusFire;
        }

        /// <inheritdoc cref="EnemyStrikeRules.GetStrikeLimit"/>
        internal int StrikeLimit(EnemyStrategicContext context, IEntity target, IReadOnlyList<IShipEntity> ships,
            int count) => EnemyStrikeRules.GetStrikeLimit(_focusFire, context, target, ships, count);

        internal int StrikeRank(EnemyStrategicContext context, IEntity target, IShipEntity ship) =>
            EnemyStrikeOrders.IsCarrier(context, ship) ? 0 : _focusFire.Holds(context.Receivers[ship], target) ? 1 : 2;

        /// <summary>The last <see cref="SplitStrikeOverflow"/> kept the ship on its own target.</summary>
        internal bool IsKeptOnOwnTarget(IShipEntity ship) => _keptTargetShips.Contains(ship);

        /// <summary>
        /// Strike ships past <see cref="StrikeLimit"/> leave <paramref name="strikeShips"/> for the overflow. Carriers
        /// stay first (an attack-move would fly them onto the target), then ships already holding a slot (no churn), then
        /// the most damage on the target, or the nearest when the task force is not assembled for it.
        /// </summary>
        internal void SplitStrikeOverflow(EnemyStrategicContext context, IEntity target, List<IShipEntity> strikeShips,
            bool keepTargets)
        {
            _overflowShips.Clear();
            // A ship that keeps attacking its own target (keepTargets) adds no fire to this target and is never sent to
            // the overflow: the overflow attack-move was refused by the order dwell every tick and then cut its attack
            // (faction sweep 2026-12-05: ~1000 refused overflow orders per battle).
            // A ship also keeps a live target it was sent to less than MIN_TARGET_SECONDS ago (HoldsSentTarget).
            // Review 2026-12-06: the hold reads the last sent target, whatever role the ship had: a role change
            // (overflow ↔ strike) deleted the role's memory and re-sent the ship at once (35 / 56 role-change switches).
            _keptTargetShips.Clear();
            for (int i = strikeShips.Count - 1; i >= 0; i--)
            {
                IShipEntity ship = strikeShips[i];
                if (!_commitment.KeepsOwnTarget(context, ship, target, keepTargets))
                {
                    continue;
                }

                _keptTargetShips.Add(ship);
                strikeShips.RemoveAt(i);
            }
            // Only anti-strikecraft escorts attack a squadron; the others attack-move to it and leave it to their guns
            // (battle 2026-12-04: Nebulon-Bs turned their hulls 93 times on strike orders against squadrons).
            if (target.Status.ShipClass.IsStrikecraft())
            {
                for (int i = strikeShips.Count - 1; i >= 0; i--)
                {
                    IShipEntity ship = strikeShips[i];
                    if (context.Receivers[ship].GetFacade<IAbilityCasterFacade>().PicksStrikecraft)
                    {
                        continue;
                    }
                    _overflowShips.Add(ship);
                    strikeShips.RemoveAt(i);
                    _memory.StrikeTargets.Remove(ship);
                }
            }
            int limit = StrikeLimit(context, target, strikeShips, strikeShips.Count);
            if (strikeShips.Count > limit)
            {
                _strikeOrder.Clear();
                _strikeOrder.AddRange(strikeShips);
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
                    strikeShips.Remove(ship);
                    _memory.StrikeTargets.Remove(ship);
                }
            }

            strikeShips.AddRange(_keptTargetShips);
            foreach (IShipEntity ship in strikeShips)
            {
                _memory.OverflowTargets.Remove(ship);
            }
        }

        // Same E9 rule as the screens: an overflow ship already attack-moving on this target is not sent again.
        /// <summary>
        /// Multi-target focus fire (user 2026-12-07): the overflow ships of the local fight's strike take the next
        /// targets of <see cref="EnemyStrategicContext.LocalFocusQueue"/> in order, each with as many of the nearest
        /// ships as <see cref="StrikeLimit"/> allows; only the ships left after the queue attack-move. Battle
        /// 20261207_125225: 619 overflow attack-moves against 239 attack orders; the overflow's guns took the nearest
        /// hostile, spread over 3–9 targets or piled onto a full one.
        /// </summary>
        internal void IssueOverflowFocus(EnemyStrategicContext context, IEntity target)
        {
            IReadOnlyList<IEntity> queue = context.LocalFocusQueue;
            if (_overflowShips.Count == 0 || queue.Count == 0)
            {
                return;
            }

            _focusPool.Clear();
            foreach (IShipEntity ship in _overflowShips)
            {
                if (!EnemyStrikeOrders.IsCarrier(context, ship))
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
                        (previous == next || _commitment.HoldsSentTarget(ship, previous));
                    if (kept)
                    {
                        continue;
                    }

                    _commitment.NoteSentTarget(ship, next, false);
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

        internal void IssueOverflowAttackMove(EnemyStrategicContext context, IEntity target)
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
                    (previous == target || _commitment.HoldsSentTarget(ship, previous)))
                {
                    continue;
                }

                _commitment.NoteSentTarget(ship, target, false);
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
    }
}
