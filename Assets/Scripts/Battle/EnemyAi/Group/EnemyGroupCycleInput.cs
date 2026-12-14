using System.Collections.Generic;
using EmpireAtWar.Battle.Entities.Ships;

namespace EmpireAtWar.Battle.EnemyAi
{
    public readonly struct EnemyGroupCycleInput
    {
        public int GroupId { get; }
        public IReadOnlyList<IShipEntity> CommittedBody { get; }
        public IReadOnlyList<IShipEntity> StrikeCycleShips { get; }
        public bool AssaultUnderWay { get; }
        /// <summary>Seconds the assault under way has run at the last decision; 0 without one.</summary>
        public float AssaultHeldSeconds { get; }

        public EnemyGroupCycleInput(int groupId, IReadOnlyList<IShipEntity> committedBody,
            IReadOnlyList<IShipEntity> strikeCycleShips, bool assaultUnderWay, float assaultHeldSeconds)
        {
            GroupId = groupId;
            CommittedBody = committedBody;
            StrikeCycleShips = strikeCycleShips;
            AssaultUnderWay = assaultUnderWay;
            AssaultHeldSeconds = assaultHeldSeconds;
        }
    }
}
