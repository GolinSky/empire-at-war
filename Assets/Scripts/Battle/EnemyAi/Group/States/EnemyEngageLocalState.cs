namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>The group fights the hostiles near it.</summary>
    internal sealed class EnemyEngageLocalState : EnemyGroupState
    {
        // Outmatched overall but not where the fleet is: fight what is in front of it instead of freezing.
        public static readonly EnemyStrategicRule LocalThreat = new EnemyStrategicRule(EnemyStrategicState.EngageLocal, 0.55f,
            "Hostiles near the fleet do not outmatch it, so the fleet engages them.",
            (s, p) => ResponseCurve.When(s.HasLocalThreat) *
                      ResponseCurve.AtLeast(s.LocalAdvantage, p.RetreatAdvantage));

        public override EnemyStrategicState Id => EnemyStrategicState.EngageLocal;

        public override int CommittedShips(in EnemyGroupStateInput input) => FleetShare(input, keepOneBack: false);
    }
}
