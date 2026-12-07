namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>The whole group guards the center or a nearby allied mining site.</summary>
    internal sealed class EnemyGuardSiteState : EnemyGroupState
    {
        public static readonly EnemyStrategicRule GuardSite = new EnemyStrategicRule(EnemyStrategicState.GuardSite, 0.08f,
            "Guard the center or nearby allied mining site.",
            (s, p) => ResponseCurve.When(s.HasGuardSite));

        public override EnemyStrategicState Id => EnemyStrategicState.GuardSite;

        /// <summary>A must-spend fleet never idles.</summary>
        public override bool Allows(in EnemyGroupStateInput input) => !input.Snapshot.MustSpend;

        public override int CommittedShips(in EnemyGroupStateInput input) => input.Snapshot.OwnShipCount;
    }
}
