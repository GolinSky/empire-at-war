using System;
using UnityEngine;

namespace EmpireAtWar.Battle.Flow
{
    public sealed class SimulationBattleLauncher : ISimulationLauncher
    {
        private readonly SimulationModel _model;
        private readonly SimulationDirector _director;
        private readonly BattleOrchestrator _flow;
        private readonly SkirmishStateModel _state;
        private bool _resume;
        public SimulationBattleLauncher(SimulationModel model, SimulationDirector director,
            BattleOrchestrator flow, SkirmishStateModel state)
        { _model = model; _director = director; _flow = flow; _state = state; }
        public SimulationSetup Current => _model.Setup;
        public void Pause()
        {
            _resume = _state.State == BattleState.Running;
            if (_resume) _flow.TogglePause();
        }
        public void Resume() { if (_resume) _flow.TogglePause(); _resume = false; }
        public void Launch(SimulationSetup setup) { _resume = false; _ = LaunchAsync(setup); }
        private async Awaitable LaunchAsync(SimulationSetup setup)
        {
            try { await _director.RestartAsync(setup); }
            catch (OperationCanceledException)
            {
                // The battle scene is closing during the restart; no step may run after teardown.
            }
            catch (Exception exception) { Debug.LogException(exception); }
        }
    }
}
