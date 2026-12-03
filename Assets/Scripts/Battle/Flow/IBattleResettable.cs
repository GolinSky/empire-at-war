namespace EmpireAtWar.Battle.Flow
{
    /// <summary>Battle-wide state a Battle Simulation restart clears (registration order = clear order).</summary>
    public interface IBattleResettable
    {
        void ResetForSimulation();
    }
}
