using System;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>Known attackers threaten the station: a detachment sized to the raid intercepts them.</summary>
    internal sealed class EnemyDefendBaseState : EnemyGroupState
    {
        /// <summary>J1: plain-words reason for a main force released from the station defense.</summary>
        public const string STRIKE_BACK_REASON = "The station holds: the rest of the fleet strikes back.";

        /// <summary>
        /// J1 (battle 20261211_095512): a main force that strikes back (<see cref="EnemyStrategicSnapshot.StrikesBack"/>)
        /// leaves the station to its home guard; every other group defends under pressure as before.
        /// </summary>
        public static readonly EnemyStrategicRule UnderAttack = new EnemyStrategicRule(EnemyStrategicState.DefendBase, 0.9f,
            "Known attackers threaten the station; intercept the visible threat.",
            (s, p) => ResponseCurve.When(s.HasOwnBase && !s.StrikesBack) *
                      (s.HasStationPressure ? 1f :
                          ResponseCurve.AtLeast(s.BaseThreatRatio, p.DefenseThreatRatio)));

        public override EnemyStrategicState Id => EnemyStrategicState.DefendBase;
        public override bool DefendsBase => true;
        public override bool IsFighting => true;

        public override int CommittedShips(in EnemyGroupStateInput input)
        {
            EnemyStrategicSnapshot snapshot = input.Snapshot;
            int ownShipCount = snapshot.OwnShipCount;
            // J1: the planner sized the home guard to the detachment (DetachmentShips); all of it defends.
            if (snapshot.IsStationCritical || snapshot.IsHomeGuard)
            {
                return ownShipCount;
            }
            // A raid is answered with a detachment sized to it; the rest keeps its fight.
            float share = Math.Min(1f, Math.Max(EnemyStrategicDecisionModel.MIN_DEFENSE_SHARE,
                snapshot.BaseThreatRatio * EnemyStrategicDecisionModel.DEFENSE_MARGIN));
            return Math.Max(1, Math.Min(ownShipCount, (int)Math.Ceiling(ownShipCount * (decimal)share)));
        }

        /// <summary>
        /// J1: ships of <paramref name="homeShips"/> (the main force and its home guard) the home guard keeps while the
        /// defense holds: share = clamp(<see cref="EnemyStationPressureTracker.DEFENSE_HOLDS_ADVANTAGE"/> /
        /// <paramref name="defenseAdvantage"/>, <see cref="EnemyStrategicDecisionModel.MIN_DEFENSE_SHARE"/>, 1), so the
        /// detachment keeps the station at the advantage that holds (advantage 6 → a third, 3 → two thirds, 2 → all).
        /// </summary>
        internal static int DetachmentShips(int homeShips, float defenseAdvantage)
        {
            // Counted, not shared: 9 × 2 / 3 is 6 exactly, a float share of 2/3 rounds up to 7.
            int byAdvantage = (int)Math.Ceiling(homeShips * EnemyStationPressureTracker.DEFENSE_HOLDS_ADVANTAGE /
                defenseAdvantage);
            int minimum = (int)Math.Ceiling(homeShips * (decimal)EnemyStrategicDecisionModel.MIN_DEFENSE_SHARE);
            return Math.Max(1, Math.Min(homeShips, Math.Max(minimum, byAdvantage)));
        }

        /// <summary>A station under pressure is defended at once, whatever the current state's minimum hold.</summary>
        public override EnemyStateBypass EntryBypass(in EnemyStrategicSnapshot snapshot) =>
            snapshot.HasStationPressure && !snapshot.StrikesBack ? EnemyStateBypass.Defend : EnemyStateBypass.None;

        /// <summary>A defense is kept <see cref="EnemyStrategicDecisionModel.DEFENSE_COMMIT_SECONDS"/> while a threat remains.</summary>
        public override float MinSeconds(in EnemyStrategicSnapshot snapshot) =>
            snapshot.BaseThreatRatio > 0f
                ? EnemyStrategicDecisionModel.DEFENSE_COMMIT_SECONDS : EnemyStrategicDecisionModel.MIN_STATE_SECONDS;

        public override void Execute(EnemyTaskForceExecutor executor, EnemyStrategicDecision decision,
            EnemyStrategicContext context, float? now) =>
            executor.Defense.ExecuteDefense(decision, context);

        /// <summary>Forgets the defended station, each defender's point and target, and the firing and advance clocks.</summary>
        public override void Exit(EnemyTaskForceMemory memory)
        {
            memory.DefenseStation = null;
            memory.DefensePoints.Clear();
            memory.DefenseTargets.Clear();
            memory.NoFiringSince = -1f;
            memory.DefenseAdvance = 0f;
        }
    }
}
