using EmpireAtWar.Battle.Flow;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>The group attacks the enemy fleet, or attack-moves to where it was last seen.</summary>
    internal sealed class EnemyHuntFleetState : EnemyGroupState
    {
        // H1: an enemy fleet sheltering at its base is no must-spend hunt; EnemyAssaultBaseState.MustSpendFleetAtBase
        // takes the hunt's place and assaults the base (battles 20261210_165856 and _171153).
        public static readonly EnemyStrategicRule MustSpend = new EnemyStrategicRule(EnemyStrategicState.HuntFleet, 0.88f,
            "Must spend: the reserve is full, so the whole fleet attacks the enemy fleet.",
            (s, p) => ResponseCurve.When(s.MustSpend && !s.JoinsAllyAssault && s.EnemyShipCount > 0 &&
                !s.EnemyFleetAtBase && s.FleetAdvantage >= EnemyStrategicDecisionModel.MUST_SPEND_HUNT_ADVANTAGE));

        public static readonly EnemyStrategicRule MustSpendLastResort = new EnemyStrategicRule(EnemyStrategicState.HuntFleet, 0.845f,
            "Must spend: nothing else is left to attack, so the whole fleet attacks the enemy fleet.",
            (s, p) => ResponseCurve.When(s.MustSpend && !s.JoinsAllyAssault && s.EnemyShipCount > 0 &&
                !s.EnemyFleetAtBase));

        public static readonly EnemyStrategicRule PressAdvantage = new EnemyStrategicRule(EnemyStrategicState.HuntFleet, 0.75f,
            "The fleet clearly outmatches the enemy fleet, so it presses the advantage and hunts it.",
            (s, p) => ResponseCurve.When(s.VictoryCondition != BattleVictoryCondition.DestroyOpponentBase &&
                                         s.EnemyShipCount > 0) *
                      ResponseCurve.When(!s.IsCenterGuardGoal ||
                          s.FleetAdvantage >= p.RequiredAttackRatio * EnemyStrategicDecisionModel.PRESS_ADVANTAGE_SCALE) *
                      ResponseCurve.AtLeast(s.FleetAdvantage,
                          p.RequiredAttackRatio * EnemyStrategicDecisionModel.PRESS_ADVANTAGE_SCALE));

        public static readonly EnemyStrategicRule FleetObjective = new EnemyStrategicRule(EnemyStrategicState.HuntFleet, 0.5f,
            "The objective is the enemy fleet and our team clearly outmatches it.",
            (s, p) => ResponseCurve.When(!s.IsCenterGuardGoal && s.VictoryCondition != BattleVictoryCondition.DestroyOpponentBase &&
                                         s.EnemyShipCount > 0) *
                      ResponseCurve.AtLeast(s.FleetAdvantage, p.RequiredAttackRatio));

        public static readonly EnemyStrategicRule NothingToCapture = new EnemyStrategicRule(EnemyStrategicState.HuntFleet, 0.3f,
            "Nothing is left to capture, so the fleet hunts the enemy.",
            (s, p) => ResponseCurve.When(!s.IsCenterGuardGoal && s.EnemyShipCount > 0) *
                      ResponseCurve.AtLeast(s.FleetAdvantage, p.HuntAdvantage));

        public override EnemyStrategicState Id => EnemyStrategicState.HuntFleet;
        public override bool IsFighting => true;

        public override bool Allows(in EnemyGroupStateInput input)
        {
            EnemyStrategicSnapshot snapshot = input.Snapshot;
            // Below the strength gate (must-spend accepts losses); the offense is held back because no force can assemble.
            return (snapshot.MustSpend || snapshot.CanHuntFleet) &&
                (input.AllowOffense || snapshot.MustSpend);
        }

        public override int CommittedShips(in EnemyGroupStateInput input) =>
            // G3: the whole fleet goes.
            input.Snapshot.MustSpend ? input.Snapshot.OwnShipCount : FleetShare(input, keepOneBack: true);

        public override void Execute(EnemyTaskForceExecutor executor, EnemyStrategicDecision decision,
            EnemyStrategicContext context, float? now)
        {
            if (context.EnemyFleetTarget == null && context.HuntPoint.HasValue)
            {
                // P3: the enemy fleet is out of sight; the group attack-moves to its last known center.
                executor.Cohesion.HoldAtPoint(context, context.Ships, 0, context.HuntPoint.Value, "path=huntMemory");
                context.OrderDestination = context.HuntPoint;
                executor.Memory.ActionReason = "Hunting the enemy fleet at its last known position.";
                return;
            }
            executor.Strike.IssueAttackOrHunt(context, decision.CommittedShipCount, context.EnemyFleetTarget,
                attackNow: EnemyTaskForceExecutor.AttacksNow(Id, context));
        }

        protected override float LatePhaseScale(in EnemyStrategicSnapshot snapshot) =>
            EnemyStrategicDecisionModel.LATE_OFFENSE_SCALE;
    }
}
