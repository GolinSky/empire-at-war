using System;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// One thing a group can do (<see cref="EnemyStrategicState"/>). The state owns its gates, its late-phase weight,
    /// the ships it commits, its forced entry, its exit rule and minimum hold, and its orders; its scored rules are static fields of the
    /// state class, walked in one global order by <see cref="EnemyGroupStateMachine"/>. States are stateless and shared
    /// by every group; they never switch themselves.
    /// </summary>
    internal abstract class EnemyGroupState
    {
        public abstract EnemyStrategicState Id { get; }

        /// <summary>Production weighs ships by build time, not size: the fleet needs ships soon.</summary>
        public virtual bool NeedsQuickShips => false;

        /// <summary>The fleet defends its own station: no level-up ahead of ships, no long saving for a plan ship.</summary>
        public virtual bool DefendsBase => false;

        /// <summary>The fleet assaults a hostile base: orbital research and assault capital waves.</summary>
        public virtual bool AssaultsBase => false;

        /// <summary>From level 4 a ship bought outside the fleet plan is an assault capital.</summary>
        public virtual bool PrefersAssaultCapitals => false;

        /// <summary>The fleet fights or retreats: production keeps a replacement paid (P6).</summary>
        public virtual bool IsFighting => false;

        /// <summary>False forbids every rule of this state for this decision.</summary>
        public virtual bool Allows(in EnemyGroupStateInput input) => true;

        /// <summary>
        /// P5 (user 2026-12-06): the late game, short of the end game, fights for the enemy fleet and base over new
        /// zones. Must-spend and the end game keep their own order.
        /// </summary>
        public float PhaseScale(in EnemyStrategicSnapshot snapshot)
        {
            // Review 2026-12-06: IsLateGame was never true in the 45-min runs (0 of ~1,800 decisions); it means station
            // pressure, not a phase. The real phase: IsLatePhase.
            if (!snapshot.IsLatePhase || snapshot.IsEndGame || snapshot.MustSpend)
            {
                return 1f;
            }
            return LatePhaseScale(snapshot);
        }

        /// <summary>Ships this state sends of the group.</summary>
        public abstract int CommittedShips(in EnemyGroupStateInput input);

        /// <summary>
        /// The state this state's best rule turns into, and its reason; <paramref name="reason"/> starts as the rule's.
        /// </summary>
        public virtual EnemyStrategicState Winner(in EnemyGroupStateInput input, ref string reason) => Id;

        /// <summary>
        /// The group must enter this state whatever the scores (pull back, fight in place). <paramref name="bypass"/>
        /// skips the minimum hold of the current state; <see cref="EnemyStateBypass.None"/> keeps it.
        /// </summary>
        public virtual bool MustEnter(in EnemyGroupStateInput input, out EnemyStateBypass bypass, out string reason)
        {
            bypass = EnemyStateBypass.None;
            reason = null;
            return false;
        }

        /// <summary>Entering this state from another one skips the current state's minimum hold.</summary>
        public virtual EnemyStateBypass EntryBypass(in EnemyStrategicSnapshot snapshot) => EnemyStateBypass.None;

        /// <summary>False keeps the group in this state although another one won (a latch).</summary>
        public virtual bool CanExit(in EnemyStrategicSnapshot snapshot, float heldSeconds) => true;

        /// <summary>Reason of a decision that stays in this state because <see cref="CanExit"/> refused.</summary>
        public virtual string StayReason => "";

        /// <summary>The group stays at least this long in this state while <see cref="IsStillValid"/> holds.</summary>
        public virtual float MinSeconds(in EnemyStrategicSnapshot snapshot) => EnemyStrategicDecisionModel.MIN_STATE_SECONDS;

        /// <summary>
        /// This state, the current one, still holds against <paramref name="next"/>; <paramref name="lastStateScore"/>
        /// is the best score of the rules this state continues with (<see cref="ContinuesWith"/>).
        /// </summary>
        public virtual bool IsStillValid(EnemyStrategicState next, in EnemyStrategicSnapshot snapshot,
            float lastStateScore) => lastStateScore > 0f;

        /// <summary>Rules of <paramref name="ruleState"/> count as this state's own score for its minimum hold.</summary>
        public virtual bool ContinuesWith(EnemyStrategicState ruleState) => ruleState == Id;

        /// <summary>
        /// Where a point-based state sends the ships (W49: a new state with the same point keeps their assignments);
        /// target-based states (attack, hunt, defense, engage) have none.
        /// </summary>
        public virtual Vector3? OrderPoint(EnemyStrategicContext context) => null;

        /// <summary>
        /// Orders the group's ships through <paramref name="executor"/>'s order pieces. The executor has already pruned
        /// its memory and applied the strike cycle; the group has ships.
        /// </summary>
        public abstract void Execute(EnemyTaskForceExecutor executor, EnemyStrategicDecision decision,
            EnemyStrategicContext context, float? now);

        /// <summary>
        /// Clears this state's own memory when the group leaves it for another order point. A switch to the same order
        /// point (W49) keeps every assignment, so the exit of each state entered since then runs at the next switch
        /// that changes the point. Memory several states use (body, assignments, strike targets) the executor clears.
        /// </summary>
        public virtual void Exit(EnemyTaskForceMemory memory)
        {
        }

        /// <summary>Hostiles near the group outmatch it.</summary>
        protected static bool IsOutmatchedLocally(in EnemyGroupStateInput input) =>
            input.Snapshot.OwnShipCount > 0 && input.Snapshot.HasLocalThreat &&
            input.Snapshot.LocalAdvantage <= input.Profile.RetreatAdvantage;

        /// <summary>Weight of this state's rules in the late phase (<see cref="PhaseScale"/>).</summary>
        protected virtual float LatePhaseScale(in EnemyStrategicSnapshot snapshot) => 1f;

        /// <summary>
        /// The difficulty's share of the fleet, at least one ship; <paramref name="keepOneBack"/> keeps one ship home
        /// from a fleet of three or more.
        /// </summary>
        protected static int FleetShare(in EnemyGroupStateInput input, bool keepOneBack)
        {
            int ownShipCount = input.Snapshot.OwnShipCount;
            int maxCommitment = ownShipCount;
            if (keepOneBack && ownShipCount >= 3)
            {
                maxCommitment--;
            }

            return Math.Max(1, Math.Min(maxCommitment,
                (int)Math.Ceiling(ownShipCount * (decimal)input.Profile.CommittedFleetRatio)));
        }

        /// <summary>Hold and RebuildFleet: the ships stop at the group's gather point, if it has one (W55).</summary>
        protected static void HoldAtGatherPoint(EnemyTaskForceExecutor executor, EnemyStrategicContext context)
        {
            executor.Memory.HoldsAtGatherPoint = context.GuardPosition.HasValue;
            if (executor.Memory.HoldsAtGatherPoint)
            {
                context.OrderDestination = context.GuardPosition;
            }

            executor.Cohesion.StopRemaining(context, context.Ships, 0);
        }
    }
}
