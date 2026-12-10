using System;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>The group attacks the hostile base: the capital strike group, or the whole fleet in the end game.</summary>
    internal sealed class EnemyAssaultBaseState : EnemyGroupState
    {
        // G3 (D2): a rich AI at the cap always attacks, one place then the next; the enemy fleet first, then a zone to
        // take, then hostile income, then the base. Losses are accepted: the reserve and money turn into ships.
        // Exception, the end game: must-spend there means nothing is left to buy, so the base goes first even with the
        // assault gate closed (MustSpendEndGame). Battles 20261210_175810 and 20261210_181431: no station damaged in
        // 46 min while the winners held 16-29 capitals and banked 150k-280k.
        // L1: a joined allied assault already is the offensive task; must-spend never pulls the fleet off it.
        // End game with the assault gate open: the base goes first. The losing side keeps landing a few ships at
        // home, so a hunt or must-spend hunt always had a target and the base was never attacked (faction sweep
        // 2026-12-05: loser station at full hull in 6 of 8 1v1 battles while the leader hunted with 100k+ banked).
        public static readonly EnemyStrategicRule EndGame = new EnemyStrategicRule(EnemyStrategicState.AssaultBase, 0.885f,
            "End game: the assault is ready and the fleet outmatches the enemy, so it destroys the base.",
            (s, p) => ResponseCurve.When(s.IsEndGame && s.CanAssaultBase && s.HasEnemyBaseTarget &&
                !s.JoinsAllyAssault) * ResponseCurve.AtLeast(s.FleetAdvantage, p.RequiredAttackRatio));

        // H1 (battles 20261210_165856, _171153): the must-spend hunt fought the loser's fleet inside its base in 80-90 %
        // of the rows and never targeted the station (full hull after 46 min). Inside the base target's gun reach the
        // fleet and the base are one fight, so the assault takes the hunt's place (same score; the must-spend hunts are
        // off while the fleet shelters).
        public static readonly EnemyStrategicRule MustSpendFleetAtBase = new EnemyStrategicRule(EnemyStrategicState.AssaultBase, 0.88f,
            "Must spend: the enemy fleet shelters at its base, so the whole fleet assaults the base.",
            (s, p) => ResponseCurve.When(s.MustSpend && !s.JoinsAllyAssault && s.HasEnemyBaseTarget &&
                s.EnemyFleetAtBase && s.FleetAdvantage >= EnemyStrategicDecisionModel.MUST_SPEND_HUNT_ADVANTAGE));

        // H1 end game: top-level station, cap full or surplus banked, and money for a whole fleet replacement. The
        // assault gate stayed shut (assaultRaw 0.19-0.58) and EndGame never fired; must-spend accepts the losses. Same
        // score as the must-spend hunt, earlier in the rule order, so the assault wins.
        public static readonly EnemyStrategicRule MustSpendEndGame = new EnemyStrategicRule(EnemyStrategicState.AssaultBase, 0.88f,
            "Must spend in the end game: nothing is left to buy, so the whole fleet assaults the enemy base.",
            (s, p) => ResponseCurve.When(s.MustSpend && s.IsEndGame && !s.JoinsAllyAssault && s.HasEnemyBaseTarget &&
                s.FleetAdvantage >= EnemyStrategicDecisionModel.MUST_SPEND_HUNT_ADVANTAGE));

        public static readonly EnemyStrategicRule MustSpend = new EnemyStrategicRule(EnemyStrategicState.AssaultBase, 0.85f,
            "Must spend: the reserve is full, so the whole fleet assaults the enemy base.",
            (s, p) => ResponseCurve.When(s.MustSpend && !s.JoinsAllyAssault && s.HasEnemyBaseTarget &&
                s.FleetAdvantage >= EnemyStrategicDecisionModel.MUST_SPEND_HUNT_ADVANTAGE));

        // Stations die in every mode: a station keeps building ships, so no victory condition switches assault off.
        // End game and an allied assault skip the center (user rule 2026-11-25).
        public static readonly EnemyStrategicRule StrikeGroupReady = new EnemyStrategicRule(EnemyStrategicState.AssaultBase, 0.76f,
            "Capital strike group has zone control, fleet strength and reinforcement waves.",
            (s, p) => ResponseCurve.When((s.HasSecuredCenter || s.IsEndGame || s.JoinsAllyAssault) &&
                s.HasEnemyBaseTarget) *
                ResponseCurve.AtLeast(s.FleetAdvantage, p.RequiredAttackRatio));

        // A clearly stronger fleet ends the game instead of trading ships over capture sites.
        public static readonly EnemyStrategicRule PressAdvantage = new EnemyStrategicRule(EnemyStrategicState.AssaultBase, 0.75f,
            "The fleet clearly outmatches the enemy, so it presses the advantage against the base.",
            (s, p) => ResponseCurve.When(s.HasEnemyBaseTarget) *
                      ResponseCurve.When(!s.IsCenterGuardGoal ||
                          s.FleetAdvantage >= p.RequiredAttackRatio * EnemyStrategicDecisionModel.PRESS_ADVANTAGE_SCALE) *
                      ResponseCurve.AtLeast(s.FleetAdvantage,
                          p.RequiredAttackRatio * EnemyStrategicDecisionModel.PRESS_ADVANTAGE_SCALE));

        public static readonly EnemyStrategicRule OutmatchesDefenders = new EnemyStrategicRule(EnemyStrategicState.AssaultBase, 0.5f,
            "The fleet outmatches the defenders of the hostile base.",
            (s, p) => ResponseCurve.When(!s.IsCenterGuardGoal && s.HasEnemyBaseTarget) *
                      ResponseCurve.AtLeast(s.FleetAdvantage, p.RequiredAttackRatio));

        // Both objectives need the base destroyed: destroy-all also waits for every station and building.
        public static readonly EnemyStrategicRule LastTarget = new EnemyStrategicRule(EnemyStrategicState.AssaultBase, 0.2f,
            "No other target remains before the base objective.",
            (s, p) => ResponseCurve.When(!s.IsCenterGuardGoal && s.HasEnemyBaseTarget && s.EnemyShipCount == 0));

        public override EnemyStrategicState Id => EnemyStrategicState.AssaultBase;
        public override bool AssaultsBase => true;
        public override bool PrefersAssaultCapitals => true;
        public override bool IsFighting => true;

        public override bool Allows(in EnemyGroupStateInput input)
        {
            EnemyStrategicSnapshot snapshot = input.Snapshot;
            // Waiting for a retry after a failed assault; below the strength gate (must-spend accepts losses); the
            // offense is held back because no force can assemble.
            return !input.AssaultRetryWait &&
                (snapshot.MustSpend || snapshot.CanAssaultBase) &&
                (input.AllowOffense || snapshot.MustSpend);
        }

        public override int CommittedShips(in EnemyGroupStateInput input)
        {
            EnemyStrategicSnapshot snapshot = input.Snapshot;
            int ownShipCount = snapshot.OwnShipCount;
            // G3: the whole fleet goes. S4: the end game sends the whole fleet against the base.
            if (snapshot.MustSpend || snapshot.IsEndGame)
            {
                return ownShipCount;
            }

            if (snapshot.HasSecuredCenter)
            {
                return Math.Min(ownShipCount, Math.Max(EnemyFactionModel.MINIMUM_ASSAULT_CAPITALS, ownShipCount - 1));
            }
            return FleetShare(input, keepOneBack: true);
        }

        public override EnemyStrategicState Winner(in EnemyGroupStateInput input, ref string reason)
        {
            if (input.Snapshot.JoinsAllyAssault)
            {
                reason = "Joining an allied assault.";
            }
            return Id;
        }

        public override void Execute(EnemyTaskForceExecutor executor, EnemyStrategicDecision decision,
            EnemyStrategicContext context, float? now)
        {
            // G5: a team assault gathers each side at its staging point; the final leg starts together.
            if (context.AssaultStaging.HasValue)
            {
                executor.Cohesion.HoldAtPoint(context, context.Ships, 0, context.AssaultStaging.Value, "path=assaultStage");
                context.OrderDestination = context.AssaultStaging;
                executor.Memory.ActionReason = "Team assault: staging until the other side is in place.";
                return;
            }
            // S1a / S1b: clear the station's surroundings and fight on the way; S4 / S6: the end game and an
            // allied assault send every ship, not only the capitals.
            executor.Strike.IssueAttackOrHunt(context, decision.CommittedShipCount,
                context.AssaultTarget ?? context.EnemyBaseTarget,
                allowHunt: false,
                eligibleShips: EnemyTaskForceExecutor.IsWholeFleetAssault(context) ? null : context.AssaultCapitals,
                keepTargets: true, pushTarget: context.EnemyBaseTarget,
                attackNow: EnemyTaskForceExecutor.AttacksNow(Id, context));
        }

        protected override float LatePhaseScale(in EnemyStrategicSnapshot snapshot) =>
            EnemyStrategicDecisionModel.LATE_OFFENSE_SCALE;
    }
}
