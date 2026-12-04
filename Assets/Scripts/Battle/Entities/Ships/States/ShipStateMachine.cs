#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Unity.Profiling;
using EmpireAtWar.Core;
#endif

namespace EmpireAtWar.Battle.Entities.Ships
{
    public sealed class ShipStateMachine
    {
        public IShipState CurrentState { get; private set; }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private ProfilerMarker _stateMarker;
#endif

        public void SetState(IShipState state)
        {
            CurrentState?.Exit();
            CurrentState = state;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _stateMarker = BattleProfilerMarkers.ForShipState(state.GetType());
#endif
            CurrentState.Enter();
        }

        public void Tick(float deltaTime)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            using (_stateMarker.Auto())
#endif
            {
                CurrentState.Tick(deltaTime);
            }
        }
    }
}
