using System;

namespace EmpireAtWar.Ui.Hud.Notifications
{
    public interface IBattleNotificationFeedObserver
    {
        event Action<BattleNotification> Shown;
        event Action<BattleNotification> Updated;
        event Action<BattleNotification> Hidden;
    }
}
