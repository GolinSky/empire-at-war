using EmpireAtWar.Battle.Flow;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>The group takes, or holds against attackers, a relay or capture site.</summary>
    internal sealed class EnemyCaptureZoneState : EnemyGroupState
    {
        public static readonly EnemyStrategicRule MustSpend = new EnemyStrategicRule(EnemyStrategicState.CaptureZone, 0.87f,
            "Must spend: the reserve is full, so the whole fleet takes a zone.",
            (s, p) => ResponseCurve.When(s.MustSpend && !s.JoinsAllyAssault && s.HasCaptureTarget));

        public static readonly EnemyStrategicRule ContestedSite = new EnemyStrategicRule(EnemyStrategicState.CaptureZone, 0.7f,
            "Enemy ships are contesting an owned capture site.",
            (s, p) => ResponseCurve.When(s.HasThreatenedSite));

        public static readonly EnemyStrategicRule Expand = new EnemyStrategicRule(EnemyStrategicState.CaptureZone, 0.6f,
            "Expanding map control to the next closest relay or site.",
            (s, p) => ResponseCurve.When(s.HasCaptureTarget));

        public override EnemyStrategicState Id => EnemyStrategicState.CaptureZone;
        public override bool NeedsQuickShips => true;

        public override bool Allows(in EnemyGroupStateInput input)
        {
            EnemyStrategicSnapshot snapshot = input.Snapshot;
            if (snapshot.MustSpend)
            {
                return true;
            }
            // Too weak to expand late in the battle.
            if (snapshot.IsLateGame && snapshot.FleetAdvantage < input.Profile.RetreatAdvantage)
            {
                return false;
            }
            // A new capture under a local fight needs a clear local margin.
            return input.WasCapturing || !snapshot.HasLocalThreat ||
                !(snapshot.LocalAdvantage <
                  input.Profile.RetreatAdvantage * EnemyStrategicDecisionModel.CAPTURE_LOCAL_MARGIN);
        }

        public override int CommittedShips(in EnemyGroupStateInput input) =>
            // G3: the whole fleet goes.
            input.Snapshot.MustSpend ? input.Snapshot.OwnShipCount : FleetShare(input, keepOneBack: false);

        public override Vector3? OrderPoint(EnemyStrategicContext context) => context.CaptureTarget;

        public override void Execute(EnemyTaskForceExecutor executor, EnemyStrategicDecision decision,
            EnemyStrategicContext context, float? now) =>
            executor.CaptureOrders.ExecuteCapture(decision, context, now ?? BattleClock.CurrentElapsed);

        /// <summary>Forgets each ship's approach progress, who entered the circle and the capture target.</summary>
        public override void Exit(EnemyTaskForceMemory memory)
        {
            memory.CaptureApproaches.Clear();
            memory.CaptureEntered.Clear();
            memory.HasCaptureTarget = false;
        }

        protected override float LatePhaseScale(in EnemyStrategicSnapshot snapshot) =>
            snapshot.HasThreatenedSite ? 1f : EnemyStrategicDecisionModel.LATE_CAPTURE_SCALE;
    }
}
