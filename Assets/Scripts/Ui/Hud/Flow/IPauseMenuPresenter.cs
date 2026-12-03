namespace EmpireAtWar.Ui.Hud.Flow
{
    public interface IPauseMenuPresenter
    {
        void Close();

        void RestartBattle();

        void OpenSettings();

        void ExitSkirmish();
        void OpenSaveGame();
    }
}
