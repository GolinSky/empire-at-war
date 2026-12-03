namespace EmpireAtWar.Battle.Flow
{
    public interface ISimulationLauncher
    {
        SimulationSetup Current { get; }
        void Launch(SimulationSetup setup);
    }
}
