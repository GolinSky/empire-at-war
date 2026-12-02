using EmpireAtWar.Commands.Game;
using EmpireAtWar.Entities.Game;

namespace EmpireAtWar.Entities.MainMenu.Simulation
{
    public sealed class SimulationMenuLauncher : ISimulationLauncher
    {
        private readonly IGameFlow _game;
        public SimulationMenuLauncher(IGameFlow game) => _game = game;
        public SimulationSetup Current => null;
        public void Launch(SimulationSetup setup) => _game.StartBattle(SimulationPreset.Create(setup).Build());
    }
}
