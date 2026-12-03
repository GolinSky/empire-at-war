namespace EmpireAtWar.Ui.Menu.ServerBrowser
{
    public interface IServerBrowserPresenter
    {
        void Refresh();
        void JoinLobby(int index);
        void JoinByIp(string address);
        void Close();
    }
}
