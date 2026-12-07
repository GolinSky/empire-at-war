using System;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Orders;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// The per-ship form of the group target commitment: which target each strike or overflow ship was last sent at
    /// (<see cref="EnemyTaskForceMemory.SentTargets"/>), whether it keeps that target, why it changes, and the P0
    /// <c>domain=strike</c> switch row. One per <see cref="EnemyStrikeOrders"/>; no state of its own.
    /// </summary>
    internal sealed class EnemyShipTargetCommitment
    {
        private readonly EnemyTaskForceMemory _memory;

        internal EnemyShipTargetCommitment(EnemyTaskForceMemory memory) => _memory = memory;

        /// <summary>
        /// dead | cloaked | outOfReach (the kept target was dropped), slot (same target, new formation), new (no target
        /// before, or the state does not keep targets).
        /// </summary>
        internal static EnemyRetargetReason GetRetargetReason(IEntity previous, IEntity target, bool keepTargets)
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
        internal void NoteSentTarget(IShipEntity ship, IEntity target, bool outOfReach)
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
        internal bool HoldsSentTarget(IShipEntity ship, IEntity previous) =>
            _memory.SentTargets.TryGetValue(ship, out (IEntity Target, float Since) sent) && sent.Target == previous &&
            !previous.Status.IsDestroyed && !previous.IsCloaked() &&
            BattleClock.CurrentElapsed - sent.Since < EnemyTargetCommitment.MIN_TARGET_SECONDS;

        /// <summary>
        /// The ship stays on its own target instead of <paramref name="target"/>: an attacking ship whose state keeps
        /// targets (<paramref name="keepTargets"/>) and whose target is in reach, or any ship sent at a live target less
        /// than <see cref="EnemyTargetCommitment.MIN_TARGET_SECONDS"/> ago (an attacker only while it still reaches it).
        /// </summary>
        internal bool KeepsOwnTarget(EnemyStrategicContext context, IShipEntity ship, IEntity target, bool keepTargets)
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
    }
}
