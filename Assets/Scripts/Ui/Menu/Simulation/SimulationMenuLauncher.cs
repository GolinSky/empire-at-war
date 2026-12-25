using EmpireAtWar.Battle.Flow;

namespace EmpireAtWar.Ui.Menu.Simulation
{
    public sealed class SimulationMenuLauncher : ISimulationLauncher
    {
        private readonly IGameFlow _game;
        private readonly GameDefaultsData _defaults;
        public SimulationMenuLauncher(IGameFlow game, GameDefaultsData defaults) { _game = game; _defaults = defaults; }
        public SimulationSetup Current => null;
        public void Launch(SimulationSetup setup) =>
            _game.StartBattle(SimulationPreset.Create(setup, _defaults.SimulationPlanet).Build());
        public void Pause() { }
        public void Resume() { }
    }
}
