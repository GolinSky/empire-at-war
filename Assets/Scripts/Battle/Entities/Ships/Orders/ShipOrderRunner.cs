using static EmpireAtWar.Battle.Navigation.FormationConversion;
using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.Ships
{
    /// <summary>
    /// Turns the ship's current order into a state and is the only place that changes ship state.
    /// </summary>
    public sealed class ShipOrderRunner
    {
        private readonly IShipMovement _movement;
        private readonly IWeaponComponent _weapon;
        private readonly ShipAbilityService _abilities;
        private readonly IAbilityCasterFacade _abilityCaster;
        private readonly IRadarComponent _radar;
        private readonly ITeamContacts _teamContacts;
        private readonly PlayerId _owner;
        private readonly IFocusFireClaim _focusFire;
        private readonly UnitOrderGroups _orderGroups;
        private readonly List<IEntity> _ownCandidates = new List<IEntity>();
        private readonly List<IEntity> _teamCandidates = new List<IEntity>();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private readonly ShipOrderTelemetrySource _telemetrySource;
#endif

        private readonly UnitOrderModel _orders;
        private readonly ShipStateMachine _stateMachine;
        private readonly IdleState _idleState;
        private readonly NavigateState _navigateState;
        private readonly AttackTargetState _attackTargetState;
        private readonly AttackMoveState _attackMoveState;
        private readonly GuardState _guardState;
        private readonly HuntState _huntState;
        private readonly AbilityApproachState _abilityApproachState;
        private ShipAbilityId _pendingAbilityId;
        private IEntity _pendingAbilityTarget;

        // Team-vision replacement search around the dead target; ships do not cross the map for one.
        private const float REPLACEMENT_RADIUS = 1500f;

        private UnitOrderType? _replicaOrder;
        private readonly ShipOrderPace _pace;
        // Seconds since the last Issue; the AI order dwell reads it (2026-11-30 turn-back fix N3).
        private float _orderAge;

        // Online clients show the host's order; ships there never run their own (see ApplyReplicaOrder).
        public UnitOrderType CurrentOrder => _replicaOrder ??
            (_pendingAbilityTarget != null ? UnitOrderType.UseAbility : _orders.Current);
        public IEntity AttackTarget => _replicaOrder.HasValue
            ? _replicaOrder == UnitOrderType.Attack ? _replicaAttackTarget : null
            : CurrentOrder == UnitOrderType.Attack ? _orders.Target : null;
        public int OrderRevision => _orders.Revision;
        /// <summary>Attack-move ship stopped on the way to fight a warship that hit it (W66: the AI group reads this).</summary>
        /// <summary>Online client: the host just gave this ship a new order.</summary>
        public event Action<UnitOrderType> ReplicaOrderIssued;

        // Online client: the host's attack-order target, so automatic abilities pick by the same rule as the host.
        private IEntity _replicaAttackTarget;

        public void ApplyReplicaOrder(UnitOrderType order, IEntity attackTarget, bool isNewOrder)
        {
            _replicaOrder = order;
            _replicaAttackTarget = attackTarget;
            if (isNewOrder) ReplicaOrderIssued?.Invoke(order);
        }
        public bool IsAbilityFacing { get; private set; }

        public void BeginAbilityFacing()
        {
            _movement.CancelCombatHold();
            IsAbilityFacing = true;
            _stateMachine.SetState(_idleState);
            _movement.Stop();
            RecordOrder("ability-facing", "Ability temporarily controls facing.");
        }

        public void FaceAbility(Vector3 direction) => _movement.LookInDirection(direction);

        public void EndAbilityFacing()
        {
            if (!IsAbilityFacing) return;
            IsAbilityFacing = false;
            StartOrder();
            RecordOrder("ability-resume", "Underlying order resumed after ability facing.");
        }

        public ShipOrderRunner(IShipMovement movement, IWeaponComponent weapon,
            UnitOrderModel orders, ShipStateMachine stateMachine,
            IdleState idleState, NavigateState navigateState,
            AttackTargetState attackTargetState, AttackMoveState attackMoveState, GuardState guardState,
            HuntState huntState, AbilityApproachState abilityApproachState,
            ShipAbilityService abilities, IAbilityCasterFacade abilityCaster, IRadarComponent radar
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            , ShipOrderTelemetrySource telemetrySource
#endif
            , ITeamContacts teamContacts, PlayerId owner, IFocusFireClaim focusFire, UnitOrderGroups orderGroups)
        {
            _orderGroups = orderGroups;
            _focusFire = focusFire;
            _teamContacts = teamContacts;
            _owner = owner;
            _orders = orders;
            _stateMachine = stateMachine;
            _movement = movement;
            _weapon = weapon;
            _idleState = idleState;
            _navigateState = navigateState;
            _attackTargetState = attackTargetState;
            _attackMoveState = attackMoveState;
            _guardState = guardState;
            _huntState = huntState;
            _abilityApproachState = abilityApproachState;
            _abilities = abilities;
            _abilityCaster = abilityCaster;
            _radar = radar;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _telemetrySource = telemetrySource;
#endif
            _pace = new ShipOrderPace(movement, orders);
        }

        public void Start()
        {
            _stateMachine.SetState(_idleState);
            RecordOrder("start", "Ship initialized in Idle.");
        }

        public void Tick(float deltaTime)
        {
            _orderAge += deltaTime;
            if (IsAbilityFacing)
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                ShipOrderTelemetry.Sample(_telemetrySource, _abilityCaster, _orders, _movement, _weapon, _radar, "AbilityFacing");
#endif
                return;
            }
            _stateMachine.Tick(deltaTime);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            bool attacking = _stateMachine.CurrentState == _attackTargetState;
            string attackEvent = attacking ? _attackTargetState.TakeAttackEvent() : null;
            if (attackEvent != null)
                ShipOrderTelemetry.Record(_telemetrySource, _abilityCaster, _orders, _movement, _weapon, _radar,
                    attackEvent.StartsWith("leg:") ? "attackLeg" : "attackHold", attackEvent,
                    nameof(AttackTargetState), _attackTargetState.AttackDiagnostics);
            string planEvent = (_movement as IShipMovementDiagnostics)?.TakePlanEvent();
            // Pace group of this order (one spatial cluster): lets telemetry spot a group splitting around an obstacle.
            if (planEvent != null && _pace.IsJoined)
                planEvent += string.Format(System.Globalization.CultureInfo.InvariantCulture, " group={0}.{1}",
                    _pace.Cluster.OrderId, System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(_pace.Cluster));
            RecordMovementEvent("plan", planEvent);
            RecordMovementEvent("turn", (_movement as IShipMovementDiagnostics)?.TakeTurnEvent());
            RecordMovementEvent("avoid", (_movement as IShipMovementDiagnostics)?.TakeAvoidanceEvent());
            RecordMovementEvent("facing", (_movement as IShipMovementDiagnostics)?.TakeFacingEvent());
            if (_stateMachine.CurrentState == _attackMoveState)
                RecordMovementEvent("attackMove", _attackMoveState.TakeAttackMoveEvent());
#endif
            if (_stateMachine.CurrentState.IsComplete) CompleteOrder();
            if (_pace.IsJoined) _pace.Update(deltaTime, IsPacingActive());
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (ShipOrderTelemetry.IsSampleDue(_telemetrySource, _orders))
            {
                attacking = _stateMachine.CurrentState == _attackTargetState;
                ShipOrderTelemetry.Sample(_telemetrySource, _abilityCaster, _orders, _movement, _weapon, _radar,
                    _stateMachine.CurrentState.GetType().Name,
                    attacking ? _attackTargetState.AttackDiagnostics : "",
                    _stateMachine.CurrentState == _attackMoveState ? _attackMoveState.EngagementTarget : null,
                    attacking ? _attackTargetState.IsHoldingAtRange : null);
            }
#endif
        }

        public void Release()
        {
            RecordOrder("release", "Ship released; active order cancelled.");
            IsAbilityFacing = false;
            _pendingAbilityTarget = null;
            _pace.Leave();
            _orders.Clear();
            // Leaves the shared attack-move engagement so the group stops counting this ship.
            if (_stateMachine.CurrentState == _attackMoveState) _stateMachine.SetState(_idleState);
        }

        public void MoveTo(Vector3 worldPosition, PaceCluster pace = null)
        {
            if (RejectWhileAnchored(UnitOrderType.Move)) return;
            JoinOrderGroup();
            FormationPoint destination = ToPoint(worldPosition);
            if (_pendingAbilityTarget == null && _orders.Matches(UnitOrderType.Move, destination))
            {
                _pace.Join(pace);
                return;
            }
            Issue(UnitOrderType.Move, destination);
            _pace.Join(pace);
        }

        public void Attack(IEntity target, Vector3 formationOffset, PaceCluster pace = null)
        {
            JoinOrderGroup();
            EndAbilitiesBeforeCombatOrder();
            FormationPoint offset = ToPoint(formationOffset);
            bool matchedOrRefreshed = (!_orders.HoldAttackPosition && _pendingAbilityTarget == null &&
                _orders.Matches(UnitOrderType.Attack, target: target, offset: offset)) ||
                TryRefreshAttackSlot(target, offset, UnitOrderModel.NO_HARD_POINT);
            if (!matchedOrRefreshed)
                Issue(UnitOrderType.Attack, target: target, offset: offset);
            bool alreadyInRange = matchedOrRefreshed &&
                _stateMachine.CurrentState == _attackTargetState && _attackTargetState.HasReachedRange;
            _pace.Join(alreadyInRange ? null : pace);
        }

        public void AttackHardPoint(IEntity target, int hardPointId, Vector3 formationOffset, PaceCluster pace = null)
        {
            JoinOrderGroup();
            EndAbilitiesBeforeCombatOrder();
            FormationPoint offset = ToPoint(formationOffset);
            bool matchedOrRefreshed = (!_orders.HoldAttackPosition && _pendingAbilityTarget == null &&
                _orders.Matches(UnitOrderType.Attack, target: target, offset: offset,
                    targetHardPointId: hardPointId)) ||
                TryRefreshAttackSlot(target, offset, hardPointId);
            if (!matchedOrRefreshed)
                Issue(UnitOrderType.Attack, target: target, offset: offset, targetHardPointId: hardPointId);
            bool alreadyInRange = matchedOrRefreshed &&
                _stateMachine.CurrentState == _attackTargetState && _attackTargetState.HasReachedRange;
            _pace.Join(alreadyInRange ? null : pace);
        }

        private bool IsPacingActive() => _orders.Current switch
        {
            UnitOrderType.Move => _stateMachine.CurrentState == _navigateState,
            UnitOrderType.Attack => _stateMachine.CurrentState == _attackTargetState &&
                                    !_attackTargetState.HasReachedRange,
            UnitOrderType.AttackMove => _stateMachine.CurrentState == _attackMoveState &&
                                        !_attackMoveState.IsEngaging,
            _ => false
        };

        // The same target ordered again only picks a new side: the ship keeps its hold and its current leg.
        private bool TryRefreshAttackSlot(IEntity target, FormationPoint offset, int hardPointId)
        {
            if (_orders.HoldAttackPosition || _pendingAbilityTarget != null ||
                !_orders.Matches(UnitOrderType.Attack, target: target, offset: _orders.Offset,
                    targetHardPointId: hardPointId) ||
                target.Status.IsDestroyed) return false;
            _orders.UpdateOffset(offset);
            _attackTargetState.SetData(target, ToVector(offset), hardPointId);
            RecordOrder("refresh", $"Attack on {target.Id} kept; slot updated.");
            return true;
        }

        public void AttackMoveTo(Vector3 destination, AttackMoveEngagement engagement, PaceCluster pace = null)
        {
            if (RejectWhileAnchored(UnitOrderType.AttackMove)) return;
            JoinOrderGroup();
            EndAbilitiesBeforeCombatOrder();
            FormationPoint point = ToPoint(destination);
            if (_pendingAbilityTarget == null && _orders.Engagement == engagement &&
                _orders.Matches(UnitOrderType.AttackMove, point))
            {
                bool engaging = _stateMachine.CurrentState == _attackMoveState && _attackMoveState.IsEngaging;
                _pace.Join(engaging ? null : pace);
                return;
            }
            Issue(UnitOrderType.AttackMove, point, engagement: engagement);
            _pace.Join(pace);
        }

        public void Guard(IEntity friendly, Vector3 offset)
        {
            if (RejectWhileAnchored(UnitOrderType.Guard)) return;
            EndAbilitiesBeforeCombatOrder();
            FormationPoint formationOffset = ToPoint(offset);
            if (_pendingAbilityTarget == null && _orders.Matches(UnitOrderType.Guard, target: friendly, offset: formationOffset)) return;
            Issue(UnitOrderType.Guard, target: friendly, offset: formationOffset);
        }

        public void MoveAlong(IReadOnlyList<Vector3> waypoints)
        {
            if (waypoints.Count == 0 || RejectWhileAnchored(UnitOrderType.WaypointMove)) return;
            List<FormationPoint> points = new List<FormationPoint>(waypoints.Count);
            foreach (Vector3 waypoint in waypoints) points.Add(ToPoint(waypoint));
            if (_pendingAbilityTarget == null && _orders.MatchesWaypoints(points)) return;
            Issue(UnitOrderType.WaypointMove, points[0], waypoints: points);
        }

        public void Hunt()
        {
            if (RejectWhileAnchored(UnitOrderType.Hunt)) return;
            EndAbilitiesBeforeCombatOrder();
            if (_pendingAbilityTarget == null && _orders.Current == UnitOrderType.Hunt) return;
            Issue(UnitOrderType.Hunt);
        }

        public void Retreat(Vector3 destination)
        {
            // Retreat must never soft-lock behind a gravity well: it ends the well first.
            for (int i = 0; i < _abilityCaster.Slots.Count; i++)
            {
                ShipAbilitySlot slot = _abilityCaster.Slots[i];
                if (slot.Definition.Settings is { EndsOnRetreat: true })
                {
                    _abilities.TryCancel(_abilityCaster, slot.Id);
                }
            }
            FormationPoint point = ToPoint(destination);
            if (_pendingAbilityTarget == null && _orders.Matches(UnitOrderType.Retreat, point)) return;
            _weapon.ResetTarget();
            Issue(UnitOrderType.Retreat, point);
        }

        public void CastAbility(ShipAbilityId id, IEntity target, float range)
        {
            // An anchored ship cannot approach; in-range casts never reach this path.
            if (RejectWhileAnchored(UnitOrderType.UseAbility)) return;
            // A running ability that steers the hull (Ion Pulse turn) cannot be cancelled by another cast.
            if (IsAbilityFacing)
            {
                RecordOrder("rejected", $"Cast {ShipAbilityKeys.Get(id)} refused: ability controls facing.");
                return;
            }
            _movement.CancelCombatHold();
            _pendingAbilityId = id;
            _pendingAbilityTarget = target;
            IsAbilityFacing = false;
            _abilityApproachState.SetData(target, range);
            _stateMachine.SetState(_abilityApproachState);
            RecordOrder("ability-approach", $"Approaching ability {ShipAbilityKeys.Get(id)} target {target.Id} within {range}.");
        }

        public void Stop()
        {
            _weapon.ResetTarget();
            Issue(UnitOrderType.None);
        }

        private void EndAbilitiesBeforeCombatOrder()
        {
            for (int i = 0; i < _abilityCaster.Slots.Count; i++)
            {
                ShipAbilitySlot slot = _abilityCaster.Slots[i];
                if (slot.Definition.Settings is { EndsOnCombatOrder: true })
                {
                    _abilities.TryCancel(_abilityCaster, slot.Id);
                }
            }
        }

        // T0 (plan Ship_Speed_Planning_SIPP): the ship joins the group of the order it is given now (or a group of its
        // own outside a group order); closeIn, closeToRange and stallRetry re-plans keep it.
        private void JoinOrderGroup() => _movement.JoinOrderGroup(_orderGroups.Take(), _orderGroups.Formation);

        // Movement orders are refused, not queued: the current order stays and nothing replays when the well ends.
        private bool RejectWhileAnchored(UnitOrderType type)
        {
            if (!_abilityCaster.Modifiers.IsAnchored) return false;
            RecordOrder("rejected", $"{type} refused: anchored by gravity well.");
            return true;
        }

        private void Issue(UnitOrderType type, FormationPoint destination = default,
            IEntity target = null, FormationPoint offset = default,
            IReadOnlyList<FormationPoint> waypoints = null, int targetHardPointId = UnitOrderModel.NO_HARD_POINT,
            AttackMoveEngagement engagement = null, bool holdAttackPosition = false)
        {
            _movement.CancelCombatHold();
            JoinOrderGroup();
            _orderAge = 0f;
            if (_orders.Current != UnitOrderType.None || _pendingAbilityTarget != null)
                RecordOrder("cancel", $"Replaced by {type}.");
            _pendingAbilityTarget = null;
            _pace.Leave();
            _orders.Replace(type, destination, target, offset, waypoints, targetHardPointId, engagement, holdAttackPosition);
            RecordOrder("issued", "Requested order before state entry.");
            // A running ability that steers the hull (Ion Pulse turn) cannot be cancelled by orders:
            // the new order waits and starts from EndAbilityFacing.
            if (IsAbilityFacing)
            {
                RecordOrder("ability-queued", $"{type} starts after ability facing.");
                return;
            }
            StartOrder();
        }

        private void StartOrder()
        {
            switch (_orders.Current)
            {
                case UnitOrderType.Move:
                case UnitOrderType.WaypointMove:
                case UnitOrderType.Retreat:
                    _navigateState.SetWorldDestination(ToVector(_orders.Destination));
                    _stateMachine.SetState(_navigateState);
                    break;
                case UnitOrderType.Attack:
                    if (_orders.Target.Status.IsDestroyed)
                    {
                        Stop();
                        break;
                    }

                    _attackTargetState.SetData(_orders.Target, ToVector(_orders.Offset),
                        _orders.TargetHardPointId, _orders.HoldAttackPosition);
                    _stateMachine.SetState(_attackTargetState);
                    break;
                case UnitOrderType.AttackMove:
                    _attackMoveState.SetData(ToVector(_orders.Destination), _orders.Engagement);
                    _stateMachine.SetState(_attackMoveState);
                    break;
                case UnitOrderType.Guard:
                    if (_orders.Target.Status.IsDestroyed)
                    {
                        Stop();
                        break;
                    }

                    _guardState.SetData(_orders.Target, ToVector(_orders.Offset));
                    _stateMachine.SetState(_guardState);
                    break;
                case UnitOrderType.Hunt:
                    _stateMachine.SetState(_huntState);
                    break;
                default:
                    _movement.Stop();
                    _stateMachine.SetState(_idleState);
                    break;
            }
        }

        // Own radar before team vision, the dead target's class first. Enemies with a free focus fire slot come before
        // full ones; a full one is taken only when nothing else is in reach.
        // Only anti-strikecraft escorts chain attacks onto squadrons: a Heavy Dreadnought turned after Vultures and
        // Coyotes kill after kill (battle 2026-12-01 19:07: 103 of 266 replacements were squadrons).
        private bool MayReplaceWith(IEntity enemy) =>
            _abilityCaster.PicksStrikecraft || !enemy.Status.ShipClass.IsStrikecraft();

        private IEntity FindReplacement()
        {
            ShipClass? deadClass = _attackTargetState.LastTargetClass;
            _ownCandidates.Clear();
            for (int i = 0; i < _radar.Enemies.Count; i++)
                if (MayReplaceWith(_radar.Enemies[i]) && ShipEngagement.CanEngage(_radar.Enemies[i], _movement, _weapon))
                    _ownCandidates.Add(_radar.Enemies[i]);
            _teamCandidates.Clear();
            _teamContacts.FillVisibleHostiles(_owner, _movement.CurrentPosition, REPLACEMENT_RADIUS,
                _teamCandidates);
            for (int i = _teamCandidates.Count - 1; i >= 0; i--)
                if (!MayReplaceWith(_teamCandidates[i]) ||
                    !ShipEngagement.CanEngage(_teamCandidates[i], _movement, _weapon))
                    _teamCandidates.RemoveAt(i);
            if (HasOpenCandidate(_ownCandidates) || HasOpenCandidate(_teamCandidates))
            {
                RemoveFullCandidates(_ownCandidates);
                RemoveFullCandidates(_teamCandidates);
            }
            // User 2026-12-07: an AI ship takes no full target after a kill (battle 20261207_125225: 14 ships on one
            // fresh MC80b); it attack-moves to the fight, where its facing pick follows the slots too.
            else if (_focusFire.AppliesToEveryPick) return null;

            IEntity own = ShipEngagement.FindNearestEnemy(_ownCandidates, _movement, _weapon, deadClass);
            if (own != null && own.Status.ShipClass == deadClass) return own;
            IEntity team = ShipEngagement.FindNearestEnemy(_teamCandidates, _movement, _weapon, deadClass);
            return team != null && team.Status.ShipClass == deadClass ? team : own ?? team;
        }

        public float GetEngagementRange(ShipClass targetClass) => _weapon.GetEngagementRange(targetClass);

        public bool TryGetNearestEnemyInHeldReach(out Vector3 enemyPosition) =>
            ShipEngagement.TryGetNearestInHeldReach(_radar, _movement, _weapon, out enemyPosition);

        public float CurrentOrderAge => _orderAge;

        public bool IsInHeldReach(IEntity enemy) => ShipEngagement.CanEngage(enemy, _movement, _weapon, isHolding: true);

        /// <summary>Telemetry only: the AI did not send <paramref name="refused"/> because this ship is fighting.</summary>
        public void NoteOrderKept(UnitOrderType refused, string reason) =>
            RecordOrder("kept", "kept=" + reason + " refused=" + refused);

        private Vector3 GetFightApproach() =>
            GetFightApproach(_attackTargetState.LastTargetPosition, _attackTargetState.LastTargetClass.Value);

        // At engagement range of that class on the line to the fight.
        private Vector3 GetFightApproach(Vector3 fight, ShipClass targetClass) =>
            ShipEngagement.FireRangePoint(_movement.CurrentPosition, fight, _weapon.GetEngagementRange(targetClass));

        private bool HasOpenCandidate(List<IEntity> candidates)
        {
            foreach (IEntity candidate in candidates)
                if (_focusFire.HasSlot(candidate)) return true;
            return false;
        }

        private void RemoveFullCandidates(List<IEntity> candidates)
        {
            for (int i = candidates.Count - 1; i >= 0; i--)
                if (!_focusFire.HasSlot(candidates[i])) candidates.RemoveAt(i);
        }

        private void CompleteOrder()
        {
            if (_pendingAbilityTarget != null)
            {
                RecordOrder("ability-complete", _abilityApproachState.IsInRange
                    ? "Ability approach reached cast range." : "Ability approach ended without cast range.");
                IEntity target = _pendingAbilityTarget;
                _pendingAbilityTarget = null;
                _movement.Stop();
                _stateMachine.SetState(_idleState);
                // Keep the underlying order, including its waypoint index and shared engagement.
                if (_abilityApproachState.IsInRange)
                    _abilities.TryActivate(_abilityCaster, _pendingAbilityId, target);
                if (!IsAbilityFacing) StartOrder();
                return;
            }

            if (_orders.Current == UnitOrderType.WaypointMove && _orders.AdvanceWaypoint(out FormationPoint next))
            {
                _navigateState.SetWorldDestination(ToVector(next));
                _stateMachine.SetState(_navigateState);
                RecordOrder("waypoint", "Advanced to next waypoint.");
                return;
            }

            if (_orders.Current == UnitOrderType.Attack && _orders.Target.Status.IsDestroyed)
            {
                RecordOrder("complete", "Attack target destroyed; checking contacts in weapons reach.");
                IEntity nextTarget = FindReplacement();
                if (nextTarget != null)
                {
                    Issue(UnitOrderType.Attack, target: nextTarget, holdAttackPosition: true);
                    return;
                }

                // Nothing in reach (a back-line ship): close up to firing range of the fight instead of idling.
                RecordOrder("complete", "Attack target destroyed; nothing in reach, attack-moving to the fight.");
                Issue(UnitOrderType.AttackMove, ToPoint(GetFightApproach()), engagement: new AttackMoveEngagement());
                return;
            }

            // A replacement target held from the ship's spot drifted out of reach: follow the fight, not idle.
            if (_orders.Current == UnitOrderType.Attack && _orders.HoldAttackPosition)
            {
                RecordOrder("complete", "Attack target left weapons reach; attack-moving to the fight.");
                IEntity lost = _orders.Target;
                Vector3 fight = lost.GetFacade<IEntityTransformFacade>().Transform.position;
                Issue(UnitOrderType.AttackMove, ToPoint(GetFightApproach(fight, lost.Status.ShipClass)),
                    engagement: new AttackMoveEngagement());
                return;
            }

            RecordOrder("complete", _orders.Target != null && _orders.Target.Status.IsDestroyed
                ? "Target destroyed; no replacement order." : "State completed; returning to Idle.");
            // Idle never gives itself an order: only the player or the AI moves it again.
            _orders.Clear();
            _stateMachine.SetState(_idleState);
        }

        // Telemetry only: route plans, in-place turns and attack-move goal changes, with the facing target of the state.
        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private void RecordMovementEvent(string kind, string movementEvent)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (movementEvent == null) return;
            bool attacking = _stateMachine.CurrentState == _attackTargetState;
            ShipOrderTelemetry.Record(_telemetrySource, _abilityCaster, _orders, _movement, _weapon, _radar, kind,
                movementEvent, _stateMachine.CurrentState.GetType().Name,
                attacking ? _attackTargetState.AttackDiagnostics : "",
                _stateMachine.CurrentState == _attackMoveState ? _attackMoveState.EngagementTarget : null,
                attacking ? _attackTargetState.IsHoldingAtRange : null);
#endif
        }

        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private void RecordOrder(string kind, string reason)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            string state = _stateMachine.CurrentState != null ? _stateMachine.CurrentState.GetType().Name : "uninitialized";
            ShipOrderTelemetry.Record(_telemetrySource, _abilityCaster, _orders, _movement, _weapon, _radar,
                kind, reason, state);
#endif
        }

    }
}
