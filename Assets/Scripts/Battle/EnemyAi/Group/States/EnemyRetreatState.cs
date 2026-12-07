using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Orders;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>The group pulls back to its gathering point. It has no scored rule: it is only ever forced.</summary>
    internal sealed class EnemyRetreatState : EnemyGroupState
    {
        public override EnemyStrategicState Id => EnemyStrategicState.RetreatValue;
        public override bool IsFighting => true;

        public override int CommittedShips(in EnemyGroupStateInput input) => FleetShare(input, keepOneBack: false);

        /// <summary>
        /// Disengage: hostiles near the group outmatch it away from held ground. Losing fight: the local fight turned
        /// against the group since it began (a capture group also when its live rating is lost).
        /// </summary>
        public override bool MustEnter(in EnemyGroupStateInput input, out EnemyStateBypass bypass, out string reason)
        {
            EnemyStrategicSnapshot snapshot = input.Snapshot;
            bool canPullBack = CanPullBack(snapshot);
            if (IsOutmatchedLocally(input) && canPullBack && snapshot.LocalRaw <= input.Profile.RetreatAdvantage)
            {
                bypass = EnemyStateBypass.Disengage;
                reason = "Hostiles near the fleet outmatch it away from held ground; pull back to the gathering point.";
                return true;
            }
            if (canPullBack && IsLosingLocalFight(snapshot, input.CaptureDetachment))
            {
                bypass = EnemyStateBypass.LosingFight;
                reason = "The local fight turned against the fleet since it began; pull back to the gathering point.";
                return true;
            }
            bypass = EnemyStateBypass.None;
            reason = null;
            return false;
        }

        /// <summary>
        /// The retreat latches until the gathering point is reached, at most
        /// <see cref="EnemyStrategicDecisionModel.MAX_RETREAT_LATCH_SECONDS"/>; no ships, must-spend and a joined allied
        /// assault release it.
        /// </summary>
        public override bool CanExit(in EnemyStrategicSnapshot snapshot, float heldSeconds) =>
            snapshot.HasReachedRetreatPoint || snapshot.OwnShipCount <= 0 || snapshot.MustSpend ||
            snapshot.JoinsAllyAssault || !(heldSeconds < EnemyStrategicDecisionModel.MAX_RETREAT_LATCH_SECONDS);

        public override string StayReason => "The retreat continues until the gathering point is reached.";

        public override bool IsStillValid(EnemyStrategicState next, in EnemyStrategicSnapshot snapshot,
            float lastStateScore) => snapshot.HasLocalThreat;

        public override Vector3? OrderPoint(EnemyStrategicContext context) => context.RetreatAnchor;

        /// <summary>
        /// Ships already retreating or arrived at the anchor are not re-ordered, so their slots stay stable; a new
        /// anchor re-orders everyone.
        /// </summary>
        public override void Execute(EnemyTaskForceExecutor executor, EnemyStrategicDecision decision,
            EnemyStrategicContext context, float? now)
        {
            EnemyTaskForceMemory memory = executor.Memory;
            memory.ActionReason = context.RecoveryReason;
            if (!context.Snapshot.HasSafeRetreat)
            {
                executor.Cohesion.StopRemaining(context, context.Ships, 0);
                return;
            }
            bool anchorChanged = memory.RetreatAnchor != context.RetreatAnchor;
            memory.RetreatAnchor = context.RetreatAnchor;
            List<IEntity> receivers = new List<IEntity>();
            foreach (IShipEntity ship in context.Ships)
            {
                bool arrived = memory.AssignedShips.Contains(ship) && ship.CurrentOrder == UnitOrderType.None &&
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
                    executor.UnitOrders.IssueRetreat(receivers, context.RetreatAnchor.Value);
                }
                else
                {
                    executor.UnitOrders.IssueRetreat(receivers);
                }
            }
            foreach (IShipEntity ship in context.Ships)
            {
                memory.AssignedShips.Add(ship);
            }
        }

        private static bool CanPullBack(EnemyStrategicSnapshot snapshot) =>
            snapshot.CanDisengage && snapshot.StrikePhase == EnemyStrikePhase.Idle && !snapshot.MustSpend;

        private static bool IsLosingLocalFight(EnemyStrategicSnapshot snapshot, bool captureDetachment) =>
            EnemyStrategicDecisionModel.IsLosingFight(snapshot) ||
            captureDetachment && EnemyStrategicDecisionModel.IsCaptureFightLost(snapshot);
    }
}
