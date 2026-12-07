namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>The group pulls back to its gathering point. It has no scored rule: it is only ever forced.</summary>
    internal sealed class EnemyRetreatState : EnemyGroupState
    {
        public override EnemyStrategicState Id => EnemyStrategicState.RetreatValue;

        public override int CommittedShips(in EnemyGroupStateInput input) => FleetShare(input, keepOneBack: false);
    }
}
