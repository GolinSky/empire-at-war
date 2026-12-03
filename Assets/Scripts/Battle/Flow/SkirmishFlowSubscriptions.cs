using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Battle.Flow
{
    public sealed class SkirmishFlowSubscriptions : IInitializable, ILateDisposable
    {
        private readonly BattleOrchestrator _orchestrator;
        private readonly INotifier<BattleResult> _battleVictoryNotifier;

        public SkirmishFlowSubscriptions(
            BattleOrchestrator orchestrator,
            INotifier<BattleResult> battleVictoryNotifier)
        {
            _orchestrator = orchestrator;
            _battleVictoryNotifier = battleVictoryNotifier;
        }

        public void Initialize()
        {
            _battleVictoryNotifier.AddObserver(_orchestrator);
        }

        public void LateDispose()
        {
            _battleVictoryNotifier.RemoveObserver(_orchestrator);
        }
    }
}
