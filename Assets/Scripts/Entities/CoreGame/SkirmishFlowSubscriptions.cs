using EmpireAtWar.Entities.Game;
using EmpireAtWar.Entities.Menu;
using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Controllers.Game
{
    public sealed class SkirmishFlowSubscriptions : IInitializable, ILateDisposable
    {
        private readonly BattleOrchestrator _orchestrator;
        private readonly INotifier<BattleResult> _battleVictoryNotifier;
        private readonly IUserStateNotifier _userStateNotifier;

        public SkirmishFlowSubscriptions(
            BattleOrchestrator orchestrator,
            INotifier<BattleResult> battleVictoryNotifier,
            IUserStateNotifier userStateNotifier)
        {
            _orchestrator = orchestrator;
            _battleVictoryNotifier = battleVictoryNotifier;
            _userStateNotifier = userStateNotifier;
        }

        public void Initialize()
        {
            _userStateNotifier.AddObserver(_orchestrator);
            _battleVictoryNotifier.AddObserver(_orchestrator);
        }

        public void LateDispose()
        {
            _userStateNotifier.RemoveObserver(_orchestrator);
            _battleVictoryNotifier.RemoveObserver(_orchestrator);
        }
    }
}
