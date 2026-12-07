namespace EmpireAtWar.Battle.EnemyAi
{
    public readonly struct EnemyGroupRole
    {
        public bool IsTurtle { get; }
        public bool IsLastStand { get; }

        public EnemyGroupRole(bool isTurtle, bool isLastStand)
        {
            IsTurtle = isTurtle;
            IsLastStand = isLastStand;
        }
    }
}
