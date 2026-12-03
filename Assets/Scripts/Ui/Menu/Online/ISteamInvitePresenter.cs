namespace EmpireAtWar.Ui.Menu.Online
{
    public interface ISteamInvitePresenter
    {
        void Refresh();
        void Invite(int index);
        void Close();
    }
}
