namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>No combat ships: the group waits at its gather point for new ones.</summary>
    internal sealed class EnemyRebuildFleetState : EnemyGroupState
    {
        public static readonly EnemyStrategicRule NoShips = new EnemyStrategicRule(EnemyStrategicState.RebuildFleet, 1f,
            "No combat ships are available.",
            (s, p) => ResponseCurve.When(s.OwnShipCount == 0));

        public override EnemyStrategicState Id => EnemyStrategicState.RebuildFleet;

        public override int CommittedShips(in EnemyGroupStateInput input) => 0;
    }
}
