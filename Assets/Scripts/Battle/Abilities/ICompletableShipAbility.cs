namespace EmpireAtWar.Battle.Abilities
{
    public interface ICompletableShipAbility : IStoppableShipAbility
    {
        bool IsComplete { get; }
    }
}
