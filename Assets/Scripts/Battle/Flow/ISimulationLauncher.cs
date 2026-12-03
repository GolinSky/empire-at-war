namespace EmpireAtWar.Battle.Flow
{
    public interface ISimulationLauncher
    {
        SimulationSetup Current { get; }
        void Launch(SimulationSetup setup);

        /// <summary>Pauses a running simulation while its setup screen is open (no-op from the menu).</summary>
        void Pause();

        void Resume();
    }
}
