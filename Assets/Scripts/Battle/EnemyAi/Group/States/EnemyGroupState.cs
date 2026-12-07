using System;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// One thing a group can do (<see cref="EnemyStrategicState"/>). The state owns its gates, its late-phase weight and
    /// the ships it commits; its scored rules are static fields of the state class, walked in one global order by
    /// <see cref="EnemyGroupStateMachine"/>. States are stateless and shared by every group; they never switch
    /// themselves.
    /// </summary>
    internal abstract class EnemyGroupState
    {
        public abstract EnemyStrategicState Id { get; }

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
    }
}
