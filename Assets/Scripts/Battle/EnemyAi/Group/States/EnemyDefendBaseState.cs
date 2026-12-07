using System;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>Known attackers threaten the station: a detachment sized to the raid intercepts them.</summary>
    internal sealed class EnemyDefendBaseState : EnemyGroupState
    {
        public static readonly EnemyStrategicRule UnderAttack = new EnemyStrategicRule(EnemyStrategicState.DefendBase, 0.9f,
            "Known attackers threaten the station; intercept the visible threat.",
            (s, p) => ResponseCurve.When(s.HasOwnBase) *
                      (s.HasStationPressure ? 1f :
                          ResponseCurve.AtLeast(s.BaseThreatRatio, p.DefenseThreatRatio)));

        public override EnemyStrategicState Id => EnemyStrategicState.DefendBase;
        public override bool DefendsBase => true;
        public override bool IsFighting => true;

        public override int CommittedShips(in EnemyGroupStateInput input)
        {
            EnemyStrategicSnapshot snapshot = input.Snapshot;
            int ownShipCount = snapshot.OwnShipCount;
            if (snapshot.IsStationCritical)
            {
                return ownShipCount;
            }
            // A raid is answered with a detachment sized to it; the rest keeps its fight.
            float share = Math.Min(1f, Math.Max(EnemyStrategicDecisionModel.MIN_DEFENSE_SHARE,
                snapshot.BaseThreatRatio * EnemyStrategicDecisionModel.DEFENSE_MARGIN));
            return Math.Max(1, Math.Min(ownShipCount, (int)Math.Ceiling(ownShipCount * (decimal)share)));
        }

        /// <summary>A station under pressure is defended at once, whatever the current state's minimum hold.</summary>
        public override EnemyStateBypass EntryBypass(in EnemyStrategicSnapshot snapshot) =>
            snapshot.HasStationPressure ? EnemyStateBypass.Defend : EnemyStateBypass.None;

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
