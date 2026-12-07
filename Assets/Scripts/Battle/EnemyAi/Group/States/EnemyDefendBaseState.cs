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
    }
}
