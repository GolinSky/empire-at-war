using System;

namespace EmpireAtWar.Ui.Base.Popups
{
    public interface IConfirmPopupService
    {
        PopupHandle ShowAccept(AcceptPopupContent content, Action<ConfirmPopupResult> answered);
        void Close(PopupHandle handle);
    }
}
