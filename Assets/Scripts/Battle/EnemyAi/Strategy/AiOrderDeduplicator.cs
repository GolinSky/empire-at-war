using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Combat;
using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Orders;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// AI order filter (round 5, E9): a move, attack-move or attack is sent again to a ship only when its target
    /// changes or its destination moves more than <see cref="SAME_POINT_DISTANCE"/> (for a running move, also more
    /// than <see cref="RUNNING_POINT_SHARE"/> of its remaining distance). A ship whose move or attack-move
    /// ended gets it again at once (order repair); an attack on the same target that ended waits
    /// <see cref="REISSUE_SECONDS"/>, which breaks Attack → None loops. An attack with formation offsets is filtered
    /// the same way and also passes when the ship's slot moves (X6). An attack whose ship now attacks another target
    /// is not a repeat (X5). Other orders pass through and reset the ship's memory. A ship fighting a warship that hit
    /// it on its attack-move keeps that fight: every order except a retreat skips it, so its group keeps going without
    /// it (W66, D3). A ship anchored by its own gravity well gets no move-type order (move, attack-move, guard,
    /// waypoints, hunt): the ship would refuse it (2026-11-29 F1). A ship with an enemy in held weapon reach keeps its
    /// order (2026-11-30 turn-back fix F4): a move-type order passes only toward that fight (its point within 90° of
    /// the nearest enemy in reach) or as an attack on an enemy already in reach; a retreat always passes. A ship keeps
    /// an order for <see cref="ORDER_DWELL_SECONDS"/> (2026-11-30 turn-back fix S1): another order type or attack target
    /// waits, which stops the strike/overflow, hold/guard and target A → B → A flips. A ship's own recent order from
    /// any issuer holds the same way (N3: <see cref="IShipEngagementFacade.CurrentOrderAge"/>).
    /// </summary>
    public sealed class AiOrderDeduplicator : IUnitOrderService
    {
        public const float SAME_POINT_DISTANCE = 50f;
        /// <summary>
        /// A running move or attack-move also keeps its point while the new one lies within this share of the ship's
        /// remaining distance to it (2026-11-29 F7: AI ships got 6–7 orders per ship-minute).
        /// </summary>
        public const float RUNNING_POINT_SHARE = 0.25f;
        public const float REISSUE_SECONDS = 10f;
        /// <summary>A running move or attack-move gets a new point no sooner than this after its last one.</summary>
        public const float REPOINT_SECONDS = 3f;
        /// <summary>
        /// S1: after an order, another order type or attack target waits this long. It passes at once for a retreat,
        /// once the ship no longer runs that order (ended, target lost, replaced) and for an attack on an enemy in held
        /// reach (battle 2026-11-30 17:32: 1,312 order-type switches within 5 s).
        /// </summary>
        public const float ORDER_DWELL_SECONDS = 8f;
        private const int PRUNE_SIZE = 256;

        private readonly IUnitOrderService _orders;
        private readonly Dictionary<IEntity, (UnitOrderType Type, IEntity Target, Vector3 Point, float At)> _issued =
            new Dictionary<IEntity, (UnitOrderType, IEntity, Vector3, float)>();
        private readonly List<IEntity> _receivers = new List<IEntity>();
        private readonly List<Vector3> _destinations = new List<Vector3>();
        private readonly List<IEntity> _retreatReceivers = new List<IEntity>();
        private readonly HashSet<IEntity> _kept = new HashSet<IEntity>();
        private readonly Dictionary<IEntity, (UnitOrderType Type, IEntity Target, float At)> _dwell =
            new Dictionary<IEntity, (UnitOrderType, IEntity, float)>();
        private readonly Dictionary<IEntity, (UnitOrderType Type, float At)> _keptNoted =
            new Dictionary<IEntity, (UnitOrderType, float)>();
        private readonly Func<float> _clock;

        private bool _resent;

        public AiOrderDeduplicator(IUnitOrderService orders) : this(orders, () => BattleClock.CurrentElapsed) { }

        /// <param name="clock">Seconds; tests step it across the order dwell.</param>
        public AiOrderDeduplicator(IUnitOrderService orders, Func<float> clock)
        {
            _orders = orders;
            _clock = clock;
        }

        /// <summary>Orders passed on, counted per receiver (W57 per-minute order rows).</summary>
        public int PassedOrders { get; private set; }

        public event Action<UnitOrder> OrderIssued
        {
            add => _orders.OrderIssued += value;
            remove => _orders.OrderIssued -= value;
        }

        public void IssueMove(IReadOnlyList<IEntity> receivers, Vector3 point, MovePace pace = MovePace.Formation)
        {
            if (Filter(receivers, UnitOrderType.Move, null, point))
            {
                using (Tag())
                {
                    _orders.IssueMove(_receivers.ToArray(), point, pace);
                }
            }
        }

        public void IssueMove(IReadOnlyList<IEntity> receivers, IReadOnlyList<Vector3> destinations)
        {
            if (Filter(receivers, destinations, UnitOrderType.Move, null))
            {
                using (Tag())
                {
                    _orders.IssueMove(_receivers.ToArray(), _destinations.ToArray());
                }
            }
        }

        public void IssueAttack(IReadOnlyList<IEntity> receivers, IEntity target, MovePace pace = MovePace.Formation)
        {
            if (Filter(receivers, UnitOrderType.Attack, target, default))
            {
                using (Tag())
                {
                    _orders.IssueAttack(_receivers.ToArray(), target, pace);
                }
            }
        }

        public void IssueAttack(IReadOnlyList<IEntity> receivers, IEntity target, IReadOnlyList<Vector3> offsets)
        {
            if (!Filter(receivers, offsets, UnitOrderType.Attack, target))
            {
                return;
            }

            using (Tag())
            {
                _orders.IssueAttack(_receivers.ToArray(), target, _destinations.ToArray());
            }
        }

        public void IssueHardPointAttack(IReadOnlyList<IEntity> receivers, IEntity target, int hardPointId,
            MovePace pace = MovePace.Formation)
        {
            if (!Pass(receivers, UnitOrderType.Attack, null, movesShip: false, target: target))
            {
                return;
            }

            using (Tag())
            {
                _orders.IssueHardPointAttack(_receivers.ToArray(), target, hardPointId, pace);
            }
        }

        public void IssueAttackMove(IReadOnlyList<IEntity> receivers, Vector3 point, MovePace pace = MovePace.Formation)
        {
            if (Filter(receivers, UnitOrderType.AttackMove, null, point))
            {
                using (Tag())
                {
                    _orders.IssueAttackMove(_receivers.ToArray(), point, pace);
                }
            }
        }

        public void IssueAttackMove(IReadOnlyList<IEntity> receivers, IReadOnlyList<Vector3> destinations)
        {
            if (Filter(receivers, destinations, UnitOrderType.AttackMove, null))
            {
                using (Tag())
                {
                    _orders.IssueAttackMove(_receivers.ToArray(), _destinations.ToArray());
                }
            }
        }

        public void IssueStop(IReadOnlyList<IEntity> receivers)
        {
            if (!Pass(receivers, UnitOrderType.None, null, movesShip: false))
            {
                return;
            }

            using (Tag())
            {
                _orders.IssueStop(_receivers.ToArray());
            }
        }

        public void IssueGuard(IReadOnlyList<IEntity> receivers, IEntity friendly)
        {
            if (!Pass(receivers, UnitOrderType.Guard, PositionOf(friendly)))
            {
                return;
            }

            using (Tag())
            {
                _orders.IssueGuard(_receivers.ToArray(), friendly);
            }
        }

        public void IssueGuard(IReadOnlyList<IEntity> receivers, IEntity friendly, IReadOnlyList<Vector3> offsets)
        {
            if (!Pass(receivers, UnitOrderType.Guard, PositionOf(friendly), offsets))
            {
                return;
            }

            using (Tag())
            {
                _orders.IssueGuard(_receivers.ToArray(), friendly, _destinations.ToArray());
            }
        }

        public void IssueWaypointMove(IReadOnlyList<IEntity> receivers, IReadOnlyList<Vector3> waypoints)
        {
            if (!Pass(receivers, UnitOrderType.WaypointMove, waypoints.Count > 0 ? (Vector3?)waypoints[0] : null))
            {
                return;
            }

            using (Tag())
            {
                _orders.IssueWaypointMove(_receivers.ToArray(), waypoints);
            }
        }

        public void IssueHunt(IReadOnlyList<IEntity> receivers)
        {
            if (!Pass(receivers, UnitOrderType.Hunt, null))
            {
                return;
            }

            using (Tag())
            {
                _orders.IssueHunt(_receivers.ToArray());
            }
        }

        // A retreat reaches every ship, a fighting one too.
        public void IssueRetreat(IReadOnlyList<IEntity> receivers)
        {
            Forget(receivers);
            StartDwell(receivers, UnitOrderType.Retreat);
            PassedOrders += receivers.Count;
            using (Tag())
            {
                _orders.IssueRetreat(receivers);
            }
        }

        public void IssueRetreat(IReadOnlyList<IEntity> receivers, Vector3 point)
        {
            // Battle 20261207_171735: a moving retreat point re-sent the retreat within 2 s 59 times and turned the
            // ships each time. A running retreat keeps its point while the new one is the same retreat: inside the
            // share of the ship's remaining way that a running move keeps (IsSameRunningPoint).
            float now = _clock();
            _retreatReceivers.Clear();
            foreach (IEntity receiver in receivers)
            {
                if (_issued.TryGetValue(receiver, out var last) && last.Type == UnitOrderType.Retreat &&
                    receiver.TryGetFacade(out IUnitOrderObserverFacade orders) &&
                    orders.CurrentOrder == UnitOrderType.Retreat && IsSameRunningPoint(receiver, last.Point, point))
                {
                    continue;
                }

                _retreatReceivers.Add(receiver);
            }
            if (_retreatReceivers.Count == 0)
            {
                return;
            }

            Forget(_retreatReceivers);
            foreach (IEntity receiver in _retreatReceivers)
            {
                _issued[receiver] = (UnitOrderType.Retreat, null, point, now);
            }

            StartDwell(_retreatReceivers, UnitOrderType.Retreat);
            PassedOrders += _retreatReceivers.Count;
            using (Tag())
            {
                _orders.IssueRetreat(_retreatReceivers.ToArray(), point);
            }
        }

        // Rows of orders passed on are tagged; a same order resent after it ended is the filter's own repair.
        private ShipOrderTelemetry.IssuerScope Tag()
        {
            ShipOrderTelemetry.IssuerScope scope = ShipOrderTelemetry.Issue(_resent ? "dedup" : "executor");
            _resent = false;
            return scope;
        }

        private bool Filter(IReadOnlyList<IEntity> receivers, UnitOrderType type, IEntity target, Vector3 point)
        {
            float now = _clock();
            Prune(now);
            _receivers.Clear();
            foreach (IEntity receiver in receivers)
            {
                if (type != UnitOrderType.Attack && IsAnchored(receiver))
                {
                    continue;
                }

                if (IsRepeat(receiver, type, target, point, now))
                {
                    continue;
                }

                if (Dwells(receiver, type, target, now))
                {
                    continue;
                }

                if (KeepsFight(receiver, type, target, target == null ? point : (Vector3?)null))
                {
                    continue;
                }

                _issued[receiver] = (type, target, point, now);
                _dwell[receiver] = (type, target, now);
                _receivers.Add(receiver);
            }
            PassedOrders += _receivers.Count;
            return _receivers.Count > 0;
        }

        /// <param name="target">Attack target with per-ship formation offsets in <paramref name="destinations"/>; null
        /// for moves.</param>
        private bool Filter(IReadOnlyList<IEntity> receivers, IReadOnlyList<Vector3> destinations, UnitOrderType type,
            IEntity target)
        {
            float now = _clock();
            Prune(now);
            _receivers.Clear();
            _destinations.Clear();
            for (int i = 0; i < receivers.Count; i++)
            {
                if (type != UnitOrderType.Attack && IsAnchored(receivers[i]))
                {
                    continue;
                }

                if (IsRepeat(receivers[i], type, target, destinations[i], now, target != null))
                {
                    continue;
                }

                if (Dwells(receivers[i], type, target, now))
                {
                    continue;
                }
                // An attack's destinations are formation offsets: its fight check uses the target.
                if (KeepsFight(receivers[i], type, target, target == null ? destinations[i] : (Vector3?)null))
                {
                    continue;
                }

                _issued[receivers[i]] = (type, target, destinations[i], now);
                _dwell[receivers[i]] = (type, target, now);
                _receivers.Add(receivers[i]);
                _destinations.Add(destinations[i]);
            }
            PassedOrders += _receivers.Count;
            return _receivers.Count > 0;
        }

        /// <summary>Orders that are not filtered: every receiver; resets their memory.</summary>
        /// <param name="point">Where the order sends the ship; null when it has no point (a fighting ship keeps its
        /// order).</param>
        /// <param name="movesShip">The order needs the ship to move: anchored and fighting ships are left out.</param>
        /// <param name="target">Hard-point attack target, for the order dwell.</param>
        private bool Pass(IReadOnlyList<IEntity> receivers, UnitOrderType type, Vector3? point,
            IReadOnlyList<Vector3> offsets = null, bool movesShip = true, IEntity target = null)
        {
            float now = _clock();
            Prune(now);
            _receivers.Clear();
            _destinations.Clear();
            for (int i = 0; i < receivers.Count; i++)
            {
                if (Dwells(receivers[i], type, target, now))
                {
                    continue;
                }

                if (movesShip && (IsAnchored(receivers[i]) || KeepsFight(receivers[i], type, null, point)))
                {
                    continue;
                }

                _issued.Remove(receivers[i]);
                _dwell[receivers[i]] = (type, target, now);
                _receivers.Add(receivers[i]);
                if (offsets != null)
                {
                    _destinations.Add(offsets[i]);
                }
            }
            PassedOrders += _receivers.Count;
            return _receivers.Count > 0;
        }

        /// <summary>
        /// The last order this filter passed to <paramref name="receiver"/> was <paramref name="type"/> toward a point
        /// within <paramref name="tolerance"/> of <paramref name="point"/>; any other order passed since clears it.
        /// </summary>
        public bool WasLastSent(IEntity receiver, UnitOrderType type, Vector3 point, float tolerance) =>
            _issued.TryGetValue(receiver, out var last) && last.Type == type &&
            new Vector2(last.Point.x - point.x, last.Point.z - point.z).sqrMagnitude <= tolerance * tolerance;

        /// <summary>
        /// X5: forgets every ship not in <paramref name="receivers"/> (the group's ships now): a ship that left the
        /// group and returns is not filtered against orders it got before.
        /// </summary>
        public void RetainOnly(IEnumerable<IEntity> receivers)
        {
            _kept.Clear();
            foreach (IEntity receiver in receivers)
            {
                _kept.Add(receiver);
            }

            _receivers.Clear();
            foreach (IEntity receiver in _issued.Keys)
            {
                if (!_kept.Contains(receiver))
                {
                    _receivers.Add(receiver);
                }
            }

            foreach (IEntity receiver in _dwell.Keys)
            {
                if (!_kept.Contains(receiver) && !_issued.ContainsKey(receiver))
                {
                    _receivers.Add(receiver); // _issued ones are in already
                }
            }

            foreach (IEntity receiver in _receivers)
            {
                _issued.Remove(receiver);
                _dwell.Remove(receiver);
            }
            _receivers.Clear();
            _kept.Clear();
        }

        // Lost ships never get another order; their entries go once the memory grows.
        private void Prune(float now)
        {
            if (_issued.Count >= PRUNE_SIZE)
            {
                _receivers.Clear();
                foreach (IEntity receiver in _issued.Keys)
                {
                    if (receiver.Status.IsDestroyed)
                    {
                        _receivers.Add(receiver);
                    }
                }

                foreach (IEntity receiver in _receivers)
                {
                    _issued.Remove(receiver);
                }
            }
            if (_keptNoted.Count >= PRUNE_SIZE)
            {
                _receivers.Clear();
                foreach (var entry in _keptNoted)
                {
                    if (now - entry.Value.At >= ORDER_DWELL_SECONDS)
                    {
                        _receivers.Add(entry.Key);
                    }
                }

                foreach (IEntity receiver in _receivers)
                {
                    _keptNoted.Remove(receiver);
                }
            }
            if (_dwell.Count < PRUNE_SIZE)
            {
                return;
            }

            _receivers.Clear();
            foreach (var entry in _dwell)
            {
                if (now - entry.Value.At >= ORDER_DWELL_SECONDS)
                {
                    _receivers.Add(entry.Key);
                }
            }

            foreach (IEntity receiver in _receivers)
            {
                _dwell.Remove(receiver);
            }
        }

        /// <summary>
        /// S1: the receiver runs another order type, or an attack on another target, that started less than
        /// <see cref="ORDER_DWELL_SECONDS"/> ago: sent by this filter, or (N3) any order a ship got from another issuer
        /// (itself, the player, a second filter, or this filter before <see cref="RetainOnly"/> dropped it). An attack
        /// on an enemy in held reach passes.
        /// </summary>
        private bool Dwells(IEntity receiver, UnitOrderType type, IEntity target, float now)
        {
            if (!receiver.TryGetFacade(out IUnitOrderObserverFacade orders))
            {
                return false;
            }

            UnitOrderType current = orders.CurrentOrder;
            bool hasFight = receiver.TryGetFacade(out IShipEngagementFacade fight);
            bool sentHere = _dwell.TryGetValue(receiver, out var last) && now - last.At < ORDER_DWELL_SECONDS &&
                            last.Type == current && (current != UnitOrderType.Attack || last.Target == orders.AttackTarget);
            bool startedRecently = hasFight && fight.CurrentOrderAge < ORDER_DWELL_SECONDS &&
                                   current is not (UnitOrderType.None or UnitOrderType.UseAbility);
            if (!sentHere && !startedRecently)
            {
                return false;
            }

            if (type == current && (type != UnitOrderType.Attack || target == orders.AttackTarget))
            {
                return false;
            }

            if (current == UnitOrderType.Attack && (orders.AttackTarget == null ||
                                                    orders.AttackTarget.Status.IsDestroyed ||
                                                    orders.AttackTarget.IsCloaked()))
            {
                return false;
            }

            if (type == UnitOrderType.Attack && target != null && hasFight && fight.IsInHeldReach(target))
            {
                return false;
            }
            // One kept row per ship and refused order type per dwell: the planners retry every tick, and the row count
            // measured retries (6,300 rows for two AIs in 25 min), not conflicts.
            if (hasFight && (!_keptNoted.TryGetValue(receiver, out var noted) || noted.Type != type ||
                             now - noted.At >= ORDER_DWELL_SECONDS))
            {
                _keptNoted[receiver] = (type, now);
                fight.NoteOrderKept(type, "dwell");
            }
            return true;
        }

        private void StartDwell(IReadOnlyList<IEntity> receivers, UnitOrderType type)
        {
            float now = _clock();
            foreach (IEntity receiver in receivers)
            {
                _dwell[receiver] = (type, null, now);
            }
        }

        /// <param name="comparePoint">An attack also compares its formation offset (X6).</param>
/// <summary>
        /// <paramref name="next"/> is the same goal as the running <paramref name="last"/>: within
        /// <see cref="RUNNING_POINT_SHARE"/> of the ship's remaining way to it (at least <see cref="SAME_POINT_DISTANCE"/>).
        /// </summary>
        private static bool IsSameRunningPoint(IEntity receiver, Vector3 last, Vector3 next)
        {
            float tolerance = SAME_POINT_DISTANCE;
            if (receiver.TryGetFacade(out IEntityTransformFacade transform))
            {
                Vector3 position = transform.Transform.position;
                tolerance = Mathf.Max(tolerance,
                    new Vector2(last.x - position.x, last.z - position.z).magnitude * RUNNING_POINT_SHARE);
            }
            return new Vector2(last.x - next.x, last.z - next.z).sqrMagnitude <= tolerance * tolerance;
        }

        private bool IsRepeat(IEntity receiver, UnitOrderType type, IEntity target, Vector3 point, float now,
            bool comparePoint = false)
        {
            if (!_issued.TryGetValue(receiver, out var last) || last.Type != type)
            {
                return false;
            }

            bool hasOrders = receiver.TryGetFacade(out IUnitOrderObserverFacade orders);
            float tolerance = SAME_POINT_DISTANCE;
            if (type is UnitOrderType.Move or UnitOrderType.AttackMove && hasOrders && orders.CurrentOrder == type &&
                receiver.TryGetFacade(out IEntityTransformFacade transform))
            {
                Vector3 position = transform.Transform.position;
                float remaining = new Vector2(last.Point.x - position.x, last.Point.z - position.z).magnitude;
                tolerance = Mathf.Max(tolerance, remaining * RUNNING_POINT_SHARE);
            }
            bool samePoint = (new Vector2(last.Point.x - point.x, last.Point.z - point.z)).sqrMagnitude <=
                             tolerance * tolerance;
            bool same = type == UnitOrderType.Attack ? last.Target == target && (!comparePoint || samePoint) : samePoint;
            // A running move or attack-move takes a new point at most every REPOINT_SECONDS (battle 20261206_181755:
            // the threat-facing defense line re-pointed ships every 0.5–1.5 s; 70% of order gaps under 2 s).
            if (!same)
            {
                return type is UnitOrderType.Move or UnitOrderType.AttackMove && hasOrders &&
                              orders.CurrentOrder == type && now - last.At < REPOINT_SECONDS;
            }
            // X5: a ship now attacking another target (another issuer re-targeted it) still needs this attack.
            bool attackingOther = hasOrders && type == UnitOrderType.Attack &&
                                  orders.CurrentOrder == UnitOrderType.Attack && orders.AttackTarget != null &&
                                  orders.AttackTarget != target;
            bool stillRunning = hasOrders && orders.CurrentOrder == type && !attackingOther;
            bool repeat = stillRunning ||
                          type == UnitOrderType.Attack && !attackingOther && now - last.At < REISSUE_SECONDS;
            if (!repeat)
            {
                _resent = true;
            }

            return repeat;
        }

        /// <summary>
        /// F4: the receiver fights an enemy in held reach and the order would take it elsewhere. An attack on an enemy
        /// already in reach passes; otherwise the order's point (the attack target's position) must lie within 90° of
        /// the nearest enemy in reach. No point → kept.
        /// </summary>
        private static bool KeepsFight(IEntity receiver, UnitOrderType type, IEntity attackTarget, Vector3? point)
        {
            if (!receiver.TryGetFacade(out IShipEngagementFacade fight) ||
                !fight.TryGetNearestEnemyInHeldReach(out Vector3 enemy))
            {
                return false;
            }

            if (attackTarget != null)
            {
                if (fight.IsInHeldReach(attackTarget))
                {
                    return false;
                }

                point = PositionOf(attackTarget);
            }
            if (point.HasValue && IsTowardFight(fight.WorldPosition, enemy, point.Value))
            {
                return false;
            }

            fight.NoteOrderKept(type, "engaged");
            return true;
        }

        /// <summary>The point lies within 90° of the bearing from <paramref name="position"/> to the enemy.</summary>
        internal static bool IsTowardFight(Vector3 position, Vector3 enemy, Vector3 point) =>
            (point.x - position.x) * (enemy.x - position.x) + (point.z - position.z) * (enemy.z - position.z) >= 0f;

        private static Vector3? PositionOf(IEntity entity) =>
            entity.TryGetFacade(out IEntityTransformFacade transform) ? (Vector3?)transform.Transform.position : null;

        private static bool IsAnchored(IEntity receiver) =>
            receiver.TryGetFacade(out ICombatModifiersFacade modifiers) && modifiers.Modifiers.IsAnchored;

        private void Forget(IReadOnlyList<IEntity> receivers)
        {
            foreach (IEntity receiver in receivers)
            {
                _issued.Remove(receiver);
            }
        }
    }
}
