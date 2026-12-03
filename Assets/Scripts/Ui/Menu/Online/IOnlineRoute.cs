using EmpireAtWar.Ui.Navigation;

namespace EmpireAtWar.Ui.Menu.Online
{
    public interface IOnlineRoute : IUiRoute
    {
        /// <summary>Shows what the current online session needs: its lobby, or the entry screen while joining.</summary>
        void FollowSession();
    }
}
