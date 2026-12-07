namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>The group fights the hostiles near it.</summary>
    internal sealed class EnemyEngageLocalState : EnemyGroupState
    {
        private const float URGENT_LOCAL_DISADVANTAGE_SCALE = 0.8f;

        // Outmatched overall but not where the fleet is: fight what is in front of it instead of freezing.
        public static readonly EnemyStrategicRule LocalThreat = new EnemyStrategicRule(EnemyStrategicState.EngageLocal, 0.55f,
            "Hostiles near the fleet do not outmatch it, so the fleet engages them.",
            (s, p) => ResponseCurve.When(s.HasLocalThreat) *
                      ResponseCurve.AtLeast(s.LocalAdvantage, p.RetreatAdvantage));

        public override EnemyStrategicState Id => EnemyStrategicState.EngageLocal;
        public override bool IsFighting => true;

        public override int CommittedShips(in EnemyGroupStateInput input) => FleetShare(input, keepOneBack: false);

        /// <summary>
        /// Stand and fight: hostiles near the group outmatch it and it cannot pull back. Far below the retreat line the
        /// current state's minimum hold is skipped.
        /// </summary>
        public override bool MustEnter(in EnemyGroupStateInput input, out EnemyStateBypass bypass, out string reason)
        {
            bypass = EnemyStateBypass.None;
            if (!IsOutmatchedLocally(input))
            {
                reason = null;
                return false;
            }
            reason = "Hostiles near the fleet outmatch it; focus fire and fight in place.";
            if (input.Snapshot.LocalAdvantage <= input.Profile.RetreatAdvantage * URGENT_LOCAL_DISADVANTAGE_SCALE)
            {
                bypass = EnemyStateBypass.StandAndFight;
            }
            return true;
        }

        /// <summary>A local fight holds against a guard or another local fight, otherwise while hostiles are near.</summary>
        public override bool IsStillValid(EnemyStrategicState next, in EnemyStrategicSnapshot snapshot,
            float lastStateScore) =>
            next is EnemyStrategicState.EngageLocal or EnemyStrategicState.GuardSite || snapshot.HasLocalThreat;

        public override void Execute(EnemyTaskForceExecutor executor, EnemyStrategicDecision decision,
            EnemyStrategicContext context, float? now) =>
            executor.Strike.ExecuteLocalEngagement(decision, context);
    }
}
