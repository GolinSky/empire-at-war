using EmpireAtWar.Battle.Flow;

namespace EmpireAtWar.Ui.Menu.Simulation
{
    public sealed class SimulationMenuLauncher : ISimulationLauncher
    {
        private readonly IGameFlow _game;
        public SimulationMenuLauncher(IGameFlow game) => _game = game;
        public SimulationSetup Current => null;
        public void Launch(SimulationSetup setup) => _game.StartBattle(SimulationPreset.Create(setup).Build());
        public void Pause() { }
        public void Resume() { }
    }
}
