namespace EmpireAtWar.Ui.Menu.Play
{
    public interface IPlayPresenter
    {
        void OpenSinglePlayer();
        void OpenMultiplayer();
        void OpenSimulation();
        void OpenTutorial();
        void Close();
    }
}
