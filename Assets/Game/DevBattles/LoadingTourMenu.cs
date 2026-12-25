#if DEVELOPMENT_BUILD || UNITY_EDITOR
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Ui.Menu.Main;
using EmpireAtWar.Ui.Menu.Play;
using EmpireAtWar.Ui.Menu.SinglePlayer;
using EmpireAtWar.Ui.Menu.Skirmish;

namespace EmpireAtWar.Game.DevBattles
{
    /// <summary>
    /// The main menu's part of a loading tour: calls the presenter methods its buttons call. Registers itself with
    /// the <see cref="LoadingTourRunner"/> while the menu scene is open.
    /// </summary>
    public sealed class LoadingTourMenu : IInitializable, ILateDisposable
    {
        private readonly LoadingTourRunner _tour;
        private readonly MainMenuUiController _mainMenu;
        private readonly PlayRouteUiController _play;
        private readonly SinglePlayerRouteUiController _singlePlayer;
        private readonly SkirmishRouteUiController _skirmish;
        private readonly SkirmishModel _lobby;
        private readonly ScenarioBattleLauncher _scenario;

        public LoadingTourMenu(LoadingTourRunner tour, MainMenuUiController mainMenu, PlayRouteUiController play,
            SinglePlayerRouteUiController singlePlayer, SkirmishRouteUiController skirmish, SkirmishModel lobby,
            ScenarioBattleLauncher scenario)
        {
            _tour = tour;
            _mainMenu = mainMenu;
            _play = play;
            _singlePlayer = singlePlayer;
            _skirmish = skirmish;
            _lobby = lobby;
            _scenario = scenario;
        }

        public void Initialize() => _tour.EnterMenu(this);

        public void LateDispose() => _tour.LeaveMenu();

        /// <summary>Main menu → Play.</summary>
        public void ClickPlay() => _mainMenu.OpenPlay();

        /// <summary>Play → Single Player.</summary>
        public void ClickSinglePlayer() => _play.OpenSinglePlayer();

        /// <summary>Single Player → Skirmish: creates and shows the setup screen.</summary>
        public void ClickSkirmish() => _singlePlayer.OpenSkirmish();

        /// <summary>
        /// Sets the open screen's choices on its model, which renders them. The screen's own occupant handler is not
        /// used: it saves the choice to the player's settings.
        /// </summary>
        public void ChooseBattle(ScenarioFile.BattleSetup battle)
        {
            _scenario.SetUpLobby(battle);
            _lobby.FixedMapSeed = battle.seed;
        }

        /// <summary>The setup screen's Start button.</summary>
        public void ClickStart() => _skirmish.StartGame();
    }
}
#endif
