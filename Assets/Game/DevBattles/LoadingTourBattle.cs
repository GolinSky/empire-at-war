#if DEVELOPMENT_BUILD || UNITY_EDITOR
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Ui.Hud.Flow;

namespace EmpireAtWar.Game.DevBattles
{
    /// <summary>
    /// The battle's part of a loading tour: leaves through the pause menu. Registers itself with the
    /// <see cref="LoadingTourRunner"/> while the battle scene is open.
    /// </summary>
    public sealed class LoadingTourBattle : IInitializable, ILateDisposable
    {
        private readonly LoadingTourRunner _tour;
        private readonly PauseMenuUiController _pauseMenu;

        public LoadingTourBattle(LoadingTourRunner tour, PauseMenuUiController pauseMenu)
        {
            _tour = tour;
            _pauseMenu = pauseMenu;
        }

        public void Initialize() => _tour.EnterBattle(this);

        public void LateDispose() => _tour.LeaveBattle();

        /// <summary>What Escape does.</summary>
        public void OpenPauseMenu() => _pauseMenu.Open();

        /// <summary>The pause menu's Restart Battle button.</summary>
        public void ClickRestart() => _pauseMenu.RestartBattle();

        /// <summary>The pause menu's Exit button.</summary>
        public void ClickExit() => _pauseMenu.ExitSkirmish();
    }
}
#endif
