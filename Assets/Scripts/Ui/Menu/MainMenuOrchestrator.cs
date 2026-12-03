using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Platform.Networking;
using EmpireAtWar.Ui.Menu.Main;
using EmpireAtWar.Ui.Menu.Online;
using EmpireAtWar.Ui.Menu.Play;
using EmpireAtWar.Ui.Menu.SinglePlayer;

namespace EmpireAtWar.Ui.Menu
{
    /// <summary>Decides which menu screens are open when the main menu scene starts.</summary>
    public class MainMenuOrchestrator : IInitializable
    {
        private readonly MainMenuUiController _mainRoute;
        private readonly IPlayRoute _playRoute;
        private readonly ISinglePlayerRoute _singlePlayerRoute;
        private readonly ILoadGameRoute _loadGameRoute;
        private readonly BattleSession _game;
        private readonly IOnlineRoute _onlineRoute;
        private readonly OnlineMatchService _online;

        public MainMenuOrchestrator(MainMenuUiController mainRoute, IPlayRoute playRoute = null,
            ISinglePlayerRoute singlePlayerRoute = null, ILoadGameRoute loadGameRoute = null, BattleSession game = null,
            IOnlineRoute onlineRoute = null, OnlineMatchService online = null)
        {
            _mainRoute = mainRoute;
            _playRoute = playRoute;
            _singlePlayerRoute = singlePlayerRoute;
            _loadGameRoute = loadGameRoute;
            _game = game;
            _onlineRoute = onlineRoute;
            _online = online;
        }

        public void Initialize()
        {
            _mainRoute.Open();
            if (_game != null && !string.IsNullOrEmpty(_game.PendingLoadError))
            {
                // Load Game lives under Single Player; Back returns there.
                _playRoute.Open();
                _singlePlayerRoute.Open();
                _loadGameRoute.Open();
            }

            if (_online != null) OpenOnlineAtLaunch();
        }

        // A Steam join from the launch arguments or a lobby kept after a battle shows its online screen; back from a
        // battle the host left, or with a rejoin record, the entry screen says why.
        private void OpenOnlineAtLaunch()
        {
            _onlineRoute.FollowSession();
            if (!_online.IsInLobby && (_online.LastError != OnlineError.None || _online.HasRecovery))
                _onlineRoute.Open();
        }
    }
}
