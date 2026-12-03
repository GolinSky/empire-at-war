namespace EmpireAtWar.Battle.Abilities
{
    public interface IAdvancingShipAbility : ICompletableShipAbility
    {
        void Advance(float deltaTime);
    }
}
