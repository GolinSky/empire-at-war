namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// The states one kind of group may be in. <see cref="MainForce"/> and <see cref="CaptureDetachment"/> decide which
    /// rules the decision scores; <see cref="Turtle"/> and <see cref="LastStand"/> are standing orders that replace any
    /// other decided state (<see cref="EnemyShipTaskGroup.Evaluate"/>).
    /// </summary>
    internal sealed class EnemyGroupStateList
    {
        /// <summary>Every state: the main force and every other group that is not a capture detachment.</summary>
        public static readonly EnemyGroupStateList MainForce = new EnemyGroupStateList(
            EnemyStrategicState.RebuildFleet, EnemyStrategicState.CaptureZone, EnemyStrategicState.HuntFleet,
            EnemyStrategicState.AssaultBase, EnemyStrategicState.DefendBase, EnemyStrategicState.Hold,
            EnemyStrategicState.RetreatValue, EnemyStrategicState.EngageLocal, EnemyStrategicState.RaidStructures,
            EnemyStrategicState.GuardSite, EnemyStrategicState.Consolidate);

        /// <summary>A capture detachment only captures, fights locally, guards, rebuilds or holds.</summary>
        public static readonly EnemyGroupStateList CaptureDetachment = new EnemyGroupStateList(
            EnemyStrategicState.CaptureZone, EnemyStrategicState.EngageLocal, EnemyStrategicState.GuardSite,
            EnemyStrategicState.RebuildFleet, EnemyStrategicState.Hold);

        /// <summary>A station was lost: the fleet defends, holds at home, rebuilds or retreats.</summary>
        public static readonly EnemyGroupStateList Turtle = new EnemyGroupStateList(
            EnemyStrategicState.DefendBase, EnemyStrategicState.Hold, EnemyStrategicState.RebuildFleet,
            EnemyStrategicState.RetreatValue);

        /// <summary>W48: under a last stand the fleet only defends the station, guards its gather point or fights locally.</summary>
        public static readonly EnemyGroupStateList LastStand = new EnemyGroupStateList(
            EnemyStrategicState.DefendBase, EnemyStrategicState.GuardSite, EnemyStrategicState.EngageLocal,
            EnemyStrategicState.RebuildFleet);

        // Bit per EnemyStrategicState int.
        private readonly int _mask;

        private EnemyGroupStateList(params EnemyStrategicState[] states)
        {
            foreach (EnemyStrategicState state in states)
            {
                _mask |= 1 << (int)state;
            }
        }

        public bool Allows(EnemyStrategicState state) => (_mask & (1 << (int)state)) != 0;
    }
}
