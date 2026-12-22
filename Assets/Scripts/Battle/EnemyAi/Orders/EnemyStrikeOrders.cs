using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Orders;
using UnityEngine;
using BattleSlots = EmpireAtWar.Battle.EnemyAi.EnemyTaskForceMemory.BattleSlots;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// <see cref="EnemyTaskForceExecutor"/>'s strike orders: attack or hunt with the assembled body, the local fight,
    /// and the strike attack itself. Focus fire limits (<see cref="EnemyFocusFireOrders"/>), per-ship target memory
    /// (<see cref="EnemyShipTargetCommitment"/>) and battle slots (<see cref="EnemyBattleFormation"/>) are its parts; the
    /// hit-and-run cycle orders its strike ships through <see cref="IssueStrike"/> (<see cref="EnemyStrikeCycleOrders"/>).
    /// </summary>
    internal sealed class EnemyStrikeOrders
    {
        private const int READY_START_QUARTERS = 3;
        private const int READY_KEEP_QUARTERS = 2;
        private const float ANCHOR_DPS_SWITCH_FACTOR = 1.25f;

        private readonly EnemyTaskForceMemory _memory;
        private readonly EnemyBodyCohesion _cohesion;
        private readonly IUnitOrderService _unitOrderService;
        private readonly EnemyShipTargetCommitment _commitment;
        private readonly EnemyFocusFireOrders _focusFireOrders;
        private readonly EnemyBattleFormation _formation = new EnemyBattleFormation();
        private readonly Dictionary<EnemyRetargetReason, (List<IEntity> Receivers, List<Vector3> Offsets)>
            _retargetReceivers = new Dictionary<EnemyRetargetReason, (List<IEntity>, List<Vector3>)>();
        private readonly List<IShipEntity> _committedShips = new List<IShipEntity>();
        private readonly List<IShipEntity> _pushShips = new List<IShipEntity>();
        private readonly List<IShipEntity> _strikeShips = new List<IShipEntity>();

        internal EnemyStrikeOrders(EnemyTaskForceMemory memory, EnemyBodyCohesion cohesion,
            IUnitOrderService unitOrderService, IFocusFireSlots focusFire)
        {
            _memory = memory;
            _cohesion = cohesion;
            _unitOrderService = unitOrderService;
            _commitment = new EnemyShipTargetCommitment(memory);
            _focusFireOrders = new EnemyFocusFireOrders(memory, _commitment, unitOrderService, focusFire);
        }

        /// <summary>Focus fire limits and overflow orders; the defense and marker attacks use them too.</summary>
        internal EnemyFocusFireOrders FocusFire => _focusFireOrders;

        /// <summary>Battle-formation slots; the defense intercept uses them too.</summary>
        internal EnemyBattleFormation Formation => _formation;

        /// <summary>
        /// The given ships strike <paramref name="target"/> through the focus fire limit (<see cref="IssueStrikeAttack"/>).
        /// </summary>
        internal void IssueStrike(EnemyStrategicContext context, IReadOnlyList<IShipEntity> ships, IEntity target,
            BattleSlots slots, bool keepTargets, string path)
        {
            _strikeShips.Clear();
            _strikeShips.AddRange(ships);
            IssueStrikeAttack(context, target, slots, keepTargets, path);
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
            IssueStrike(context, context.Ships, target, _memory.StateSlots, keepTargets: true, path: "");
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
            bool targeted = assemble && target != null;
            if (!TryAssembleAttackers(context, target, targeted, eligibleShips, ref count,
                    out IReadOnlyList<IShipEntity> attackers))
            {
                return;
            }

            IShipEntity anchor = _cohesion.SplitBody(attackers, count);
            bool ready = CheckReady(context, target, targeted, attackNow, count);
            if (targeted && ready)
            {
                anchor = PickDpsAnchor(context, anchor);
            }
            _cohesion.RallyStragglers(context, anchor, releaseBody: !targeted);
            if (ready)
            {
                IssueReadyStrike(context, target, anchor, targeted, keepTargets);
            }
            else
            {
                HoldForCounters(context, anchor);
            }
            if (targeted)
            {
                OrderUncommittedShips(context, target, anchor, ready, count, eligibleShips, pushTarget);
            }
            else
            {
                _cohesion.StopRemaining(context, context.Ships, count);
            }
        }

        /// <summary>
        /// A targeted attack assembles its target-specific force (<see cref="EnemyTaskForceMemory.AttackForce"/>) and
        /// attacks with it; an untargeted one uses every ship. False, with every ship stopped, when no ship can damage
        /// the target or its defenders.
        /// </summary>
        private bool TryAssembleAttackers(EnemyStrategicContext context, IEntity target, bool targeted,
            IReadOnlyList<IShipEntity> eligibleShips, ref int count, out IReadOnlyList<IShipEntity> attackers)
        {
            attackers = context.Ships;
            if (targeted)
            {
                _memory.AttackForce.Assemble(context, target, count, eligibleShips);
                attackers = _memory.AttackForce.Ships;
                count = attackers.Count;
                if (count == 0)
                {
                    _memory.ActionReason = "No available ship can damage the target or its defenders.";
                    _cohesion.StopRemaining(context, context.Ships, 0);
                    return false;
                }
            }
            else
            {
                _memory.AttackForce.Clear();
            }

            return true;
        }

        /// <summary>
        /// Whether the body attacks now: an untargeted attack, an attack that goes now, or enough of the force together
        /// with its counters. Remembers the answer for the next call.
        /// </summary>
        private bool CheckReady(EnemyStrategicContext context, IEntity target, bool targeted, bool attackNow, int count)
        {
            // A force that was ready for this target keeps attacking while most of the body stays together.
            int requiredQuarters = _memory.WasReady && _memory.ReadyTarget == target
                ? READY_KEEP_QUARTERS : READY_START_QUARTERS;
            // L7: an attack that goes now does not stop its body to wait for counters (9 ships idled 30 s on Guard).
            bool ready = !targeted || attackNow ||
                _memory.Body.Count * 4 >= count * requiredQuarters && _memory.AttackForce.IsReady(context, _memory.Body);
            _memory.WasReady = ready && targeted;
            _memory.ReadyTarget = target;
            return ready;
        }

        /// <summary>A body ship with clearly more damage on the target than the anchor leads instead; held across calls.</summary>
        private IShipEntity PickDpsAnchor(EnemyStrategicContext context, IShipEntity anchor)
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
            return anchor;
        }

        /// <summary>The ready body strikes (or hunts without a target); its assigned screens attack-move instead.</summary>
        private void IssueReadyStrike(EnemyStrategicContext context, IEntity target, IShipEntity anchor, bool targeted,
            bool keepTargets)
        {
            bool sameBattleTarget = _memory.StateSlots.Target == target;
            _strikeShips.Clear();
            _memory.SupportShips.Clear();
            // The approach goes round a hostile fleet; a target of the local fight is struck at once.
            if (targeted && target != context.LocalThreatTarget &&
                _cohesion.TryIssueStrikeDetour(context, _memory.Body, target))
            {
                _strikeShips.AddRange(_memory.Body);
                return;
            }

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
                IssueScreens(context, target, sameBattleTarget);
            }
        }

        private void IssueScreens(EnemyStrategicContext context, IEntity target, bool sameBattleTarget)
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

        /// <summary>The anchor waits while required counters assemble instead of attacking piecemeal; the body guards it.</summary>
        private void HoldForCounters(EnemyStrategicContext context, IShipEntity anchor)
        {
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

        /// <summary>
        /// A targeted attack orders every ship outside its force: the assault push, the site guard, or a hold at the
        /// gather point (guarding the anchor without one). Writes the action reason.
        /// </summary>
        private void OrderUncommittedShips(EnemyStrategicContext context, IEntity target, IShipEntity anchor, bool ready,
            int count, IReadOnlyList<IShipEntity> eligibleShips, IEntity pushTarget)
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
            _focusFireOrders.SplitStrikeOverflow(context, target, _strikeShips, keepTargets);
            if (target == context.LocalThreatTarget)
            {
                _focusFireOrders.IssueOverflowFocus(context, target);
            }

            _focusFireOrders.IssueOverflowAttackMove(context, target);
            List<Vector3> offsets = _formation.BattleOffsets(slots, _strikeShips, _strikeShips.Count, target, out bool rebuilt);
            EnemyBattleFormation.ApplyCarrierStandoff(context, target, _strikeShips, offsets);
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

                if (_focusFireOrders.IsKeptOnOwnTarget(ship))
                {
                    continue;
                }

                _memory.StrikeTargets[ship] = target;
                EnemyRetargetReason reason =
                    EnemyShipTargetCommitment.GetRetargetReason(attacking ? previous : null, target, keepTargets);
                _commitment.NoteSentTarget(ship, target, reason == EnemyRetargetReason.OutOfReach);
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

        /// <summary>A ship whose hangar can still launch or still has squadrons out.</summary>
        internal static bool IsCarrier(EnemyStrategicContext context, IShipEntity ship) =>
            context.Receivers[ship].TryGetFacade(out IHangarAirWingFacade airWing) &&
            (airWing.CanLaunch || airWing.LaunchedCount > 0);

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
