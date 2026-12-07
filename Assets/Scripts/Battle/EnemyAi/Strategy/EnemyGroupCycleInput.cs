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

        public EnemyGroupCycleInput(int groupId, IReadOnlyList<IShipEntity> committedBody,
            IReadOnlyList<IShipEntity> strikeCycleShips, bool assaultUnderWay)
        {
            GroupId = groupId;
            CommittedBody = committedBody;
            StrikeCycleShips = strikeCycleShips;
            AssaultUnderWay = assaultUnderWay;
        }
    }
}
