using EmpireAtWar.Battle.Entities.Ships;

namespace EmpireAtWar.Battle.EnemyAi
{
    public readonly struct EnemyGroupRole
    {
        public bool IsTurtle { get; }
        public bool IsLastStand { get; }
        /// <summary>
        /// P4: the main force's landed flagship it gathers on and waits for (<see cref="EnemyFlagshipWait"/>); null for
        /// other groups, without a flagship and during a fleet emergency.
        /// </summary>
        public IShipEntity Flagship { get; }

        public EnemyGroupRole(bool isTurtle, bool isLastStand, IShipEntity flagship = null)
        {
            IsTurtle = isTurtle;
            IsLastStand = isLastStand;
            Flagship = flagship;
        }
    }
}
