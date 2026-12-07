namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>The group pulls back to its gathering point. It has no scored rule: it is only ever forced.</summary>
    internal sealed class EnemyRetreatState : EnemyGroupState
    {
        public override EnemyStrategicState Id => EnemyStrategicState.RetreatValue;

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

        private static bool CanPullBack(EnemyStrategicSnapshot snapshot) =>
            snapshot.CanDisengage && snapshot.StrikePhase == EnemyStrikePhase.Idle && !snapshot.MustSpend;

        private static bool IsLosingLocalFight(EnemyStrategicSnapshot snapshot, bool captureDetachment) =>
            EnemyStrategicDecisionModel.IsLosingFight(snapshot) ||
            captureDetachment && EnemyStrategicDecisionModel.IsCaptureFightLost(snapshot);
    }
}
